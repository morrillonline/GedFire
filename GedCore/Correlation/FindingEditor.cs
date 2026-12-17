using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>What a correlation edit did to one finding, and every way it did not fit the finding.</summary>
public sealed record FindingEditResult(IReadOnlyList<string> Faults);

/// <summary>
/// Applies one correlation entry to a finding file in memory, in a fixed order: source, extract, search, factEdits (by the indexes
/// as read), facts, target, bind, rename, drop, people, relations, notDuplicateOf, gaps, then argument and verdict. An edit
/// naming a placeholder, index or gap the finding does not hold is a fault, except that on a finding already correlated a
/// placeholder or gap an earlier run removed is taken as applied, so the same edit applied again changes nothing. An entry
/// that gives no argument keeps the one the finding holds, with the entry's argumentEdits applied to it. The caller's meta
/// is never touched.
/// </summary>
public sealed class FindingEditor(IPersonNames people, IRecordHistory history)
{
    public FindingEditResult Apply(JsonObject file, CorrelationEntry entry)
    {
        if (!entry.IsMatch)
        {
            file.Remove("argument");
            FindingFileKeys.Set(file, "verdict", CorrelationEntry.Unmatched);
            return new FindingEditResult([]);
        }
        if (file["draft"] is not JsonObject draft)
            return new FindingEditResult([$"{entry.Id}: the finding has no draft to correlate."]);

        bool again = file["verdict"] is not null;
        var run = new Run(file, draft, entry, people, again);
        run.Edit();
        var faults = run.Faults;
        faults.AddRange(FindingGaps.Refresh(file, entry, run.Settled, entry.Rename, new TreeGaps(history).For(draft), again));
        if (Argument(file, entry, faults) is { } argument) FindingFileKeys.Set(file, "argument", argument);
        FindingFileKeys.Set(file, "verdict", CorrelationEntry.Match);
        return new FindingEditResult(faults);
    }

    // The entry's own argument, else the one the finding holds with the entry's changes to its parts.
    static JsonObject? Argument(JsonObject file, CorrelationEntry entry, List<string> faults)
    {
        if (entry.Argument is not null) return entry.Argument.DeepClone().AsObject();
        if (file["argument"] is not JsonObject held)
        {
            faults.Add($"{entry.Id}: the finding holds no argument, so the entry must give one: a match carries its identity argument.");
            return null;
        }
        if (entry.ArgumentEdits is null) return null;
        var (argument, editFaults) = ArgumentEditor.Apply(held, entry.ArgumentEdits);
        faults.AddRange(editFaults.Select(fault => $"{entry.Id}: {fault}"));
        return argument;
    }

    sealed class Run(JsonObject file, JsonObject draft, CorrelationEntry entry, IPersonNames tree, bool again)
    {
        public List<string> Faults { get; } = [];

        /// <summary>The placeholders bound, dropped or linked by one of the edit's relations.</summary>
        public HashSet<string> Settled { get; } = new(StringComparer.Ordinal);

        readonly List<string> _boundPeople = [];

        public void Edit()
        {
            EditSource();
            EditExtract();
            if (entry.Search is not null) draft["search"] = entry.Search.DeepClone();
            EditFacts();
            DraftAdditions.AddFacts(DraftXrefs.Facts(draft), entry.Facts.Select(Renamed));
            Retarget();
            foreach (var pair in entry.Bind) Bind(pair);
            foreach (var pair in entry.Rename) Rename(pair);
            foreach (string xref in entry.Drop) Drop(xref);
            foreach (var patch in entry.People) Patch(patch);
            AddRelations();
            foreach (var rivals in entry.NotDuplicateOf) MarkNotDuplicate(rivals);
            BindExistingPeople();
            foreach (string name in new[] { "facts", "people", "relations", "existingPeople" }) DraftXrefs.DropEmpty(draft, name);
        }

        void Fault(string message) => Faults.Add($"{entry.Id}: {message}");

        // An added item already names a placeholder by what the entry binds or renames it to, so a re-run finds it held.
        JsonObject Renamed(JsonObject item)
        {
            var copy = item.DeepClone().AsObject();
            foreach (var pair in entry.Bind.Concat(entry.Rename)) DraftXrefs.RewriteItem(copy, pair.From, pair.To);
            return copy;
        }

        void EditSource()
        {
            if (entry.Source is null) return;
            if (draft["source"] is not JsonObject source)
            {
                Fault("source: the draft holds no source to correct.");
                return;
            }
            SetFields(source, entry.Source);
        }

        void EditExtract()
        {
            if (entry.Extract is not { } corrected) return;
            var lost = ExtractGrowth.Lost(DraftXrefs.Text(draft["extract"]) ?? "", corrected);
            if (lost.Count == 0) draft["extract"] = corrected;
            else Fault($"extract drops text the finding holds, and an extract is corrected only by adding to it: {string.Join(", ", lost.Select(Quoted))}.");
        }

        static string Quoted(string part) => $"\"{(part.Length <= 80 ? part : part[..80] + "…")}\"";

        static void SetFields(JsonObject holder, JsonObject changes)
        {
            foreach (var (key, value) in changes)
            {
                if (value is null) holder.Remove(key);
                else holder[key] = value.DeepClone();
            }
        }

        void EditFacts()
        {
            // A drop on the earlier run removed facts, so the indexes the entry gives may no longer be the ones it meant.
            if (again && entry.FactEdits.Count > 0 && entry.Drop.Count > 0)
            {
                Fault("factEdits name draft.facts by index, and the drop applied when this finding was correlated may have moved them: correlate it again with factEdits by the indexes the file holds now.");
                return;
            }
            var facts = DraftXrefs.Objects(draft, "facts").ToList();
            foreach (var edit in entry.FactEdits)
            {
                if (edit.Index >= facts.Count)
                {
                    Fault($"factEdits[\"{edit.Index}\"]: draft.facts has no fact {edit.Index}.");
                    continue;
                }
                SetFields(facts[edit.Index], edit.Changes);
            }
        }

