using System.Text.Json;
using System.Text.RegularExpressions;
using GedCore.Apply;
using GedCore.Contract;

namespace GedCore.Drafting;

/// <summary>Strict reader for the findings a draft is compiled from; every rejection names the field by path.</summary>
public sealed partial class DraftFindingReader
{
    /// <summary>What a source is: the classes a source or a fact may name.</summary>
    public static readonly IReadOnlyList<string> SourceClasses = ["original", "image copy", "derivative", "authored", "user-contributed"];

    /// <summary>How the informant knew: the information classes a source or a fact may name.</summary>
    public static readonly IReadOnlyList<string> InformationClasses = ["primary", "secondary", "undetermined"];
    static readonly string[] RelationKinds =
        [DraftRelation.Spouse, DraftRelation.Child, DraftRelation.Parent, .. DraftRelation.RemovalKinds];

    readonly List<string> _errors = [];

    public static (IReadOnlyList<DraftFinding> Findings, IReadOnlyList<string> Errors) Read(JsonElement findings)
    {
        var reader = new DraftFindingReader();
        var result = reader.ReadAll(findings);
        return (result, reader._errors);
    }

    /// <summary>Reads a biography's note entries, each at <c>notes[i]</c>; an absent list is none.</summary>
    public static (IReadOnlyList<DraftNote> Notes, IReadOnlyList<string> Errors) ReadNotes(JsonElement notes)
    {
        var reader = new DraftFindingReader();
        var result = new List<DraftNote>();
        if (notes.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return (result, []);
        if (notes.ValueKind != JsonValueKind.Array)
            return (result, ["notes must be an array of note entries."]);

        int index = 0;
        foreach (var element in notes.EnumerateArray())
            if (reader.ReadNote(element, $"notes[{index++}]") is { } note) result.Add(note);
        return (result, reader._errors);
    }

    /// <summary>Reads facts in a finding's own shape, each at <c>path[i]</c>; an absent list is none.</summary>
    public static (IReadOnlyList<DraftFact> Facts, IReadOnlyList<string> Errors) ReadFacts(JsonElement facts, string path) =>
        ReadItems(facts, path, (reader, el, at) => reader.ReadFact(el, at));

    /// <summary>Reads relations in a finding's own shape, each at <c>path[i]</c>; an absent list is none.</summary>
    public static (IReadOnlyList<DraftRelation> Relations, IReadOnlyList<string> Errors) ReadRelations(JsonElement relations, string path) =>
        ReadItems(relations, path, (reader, el, at) => reader.ReadRelation(el, at));

    static (IReadOnlyList<T>, IReadOnlyList<string>) ReadItems<T>(
        JsonElement list, string path, Func<DraftFindingReader, JsonElement, string, T?> read) where T : class
    {
        var reader = new DraftFindingReader();
        var result = new List<T>();
        if (list.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return (result, []);
        if (list.ValueKind != JsonValueKind.Array) return (result, [$"{path} must be an array."]);

        int index = 0;
        foreach (var element in list.EnumerateArray())
            if (read(reader, element, $"{path}[{index++}]") is { } item) result.Add(item);
        return (result, reader._errors);
    }

    List<DraftFinding> ReadAll(JsonElement findings)
    {
        var result = new List<DraftFinding>();
        if (findings.ValueKind != JsonValueKind.Array || findings.GetArrayLength() == 0)
        {
            _errors.Add("findings must be a non-empty array of finding objects.");
            return result;
        }

        int index = 0;
        foreach (var element in findings.EnumerateArray())
        {
            if (ReadFinding(element, $"findings[{index++}]") is { } finding) result.Add(finding);
        }
        return result;
    }

    DraftFinding? ReadFinding(JsonElement el, string path)
    {
        if (IsDeadEnd(el)) return ReadDeadEnd(el, path);
        int before = _errors.Count;
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("notes", out _))
            _errors.Add($"{path}.notes is no longer part of a finding: give each note as a draft_changeset notes entry that cites the findings supporting it.");
        if (!IsObject(el, path, "id", "extract", "source", "target", "facts", "notes", "people", "existingPeople", "relations", "corrections", "argument", "purpose", "search")) return null;

        string? id = Text(el, "id", path, required: true);
        string? extract = Text(el, "extract", path, required: true);
        string? purpose = Choice(el, "purpose", path, [DraftFinding.BiographyPurpose, DraftFinding.DeadEndPurpose], required: false);
        var source = ReadSource(Child(el, "source", path), $"{path}.source");
        var target = ReadTarget(Child(el, "target", path), $"{path}.target");
        var facts = ReadList(el, "facts", path, ReadFact);
        var people = ReadList(el, "people", path, ReadPerson);
        var existingPeople = ReadStrings(el, "existingPeople", path);
        var relations = ReadList(el, "relations", path, ReadRelation);
        var corrections = ReadList(el, "corrections", path, ReadCorrection);
        var argument = el.TryGetProperty("argument", out var given) && given.ValueKind != JsonValueKind.Null
            ? FindingArgumentReader.Read(given, $"{path}.argument", _errors)
            : null;
        var search = el.TryGetProperty("search", out var searched) && searched.ValueKind != JsonValueKind.Null
            ? ReadSearch(searched, $"{path}.search", FoundHits)
            : null;

        if (_errors.Count > before || id is null || extract is null || source is null || target is null) return null;
        return new DraftFinding(id, source, extract, target, facts)
        {
            Purpose = purpose, People = people, ExistingPeople = existingPeople, Relations = relations, Corrections = corrections, Argument = argument,
            Search = search, SearchJson = search is null ? null : AsGiven(searched),
        };
    }

    DraftSource? ReadSource(JsonElement? el, string path)
    {
        if (el is not { } source
            || !IsObject(source, path, "ref", "name", "author", "publication", "url", "itemUrl", "itemTitle", "locator", "accessed", "class", "information")) return null;
        string? sourceRef = Text(source, "ref", path);
        string? name = Text(source, "name", path, required: true);
        string? locator = Locator(source, path);
        string? cls = Choice(source, "class", path, SourceClasses, required: true);
        string? info = Choice(source, "information", path, InformationClasses, required: true);
        if (sourceRef is not null && (!IsXref(sourceRef) || Placeholder.IsPlaceholder(sourceRef) || sourceRef == DraftReferences.Void))
            _errors.Add($"{path}.ref must be the xref of a source the document holds, such as \"@S1@\", got \"{sourceRef}\".");
        string? itemUrl = Text(source, "itemUrl", path);
        string? itemTitle = Text(source, "itemTitle", path);
        if (itemUrl is not null && !WebAddress.Is(itemUrl))
            _errors.Add($"{path}.itemUrl must be an http or https address, got \"{itemUrl}\".");
        if (itemTitle is not null && itemUrl is null)
            _errors.Add($"{path}.itemTitle titles itemUrl; give itemUrl too.");
        if (name is null || cls is null || info is null) return null;
        return new DraftSource(name, Text(source, "author", path), Text(source, "url", path), locator, Text(source, "accessed", path), cls, info)
        {
            Ref = sourceRef,
            Publication = Text(source, "publication", path),
            ItemUrl = itemUrl,
            ItemTitle = itemTitle,
        };
    }

    // An omitted locator cites a held citation that has no page; a blank one is a mistake.
    string? Locator(JsonElement source, string path)
    {
        if (source.TryGetProperty("locator", out var given) && given.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(given.GetString()))
        {
            _errors.Add($"{path}.locator must be a non-blank string; omit it to cite a held citation that has no page.");
            return null;
        }
        return Text(source, "locator", path);
    }

    static bool IsXref(string xref) => xref.Length > 2 && xref.StartsWith('@') && xref.EndsWith('@');

    DraftTarget? ReadTarget(JsonElement? el, string path)
    {
        if (el is not { } target || !IsObject(target, path, "xref", "card", "name")) return null;
        string? xref = Text(target, "xref", path, required: true);
        if (xref is null) return null;
        if (!xref.StartsWith('@') || !xref.EndsWith('@')) _errors.Add($"{path}.xref must be an xref such as \"@I1@\", got \"{xref}\".");
        return new DraftTarget(xref, Text(target, "card", path), Text(target, "name", path));
    }

    DraftFact? ReadFact(JsonElement el, string path)
    {
        if (!IsObject(el, path, "record", "fact", "date", "place", "value", "quay", "class", "information", "excerpt", "substructures", "replacedCitations", "citeOnly", "replaceHeld", "withdraw", "allowSurnameChange",         "cites", "commentary", "commentaryOnly", "replacesPage")) return null;
        int before = _errors.Count;
        string? record = Text(el, "record", path, required: true);
        string? tag = Text(el, "fact", path, required: true)?.ToUpperInvariant();
        string? date = Text(el, "date", path);
        if (tag is not null && !CreateOrUpdateVitalOp.Facts.Contains(tag))
            _errors.Add($"{path}.fact \"{tag}\" is not a GEDCOM tag the changeset dialect writes; use one of {string.Join(", ", CreateOrUpdateVitalOp.Facts)}.");
        if (date is not null && GedDateSyntax.Check($"{path}.date", date) is { } dateError) _errors.Add(dateError);
        string? place = Text(el, "place", path);
        string? value = Text(el, "value", path);
        string? cls = Choice(el, "class", path, SourceClasses, required: false);
        string? info = Choice(el, "information", path, InformationClasses, required: false);
        string? replaced = Choice(el, "replacedCitations", path, ["keep", "drop"], required: false);
        var substructures = ReadList(el, "substructures", path, ReadSubstructure);
        bool citeOnly = ReadFlag(el, "citeOnly", path);
        bool allowSurnameChange = ReadFlag(el, "allowSurnameChange", path);
        string? replaceHeld = Text(el, "replaceHeld", path);
        string? withdraw = Text(el, "withdraw", path);
        var cites = ReadList(el, "cites", path, ReadFactCite);
        string? commentary = Commentary(el, path);
        bool commentaryOnly = ReadFlag(el, "commentaryOnly", path);
        string? replacesPage = Text(el, "replacesPage", path);
        int quay = commentaryOnly ? 0 : ReadQuay(el, path, "this fact (not inherited from the finding)");

        if (allowSurnameChange && (tag?.ToUpperInvariant() != "NAME" || value is null || citeOnly || withdraw is not null))
            _errors.Add($"{path}.allowSurnameChange applies only to a NAME fact with a value.");
        if (commentaryOnly) CommentaryOnlyErrors(el, path, commentary);
        else if (withdraw is not null)
        {
            if (substructures.Count > 0 || replaced is not null || citeOnly || replaceHeld is not null || cites.Count > 0 || commentary is not null || replacesPage is not null)
                _errors.Add($"{path}.withdraw deletes the fact the record holds; substructures, replacedCitations, citeOnly, replaceHeld, cites, commentary and replacesPage do not apply.");
        }
        else if (replacesPage is not null && !citeOnly)
            _errors.Add($"{path}.replacesPage corrects the page of a citation the fact already holds, so it needs citeOnly.");
        else if (citeOnly)
        {
            if (value is not null || substructures.Count > 0 || replaced is not null || replaceHeld is not null)
                _errors.Add($"{path}.citeOnly adds a citation to an existing fact; value, substructures, replacedCitations and replaceHeld do not apply.");
        }
        else if (FactPayloads.Of(tag) == FactPayload.Event && value is not null && (!FactPayloads.IsOccurrence(tag, value) || date is not null || place is not null))
            _errors.Add($"{path}.value: {tag} is an event; give its date and place, or value \"{FactPayloads.Occurred}\" alone for a record that says only that it happened.");
        else if (value is not null && (date is not null || place is not null) && FactPayloads.Of(tag) != FactPayload.Described)
            _errors.Add($"{path}.value is the payload of {tag}, which takes no date or place; only an attribute such as OCCU or RESI takes value, date and place.");
        else if (value is null && date is null && place is null)
            _errors.Add(FactPayloads.Of(tag) == FactPayload.Event
                ? $"{path} needs a date or a place, or value \"{FactPayloads.Occurred}\" for a record that says only that the {tag} happened."
                : $"{path} needs a date, a place or a value.");
        if (tag == "OCCU" && date is not null && !citeOnly && withdraw is null && Specificity.NamesADay(date))
            _errors.Add($"{path}.date \"{date}\" names a day, but an occupation is held over years, not on a day; give the year (\"1783\"), ABT, BEF, AFT, a range, or no date.");

        if (_errors.Count > before || record is null || tag is null) return null;
        return new DraftFact(record, tag, date, place, quay, cls, info, Text(el, "excerpt", path), value)
        {
            Substructures = substructures,
            ReplacedCitations = replaced,
            CiteOnly = citeOnly,
            AllowSurnameChange = allowSurnameChange,
            ReplaceHeld = replaceHeld,
            Withdraw = withdraw,
            Cites = cites,
            Commentary = commentary,
            CommentaryOnly = commentaryOnly,
            ReplacesPage = replacesPage,
        };
    }

    // A comment citing no source carries no claim, so nothing that grades, quotes or changes the fact applies.
    void CommentaryOnlyErrors(JsonElement el, string path, string? commentary)
    {
        if (commentary is null)
            _errors.Add($"{path}.commentaryOnly needs commentary: the comment added to the fact the record holds.");
        string[] claimFields = ["value", "quay", "class", "information", "excerpt", "substructures", "replacedCitations", "citeOnly", "replaceHeld", "withdraw", "allowSurnameChange", "cites", "replacesPage"];
        var given = claimFields.Where(name => el.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null).ToList();
        if (given.Count > 0)
            _errors.Add($"{path}.commentaryOnly adds only a comment citing no source to a fact the record holds; {string.Join(", ", given)} do not apply.");
    }

    DraftSubstructure? ReadSubstructure(JsonElement el, string path)
    {
        if (!IsObject(el, path, "tag", "value")) return null;
        string? tag = Text(el, "tag", path, required: true);
        string? value = Text(el, "value", path, required: true);
        return tag is null || value is null ? null : new DraftSubstructure(tag.ToUpperInvariant(), value);
    }

    bool ReadFlag(JsonElement el, string name, string path)
    {
        if (!el.TryGetProperty(name, out var flag) || flag.ValueKind == JsonValueKind.Null) return false;
        if (flag.ValueKind is JsonValueKind.True or JsonValueKind.False) return flag.GetBoolean();
        _errors.Add($"{path}.{name} must be true or false.");
        return false;
    }

    int ReadQuay(JsonElement el, string path, string graded)
    {
        int quay = 0;
        if (!el.TryGetProperty("quay", out var q) || q.ValueKind != JsonValueKind.Number || !q.TryGetInt32(out quay) || quay is < 0 or > 3)
            _errors.Add($"{path}.quay is required: an integer 0-3, graded for {graded}.");
        return quay;
    }

    DraftPerson? ReadPerson(JsonElement el, string path)
    {
        if (!IsObject(el, path, "xref", "name", "sex")) return null;
        string? xref = Text(el, "xref", path, required: true);
        string? name = Text(el, "name", path, required: true);
        string? sex = Choice(el, "sex", path, ["m", "f"], required: false)?.ToUpperInvariant();
        return xref is null || name is null ? null : new DraftPerson(xref, name, sex);
    }

    DraftRelation? ReadRelation(JsonElement el, string path)
    {
        if (!IsObject(el, path, "kind", "person", "spouse", "child", "parent", "role", "family", "from", "husb", "wife", "notDuplicateOf", "excerpt", "quay", "cites", "commentary", "commentaryOnly", "replacesPage", "survivor", "duplicate", "facts")) return null;
        int before = _errors.Count;
        string? kind = Choice(el, "kind", path, RelationKinds, required: true);
        if (kind is null) return null;

        bool removal = DraftRelation.RemovalKinds.Contains(kind);
        bool aboutAParent = kind is DraftRelation.Parent or DraftRelation.UnlinkParent;
        var (personField, otherField) = EndFields(kind);
        string? person = personField is null ? null
            : Text(el, personField, path, required: kind is not (DraftRelation.Child or DraftRelation.UnlinkChild));
        string? other = otherField is null ? "" : Text(el, otherField, path, required: true);
        string? family = Text(el, "family", path, required: !aboutAParent && kind is not (DraftRelation.DeletePerson or DraftRelation.Merge));
        string? role = Choice(el, "role", path, ["father", "mother"], required: aboutAParent);
        var resolutions = ReadList(el, "facts", path, ReadMergeFact);
        string? husb = Text(el, "husb", path);
        string? wife = Text(el, "wife", path);
        string? from = Text(el, "from", path);
        var notDuplicateOf = ReadStrings(el, "notDuplicateOf", path);
        RejectForeignFields(el, path, kind);
        bool commentaryOnly = !removal && ReadFlag(el, "commentaryOnly", path);
        string? commentary = removal ? null : Commentary(el, path);
        List<DraftCite> cites = removal ? [] : ReadList(el, "cites", path, ReadRelationCite);
        string? replacesPage = removal ? null : Text(el, "replacesPage", path);
        if (commentaryOnly) RelationCommentaryOnlyErrors(el, path, commentary);

        int quay = removal || commentaryOnly ? 0 : ReadQuay(el, path, "this relationship");

        if (_errors.Count > before || other is null) return null;
        return new DraftRelation(kind, person ?? "", other, family, role, husb, wife, quay)
        {
            NotDuplicateOf = notDuplicateOf, Excerpt = Text(el, "excerpt", path), From = from,
            Cites = cites, Commentary = commentary, CommentaryOnly = commentaryOnly, ReplacesPage = replacesPage, Resolutions = resolutions,
        };
    }

    // A comment on a held link cites no source and changes no link, so nothing that grades, quotes or seeds one applies.
    void RelationCommentaryOnlyErrors(JsonElement el, string path, string? commentary)
    {
        if (commentary is null)
            _errors.Add($"{path}.commentaryOnly needs commentary: the comment added to the family of the link the tree holds.");
        string[] claimFields = ["quay", "excerpt", "cites", "notDuplicateOf", "from", "husb", "wife", "replacesPage"];
        var given = claimFields.Where(name => el.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null).ToList();
        if (given.Count > 0)
            _errors.Add($"{path}.commentaryOnly adds only a comment citing no source to a link the tree holds; {string.Join(", ", given)} do not apply.");
    }

    // The fields that name a relation's two ends; an unlinked parent is named by role, not by xref.
    static (string? Person, string? Other) EndFields(string kind) => kind switch
    {
        DraftRelation.Spouse or DraftRelation.UnlinkSpouse => ("person", "spouse"),
        DraftRelation.Child or DraftRelation.UnlinkChild => ("person", "child"),
        DraftRelation.Parent => ("person", "parent"),
        DraftRelation.UnlinkParent or DraftRelation.DeletePerson => ("person", null),
        DraftRelation.Merge => ("survivor", "duplicate"),
        _ => (null, null),
    };

    static readonly string[] NamingFields =
        ["person", "spouse", "child", "parent", "role", "family", "from", "husb", "wife", "notDuplicateOf", "survivor", "duplicate", "facts"];

    // Each kind names its own ends and takes only the fields its op reads.
    // A removal is not cited, so it takes no quay, excerpt, cites or commentary.
    void RejectForeignFields(JsonElement el, string path, string kind)
    {
        string[] allowed = kind switch
        {
            DraftRelation.Spouse => ["person", "spouse", "family", "notDuplicateOf"],
            DraftRelation.Child => ["child", "family", "from", "husb", "wife", "notDuplicateOf"],
            DraftRelation.UnlinkChild => ["child", "family"],
            DraftRelation.UnlinkParent => ["person", "role", "family"],
            DraftRelation.UnlinkSpouse => ["person", "spouse", "family"],
            DraftRelation.DeleteFamily => ["family"],
            DraftRelation.DeletePerson => ["person"],
            DraftRelation.Merge => ["survivor", "duplicate", "facts"],
            _ => ["person", "parent", "role", "family", "notDuplicateOf"],
        };
        bool removal = DraftRelation.RemovalKinds.Contains(kind);
        string[] named = removal
            ? [.. NamingFields, "quay", "excerpt", "cites", "commentary", "commentaryOnly", "replacesPage"]
            : NamingFields;
        string fields = string.Join(", ", removal ? allowed : ["quay", .. allowed]);
        foreach (string name in named)
            if (!allowed.Contains(name) && el.TryGetProperty(name, out _))
                _errors.Add($"{path}.{name} does not apply to a {kind} relation; its fields are kind, {fields}.");
    }

    DraftMergeFact? ReadMergeFact(JsonElement el, string path)
    {
        if (!IsObject(el, path, "fact", "keep", "value", "date", "place")) return null;
        int before = _errors.Count;
        string? fact = Text(el, "fact", path, required: true)?.ToUpperInvariant();
        string? keep = Choice(el, "keep", path, ["survivor", "duplicate", "value"], required: false);
        string? date = Date(el, path);
        var resolution = new DraftMergeFact(fact ?? "", keep, Text(el, "value", path), date, Text(el, "place", path));
        return _errors.Count > before ? null : resolution;
    }

    string? Date(JsonElement el, string path)
    {
        string? date = Text(el, "date", path);
        if (date is not null && GedDateSyntax.Check($"{path}.date", date) is { } fault) _errors.Add(fault);
        return date;
    }

    DraftNote? ReadNote(JsonElement el, string path)
    {
        if (!IsObject(el, path, "record", "text", "cites", "replace", "after", "withdraw", "match")) return null;
        int before = _errors.Count;
        string? record = Text(el, "record", path, required: true);
        if (record is not null && !IsXref(record)) _errors.Add($"{path}.record must be an xref such as \"@I1@\", got \"{record}\".");
        string? withdraw = Text(el, "withdraw", path);
        if (withdraw is not null)
        {
            string? match = Text(el, "match", path, required: true);
            if (new[] { "text", "cites", "replace", "after" }.Any(name => el.TryGetProperty(name, out _)))
                _errors.Add($"{path}.withdraw deletes the note match names; text, cites, replace and after do not apply.");
            if (_errors.Count > before || record is null || match is null) return null;
            return DraftNote.Withdrawal(record, match, withdraw);
        }

        if (el.TryGetProperty("match", out _))
            _errors.Add($"{path}.match names the note a withdrawal deletes; give withdraw, or use replace to rewrite a note.");
        string? text = Text(el, "text", path, required: true);
        var cites = ReadList(el, "cites", path, ReadNoteCite);
        string? replace = Text(el, "replace", path);
        string? after = Text(el, "after", path);
        if (replace is not null && cites.Any(c => c.ReplacesPage is not null))
            _errors.Add($"{path}.replace drops the note's citations, so a cite's replacesPage has no page to correct; give the held note's full text as text, without replace.");
        if (_errors.Count > before || record is null || text is null) return null;
        return new DraftNote(record, text) { Cites = cites, Replace = replace, After = after };
    }

    // A note belongs to no finding, so each of its cites names the finding it rests on, and may correct that source's page.
    DraftCite? ReadNoteCite(JsonElement el, string path) => ReadCite(el, path, findingRequired: true, "this note citation", correctsPage: true);

    // A fact already cites its own finding at its quay, so each of its cites names another finding.
    DraftCite? ReadFactCite(JsonElement el, string path) => ReadCite(el, path, findingRequired: true, "this fact citation");

    // Likewise a relation already cites its own finding, so each of its cites names another finding.
    DraftCite? ReadRelationCite(JsonElement el, string path) => ReadCite(el, path, findingRequired: true, "this relation citation");

    DraftCite? ReadCite(JsonElement el, string path, bool findingRequired, string graded, bool correctsPage = false)
    {
        string[] fields = correctsPage ? ["finding", "quay", "excerpt", "commentary", "replacesPage"] : ["finding", "quay", "excerpt", "commentary"];
        if (!IsObject(el, path, fields)) return null;
        int before = _errors.Count;
        string? finding = Text(el, "finding", path, required: findingRequired);
        string? excerpt = Text(el, "excerpt", path);
        string? commentary = Commentary(el, path);
        string? replacesPage = correctsPage ? Text(el, "replacesPage", path) : null;
        int quay = ReadQuay(el, path, graded);
        return _errors.Count > before ? null : new DraftCite(finding, quay, excerpt, commentary) { ReplacesPage = replacesPage };
    }

    // Commentary prints in a footnote: one paragraph, no record ids.
    string? Commentary(JsonElement el, string path)
    {
        string? commentary = Text(el, "commentary", path);
        if (commentary is null) return null;
        if (commentary.Contains('\n') || commentary.Contains('\r'))
            _errors.Add($"{path}.commentary must be one paragraph, with no line break.");
        if (Regex.IsMatch(commentary, "@[^@\\s]+@"))
            _errors.Add($"{path}.commentary contains a record id; name the person or source in words.");
        return commentary;
    }

    List<T> ReadList<T>(JsonElement el, string name, string path, Func<JsonElement, string, T?> read) where T : class
    {
        var result = new List<T>();
        if (!el.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null) return result;
        if (list.ValueKind != JsonValueKind.Array)
        {
            _errors.Add($"{path}.{name} must be an array.");
            return result;
        }

        int index = 0;
        foreach (var item in list.EnumerateArray())
            if (read(item, $"{path}.{name}[{index++}]") is { } value) result.Add(value);
        return result;
    }

    List<string> ReadStrings(JsonElement el, string name, string path)
    {
        var result = new List<string>();
        if (!el.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null) return result;
        if (list.ValueKind != JsonValueKind.Array)
        {
            _errors.Add($"{path}.{name} must be an array of strings.");
            return result;
        }

        int index = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                result.Add(Garbled(item.GetString()!.Trim(), $"{path}.{name}[{index}]"));
            else _errors.Add($"{path}.{name}[{index}] must be a non-blank string.");
            index++;
        }
        return result;
    }

