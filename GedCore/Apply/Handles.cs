using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Contract;

namespace GedCore.Apply;

/// <summary>One fact, citation or note a record holds: its handle, and a description for a reader.</summary>
public sealed record HeldItem(string Handle, string Item);

/// <summary>A changeset with every "at" handle written out as the fields it stands for.</summary>
public sealed record HandleExpansion(string Json, IReadOnlyList<string> Errors)
{
    /// <summary>The path of each op whose handle was refused, such as "items[0].ops[1]".</summary>
    public IReadOnlySet<string> Failed { get; init; } = new HashSet<string>();
}

/// <summary>
/// Short codes for the facts, citations and notes a tree holds, computed from what each is and where it sits, so none is
/// stored. A fact's code covers its value, date and place only: adding a citation does not change it.
/// </summary>
public static class Handles
{
    public const string Pattern = "^@[^@]+@:[0-9a-f]{8}$";

    const int ListedOnRefusal = 30;

    enum ItemKind { Fact, Citation, Note }

    // The op fields that name the item: those that reach its holder, then those that pick it there.
    sealed record Entry(string Handle, ItemKind Kind, string Description, JsonObject Holder, JsonObject Own);

    public static IReadOnlyList<HeldItem> Of(GedRecord record) => [.. Entries(record).Select(e => new HeldItem(e.Handle, e.Description))];

    /// <summary>The end of a refusal for a selector that picks none or several: the items to choose from, by handle.</summary>
    public static string Choices(GedRecord record, string? fact)
    {
        var choices = Entries(record)
            .Where(e => fact is null ? e.Kind == ItemKind.Note : e.Kind == ItemKind.Fact && e.Own["fact"]!.ToString() == fact)
            .ToList();
        return choices.Count == 0 ? "" : $"; give as \"at\" one of: {Listing(choices)}";
    }

    static string Listing(IEnumerable<Entry> entries) =>
        string.Join("; ", entries.Take(ListedOnRefusal).Select(e => $"{e.Handle} {e.Description}"));

    /// <param name="tree">The tree the handles were read from; asked only when an op has one.</param>
    public static HandleExpansion Expand(string json, Func<GedDocument> tree)
    {
        if (!json.Contains("\"at\"", StringComparison.Ordinal)) return new(json, []);
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return new(json, []); }

        var ops = Ops(root).Where(o => o.Op.ContainsKey("at")).ToList();
        if (ops.Count == 0) return new(json, []);