        void Retarget()
        {
            if (entry.Target is not { } target) return;
            if (!tree.HasPerson(target)) Fault($"target {target} is not a person in the document.");
            else if (draft["target"] is JsonObject aim) aim["xref"] = target;
        }

        bool Named(string xref) => DraftXrefs.IsDeclared(draft, xref) || DraftXrefs.Mentions(draft, xref);

        // A placeholder an earlier run of this edit bound, renamed or dropped is gone; only a first run faults on it.
        bool Missing(string xref, string edit)
        {
            if (Named(xref)) return false;
            if (!again) Fault($"{edit} {xref}: the draft never names it.");
            return true;
        }

        void Bind(XrefPair pair)
        {
            if (Missing(pair.From, "bind"))
            {
                Settled.Add(pair.From);
                return;
            }
            RemoveDeclaration(pair.From);
            DraftXrefs.Rewrite(draft, pair.From, pair.To);
            Settled.Add(pair.From);
            if (!tree.HasPerson(pair.To)) return;
            RecordPlaceholders.Bind(file, pair.From, pair.To);
            _boundPeople.Add(pair.To);
        }

        void Rename(XrefPair pair)
        {
            if (Missing(pair.From, "rename")) return;
            if (DraftXrefs.IsDeclared(draft, pair.To)) RemoveDeclaration(pair.From);
            DraftXrefs.Rewrite(draft, pair.From, pair.To);
            RecordPlaceholders.Rename(file, pair.From, pair.To);
        }

        void Drop(string xref)
        {
            var relations = DraftXrefs.Relations(draft);
            if (!DraftXrefs.IsDeclared(draft, xref) && !relations.OfType<JsonObject>().Any(r => DraftXrefs.Text(r["family"]) == xref))
            {
                if (!again) Fault($"drop {xref}: not a new person or new family in the draft.");
                else RemoveFactsOn(new HashSet<string>(StringComparer.Ordinal) { xref });
                return;
            }
            RemoveDeclaration(xref);
            var naming = relations.OfType<JsonObject>().Where(r => DraftXrefs.Names(r, xref, DraftXrefs.RelationFields)).ToList();
            var gone = naming.Select(r => DraftXrefs.Text(r["family"])).OfType<string>().Where(DraftXrefs.IsPlaceholder).ToHashSet();
            foreach (var relation in naming) relations.Remove(relation);
            gone.RemoveWhere(family => relations.OfType<JsonObject>().Any(r => DraftXrefs.Text(r["family"]) == family));
            gone.Add(xref);
            RemoveFactsOn(gone);
            RecordPlaceholders.Remove(file, xref);
            Settled.Add(xref);
        }

        void RemoveFactsOn(IReadOnlySet<string> records)
        {
            var facts = DraftXrefs.Facts(draft);
            foreach (var fact in facts.OfType<JsonObject>().Where(f => DraftXrefs.Text(f["record"]) is { } record && records.Contains(record)).ToList())
                facts.Remove(fact);
        }

        void Patch(PersonPatch patch)
        {
            if (DraftXrefs.Objects(draft, "people").FirstOrDefault(p => DraftXrefs.Text(p["xref"]) == patch.Xref) is { } person)
            {
                if (patch.Name is not null) person["name"] = patch.Name;
                if (patch.Sex is not null) person["sex"] = patch.Sex;
                return;
            }
            if (patch.Name is null || patch.Sex is null)
            {
                Fault($"people {patch.Xref}: not a new person in draft.people; to create one, give both name and sex.");
                return;
            }
            DraftXrefs.People(draft).Add(new JsonObject { ["xref"] = patch.Xref, ["name"] = patch.Name, ["sex"] = patch.Sex });
        }

        void AddRelations()
        {
            var added = entry.Relations.Select(Renamed).ToList();
            DraftAdditions.AddRelations(DraftXrefs.Relations(draft), added);
            foreach (var relation in added.Where(r => !DraftXrefs.IsRemoval(r)))
                foreach (string field in DraftXrefs.PersonFields)
                    if (DraftXrefs.Text(relation[field]) is { } xref && DraftXrefs.IsPlaceholder(xref)) Settled.Add(xref);
        }

        void MarkNotDuplicate(NotDuplicate rivals)
        {
            var creating = DraftXrefs.Objects(draft, "relations").FirstOrDefault(r =>
                DraftXrefs.Text(r["kind"]) is { } kind && kind is DraftRelation.Spouse or DraftRelation.Child or DraftRelation.Parent
                && DraftXrefs.Text(r[kind]) == rivals.Xref);
            if (creating is null)
            {
                Fault($"notDuplicateOf {rivals.Xref}: no spouse, child or parent relation creates this person.");
                return;
            }
            DraftAdditions.Union(DraftXrefs.List(creating, "notDuplicateOf"), rivals.Rivals);
        }

        // A bound person no relation names is still bound to the draft, as an existing person.
        void BindExistingPeople()
        {
            string? target = DraftXrefs.Text(draft["target"]?["xref"]);
            var unlinked = _boundPeople.Where(p => p != target && !DraftXrefs.LinkedByRelation(draft, p)).ToList();
            if (unlinked.Count > 0) DraftAdditions.Union(DraftXrefs.List(draft, "existingPeople"), unlinked);
        }

        void RemoveDeclaration(string xref)
        {
            var people = DraftXrefs.People(draft);
            foreach (var person in people.OfType<JsonObject>().Where(p => DraftXrefs.Text(p["xref"]) == xref).ToList())
                people.Remove(person);
        }
    }
}