    JsonElement? Child(JsonElement el, string name, string path)
    {
        if (el.TryGetProperty(name, out var child) && child.ValueKind != JsonValueKind.Null) return child;
        _errors.Add($"{path}.{name} is required.");
        return null;
    }

    bool IsObject(JsonElement el, string path, params string[] accepted)
    {
        if (el.ValueKind != JsonValueKind.Object)
        {
            _errors.Add($"{path} must be an object.");
            return false;
        }

        var unknown = el.EnumerateObject().Select(p => p.Name).Where(n => !accepted.Contains(n)).ToList();
        foreach (string name in unknown)
            _errors.Add($"{path}.{name} is not a recognized field; accepted fields: {string.Join(", ", accepted)}.");
        return unknown.Count == 0;
    }

    string? Text(JsonElement el, string name, string path, bool required = false)
    {
        if (!el.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required) _errors.Add($"{path}.{name} is required.");
            return null;
        }
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            _errors.Add($"{path}.{name} must be a non-blank string.");
            return null;
        }
        return Garbled(value.GetString()!.Trim(), $"{path}.{name}");
    }

    // Every string a finding carries passes here, so text garbled on its way from the record is refused before it is drafted.
    string Garbled(string text, string path)
    {
        if (GarbledText.Find(text) is { } garbled) _errors.Add(GarbledText.Describe(path, garbled));
        return text;
    }

    string? Choice(JsonElement el, string name, string path, IReadOnlyList<string> allowed, bool required)
    {
        string? value = Text(el, name, path, required)?.ToLowerInvariant().Replace('_', ' ');
        if (value is null) return null;
        if (!allowed.Contains(value))
        {
            _errors.Add($"{path}.{name} must be one of {string.Join(", ", allowed)}, got \"{value}\".");
            return null;
        }
        return value;
    }
}