        var document = tree();
        var errors = new List<string>();
        var failed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (op, path) in ops)
        {
            int before = errors.Count;
            Write(op, document, errors);
            if (errors.Count > before) failed.Add(path);
        }
        string expanded = root!.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return new(expanded, errors) { Failed = failed };
    }

    static IEnumerable<(JsonObject Op, string Path)> Ops(JsonNode? root)
    {
        foreach (string group in new[] { "newSources", "items" })
        {
            if ((root as JsonObject)?[group] is not JsonArray entries) continue;
            for (int i = 0; i < entries.Count; i++)
            {
                if ((entries[i] as JsonObject)?["ops"] is not JsonArray ops) continue;
                for (int j = 0; j < ops.Count; j++)
                    if (ops[j] is JsonObject op) yield return (op, $"{group}[{i}].ops[{j}]");
            }
        }
    }

    static void Write(JsonObject op, GedDocument document, List<string> errors)
    {
        string kind = op["op"]?.ToString() ?? "";
        string handle = op["at"]?.ToString() ?? "";
        string xref = handle.Split(':')[0];
        if (!document.ByXref.TryGetValue(xref, out var record))
        {
            errors.Add($"{kind}: \"at\" {handle} names no record of the tree; a handle reads such as \"@I1@:1a2b3c4d\"");
            return;
        }
        var held = Entries(record).ToList();
        if (held.FirstOrDefault(e => e.Handle == handle) is not { } entry)
        {
            errors.Add($"{kind}: \"at\" {handle} matches nothing on {xref}, which may have changed since it was read. It holds: " +
                       Listing(held));
            return;
        }
        if (Fields(kind, entry, op, out string? fault) is not { } fields)
        {
            errors.Add($"{kind}: \"at\" {handle} is {entry.Description}, {fault}");
            return;
        }
        op.Remove("at");
        foreach (var (name, value) in fields)
            if (op[name] is null) op[name] = value!.DeepClone();
            else if (!JsonNode.DeepEquals(op[name], value))
                errors.Add($"{kind}: \"{name}\" differs from what \"at\" {handle} stands for; give one or the other");
    }

    // The fields the handle supplies to this kind of op, or why the op cannot take it.
    static List<KeyValuePair<string, JsonNode?>>? Fields(string op, Entry entry, JsonObject given, out string? fault)
    {
        fault = null;
        var fields = entry.Holder.ToList();
        switch (op, entry.Kind)
        {
            case ("createOrUpdateVital" or "deleteVital", ItemKind.Fact):
            case ("createOrUpdateNote", ItemKind.Fact):
            case ("createOrUpdateCitation" or "deleteCitation" or "deleteCitationText" or "deleteCitationPagePart", ItemKind.Fact):
                fields.AddRange(entry.Own);
                return fields;
            case ("createOrUpdateNote" or "deleteNote", ItemKind.Note):
                fields.AddRange(entry.Own);
                if (op == "deleteNote") fields.RemoveAll(f => f.Key == "match");
                return fields;
            case ("createOrUpdateCitation", ItemKind.Note):
                fields.AddRange(entry.Own);
                return fields;
            case ("deleteCitation" or "deleteCitationText" or "deleteCitationPagePart", ItemKind.Citation):
                fields.AddRange(entry.Own.Where(f => f.Key != "commentary" || op == "deleteCitation"));
                return fields;
            case ("createOrUpdateCitation", ItemKind.Citation):
                if (given["citations"] is not JsonArray { Count: 1 } citations || citations[0] is not JsonObject citation)
                {
                    fault = "so give exactly one entry in citations";
                    return null;
                }
                // Source and page are what the op finds a citation by, so a different one would add a second citation.
                foreach (var (name, value) in entry.Own.Where(f => f.Key != "commentary" && f.Value?.ToString() != ""))
                    if (citation[name] is null) citation[name] = value!.DeepClone();
                    else if (name != "quay" && !JsonNode.DeepEquals(citation[name], value))
                    {
                        fault = $"and the entry gives another {name}; to change it, delete this citation and add the new one";
                        return null;
                    }
                return fields;
            default:
                fault = "which this op does not address";
                return null;
        }
    }

    static IEnumerable<Entry> Entries(GedRecord record)
    {
        if (record.Xref is not { } xref || record.Tag is not ("INDI" or "FAM")) yield break;
        var self = new JsonObject { ["record"] = xref };
        var level = new JsonObject { ["record"] = xref, ["recordLevel"] = true };
        foreach (var child in record.Children)
        {
            if (child.Tag == "SOUR") yield return Citation(xref, "", child, level);
            else if (child.Tag == "NOTE" && !child.IsPointerValue)
                foreach (var entry in Note(xref, "", "", child, self)) yield return entry;
            else if (CreateOrUpdateVitalOp.IsFactTag(child.Tag))
                foreach (var entry in Fact(xref, child, self)) yield return entry;
        }
    }

    static IEnumerable<Entry> Fact(string xref, GedRecord fact, JsonObject self)
    {
        string date = fact.FirstChild("DATE")?.Value ?? "";
        string place = fact.FirstChild("PLAC")?.Value ?? "";
        string identity = $"{fact.Tag}|{fact.FullValue()}|{date}|{place}";
        string described = string.Join(" ", new[] { fact.Tag, fact.FullValue(), date, place }.Where(p => p.Length > 0));
        var own = new JsonObject { ["fact"] = fact.Tag, ["match"] = Match(fact, date, place) };
        yield return new Entry(Code(xref, identity), ItemKind.Fact, described, self, own);

        var holder = new JsonObject { ["record"] = xref };
        foreach (var (name, value) in own) holder[name] = value!.DeepClone();
        foreach (var child in fact.Children)
            if (child.Tag == "SOUR") yield return Citation(xref, identity, child, holder);
            else if (child.Tag == "NOTE" && !child.IsPointerValue)
                foreach (var entry in Note(xref, identity, described, child, holder)) yield return entry;
    }

    // Every field the tag can carry is given, a blank one included, so the match names this instance and no other.
    static JsonObject Match(GedRecord fact, string date, string place)
    {
        var payload = FactPayloads.Of(fact.Tag);
        var match = new JsonObject();
        if (payload != FactPayload.Event) match["value"] = fact.FullValue();
        if (payload != FactPayload.Text)
        {
            match["date"] = date;
            match["place"] = place;
        }
        return match;
    }

    static IEnumerable<Entry> Note(string xref, string parent, string under, GedRecord note, JsonObject holder)
    {
        string text = note.FullValue();
        string identity = $"{parent}/NOTE|{text}";
        string excerpt = text.Length > 40 ? text[..40] + "…" : text;
        string described = $"{(under.Length > 0 ? under + " > " : "")}note \"{excerpt}\"";
        var own = new JsonObject { ["note"] = text };
        yield return new Entry(Code(xref, identity), ItemKind.Note, described, holder, own);

        var address = (JsonObject)holder.DeepClone();
        address.Remove("recordLevel");
        address["note"] = text;
        foreach (var citation in note.ChildrenByTag("SOUR")) yield return Citation(xref, identity, citation, address);
    }

    static Entry Citation(string xref, string parent, GedRecord citation, JsonObject holder)
    {
        string page = citation.FirstChild("PAGE")?.Value ?? "";
        string quay = citation.FirstChild("QUAY")?.Value ?? "";
        bool voided = citation.Value == GedRecord.VoidPointer;
        string comment = voided ? citation.FirstChild("NOTE")?.FullValue() ?? "" : "";
        var own = new JsonObject { ["source"] = citation.Value };
        if (voided) own["commentary"] = comment;
        else own["page"] = page;
        if (int.TryParse(quay, out int grade)) own["quay"] = grade;
        string described = $"cites {citation.Value}{(page.Length > 0 ? $" \"{page}\"" : "")}{(quay.Length > 0 ? $" QUAY {quay}" : "")}";
        return new Entry(Code(xref, $"{parent}/SOUR|{citation.Value}|{page}|{quay}|{comment}"), ItemKind.Citation, described, holder, own);
    }

    static string Code(string xref, string identity) =>
        $"{xref}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..8]}";
}
