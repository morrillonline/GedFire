using GedCore.Apply;
using GedCore.Ged70;
using GedCore.Validate;

namespace GedCore.Import;

/// <summary>The result of merging a source tree into a master in memory.</summary>
public sealed class ImportOutcome
{
    public required ImportReport Report { get; init; }

    public List<string> Errors { get; } = [];

    /// <summary>The verified replacement master; null when the import changes nothing or failed.</summary>
    public byte[]? OutputBytes { get; internal set; }

    /// <summary>Signed record-count changes by record tag.</summary>
    public IReadOnlyDictionary<string, int> Deltas { get; init; } = new Dictionary<string, int>();

    public bool Success => Errors.Count == 0;
}

/// <summary>
/// Merges a correlated source tree into a GEDCOM 7 master, wholly in memory: people and families are mapped first,
/// matched records merged, new ones copied under new xrefs with every pointer remapped, and the sources, notes,
/// repositories and media they point to reused or imported. A merge that changes nothing yields no bytes, so the
/// master stays byte-identical. Otherwise the result must introduce no conformance error and pass the same output
/// verification an applied changeset does before its bytes are offered.
/// </summary>
public static class GedcomMerger
{
    public static ImportOutcome Merge(
        byte[] masterBytes, GedDocument source, IReadOnlyDictionary<string, PersonDecision> people, MediaPlanner media,
        CancellationToken cancellationToken = default)
    {
        var master = Ged70Parser.Read(new MemoryStream(masterBytes));
        var beforeCounts = OutputVerifier.CountRecords(master);
        var context = new MergeContext(master, source, new ImportReport());
        var resolver = new ImportResolver(context, media);
        var plan = FamilyPlan.Build(master, source, people);
        var persons = Records(source, "INDI");
        var families = Records(source, "FAM");

        MapPeople(context, resolver, plan, persons);
        MapFamilies(context, resolver, plan, families);
        WritePeople(context, resolver, plan, persons, cancellationToken);
        WriteFamilies(context, resolver, plan, families, cancellationToken);
        DeclareExtensionTags(context);
        context.Report.MediaFiles.AddRange(media.Files);
        master.RebuildXrefIndex();

        var outcome = new ImportOutcome { Report = context.Report, Deltas = context.Deltas };
        if (context.Mutations > 0) Finish(outcome, masterBytes, beforeCounts, context, cancellationToken);
        return outcome;
    }

    static List<GedRecord> Records(GedDocument document, string tag) =>
        [.. document.Records.Where(r => r.Tag == tag && r.Xref is not null)];

    static void MapPeople(MergeContext context, ImportResolver resolver, FamilyPlan plan, List<GedRecord> persons)
    {
        var report = context.Report;
        foreach (var person in persons)
        {
            string xref = person.Xref!, name = DisplayName(person);
            var decision = plan.DecisionFor(xref);
            if (plan.Held.TryGetValue(xref, out var why))
            {
                resolver.Map(xref, null);
                report.HeldPeople.Add(new HeldPerson(xref, name, why));
                continue;
            }
            switch (decision.Outcome)
            {
                case PersonOutcome.Matched:
                    resolver.Map(xref, decision.MasterXref);
                    report.MatchedPeople.Add(new ImportedPerson(xref, decision.MasterXref!, name));
                    break;
                case PersonOutcome.New:
                    string minted = context.Xrefs.Next("I", "INDI");
                    resolver.Map(xref, minted);
                    report.NewPeople.Add(new ImportedPerson(xref, minted, name));
                    break;
                default:
                    resolver.Map(xref, null);
                    report.AmbiguousPeople.Add(new AmbiguousPerson(xref, name, decision.Reason ?? "", decision.Candidates ?? []));
                    break;
            }
        }
    }

    static void MapFamilies(MergeContext context, ImportResolver resolver, FamilyPlan plan, List<GedRecord> families)
    {
        foreach (var family in families)
        {
            var (outcome, master, reason) = plan.Families[family.Xref!];
            string? xref = outcome switch
            {
                FamilyPlan.Matched => master,
                FamilyPlan.New => context.Xrefs.Next("F", "FAM"),
                _ => null,
            };
            resolver.Map(family.Xref!, xref);
            context.Report.Families.Add(new ImportedFamily(family.Xref!, xref, outcome, reason));
        }
    }

    static void WritePeople(
        MergeContext context, ImportResolver resolver, FamilyPlan plan, List<GedRecord> persons, CancellationToken cancellationToken)
    {
        var merger = new RecordMerger(context, resolver);
        foreach (var person in persons.Where(p => plan.Writes(p.Xref!)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var decision = plan.DecisionFor(person.Xref!);
            if (decision.Outcome == PersonOutcome.Matched)
                merger.Merge(context.MasterRecord(decision.MasterXref!)
                    ?? throw new InvalidOperationException($"{person.Xref} was matched to {decision.MasterXref}, which the master does not hold"), person);
            else
                context.AddRecord(resolver.CopyRecord(person, resolver.Find(person.Xref!)!));
        }
    }

    static void WriteFamilies(
        MergeContext context, ImportResolver resolver, FamilyPlan plan, List<GedRecord> families, CancellationToken cancellationToken)
    {
        var merger = new RecordMerger(context, resolver);
        var linker = new FamilyLinker(context, resolver, plan);
        foreach (var family in families)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (resolver.Find(family.Xref!) is not { } xref) continue;
            if (plan.Families[family.Xref!].Outcome == FamilyPlan.Matched)
            {
                var target = context.MasterRecord(xref)!;
                merger.Merge(target, family);
                linker.LinkMatched(target, family);
            }
            else
            {
                context.AddRecord(resolver.CopyRecord(family, xref));
                linker.LinkNew(xref, family);
            }
        }
    }

    // An extension tag the import wrote keeps the declaration the source gave it.
    static void DeclareExtensionTags(MergeContext context)
    {
        if (context.Master.Records.FirstOrDefault(r => r.Tag == "HEAD") is not { } head) return;
        var declared = SchemaTags(head);
        var offered = context.Source.Records.FirstOrDefault(r => r.Tag == "HEAD") is { } sourceHead ? SchemaTags(sourceHead) : [];
        foreach (string tag in context.ExtensionTags.Where(t => !declared.ContainsKey(t) && offered.ContainsKey(t)))
        {
            var schema = head.FirstChild("SCHMA");
            if (schema is null)
            {
                schema = NodeBuilder.NewNode(1, "SCHMA", "");
                NodeBuilder.Attach(head, schema, head.Children.FindIndex(c => c.Tag == "GEDC") + 1);
            }
            NodeBuilder.Attach(schema, NodeBuilder.NewNode(2, "TAG", offered[tag]));
            context.Mutated();
        }
    }

    static Dictionary<string, string> SchemaTags(GedRecord head) =>
        (head.FirstChild("SCHMA")?.ChildrenByTag("TAG") ?? [])
            .Select(t => t.FullValue())
            .GroupBy(payload => payload.Split(' ')[0], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    static void Finish(
        ImportOutcome outcome, byte[] masterBytes, Dictionary<string, int> beforeCounts, MergeContext context,
        CancellationToken cancellationToken)
    {
        var before = ConformanceChecker.Check(Ged70Parser.Read(new MemoryStream(masterBytes)), cancellationToken);
        var after = ConformanceChecker.Check(context.Master, cancellationToken);
        foreach (var d in ConformanceChecker.DiffDiagnostics(before, after).Where(d => d.Severity == GedDiagnosticSeverity.Error))
            outcome.Errors.Add($"conformance regression: {d.Code} {d.Xref} {d.Tag}: {d.Message}");
        if (!outcome.Success) return;

        using var written = new MemoryStream();
        Ged70Formatter.Write(context.Master, written);
        byte[] bytes = written.ToArray();
        OutputVerifier.Verify(bytes, beforeCounts, context.Deltas, context.CreatedSources, outcome.Errors);
        if (outcome.Success) outcome.OutputBytes = bytes;
    }

    static string DisplayName(GedRecord person) =>
        string.Join(' ', (person.FirstChild("NAME")?.FullValue() ?? "").Replace('/', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
