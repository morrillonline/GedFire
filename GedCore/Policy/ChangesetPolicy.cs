using System.Text.Json;
using System.Text.RegularExpressions;
using GedCore.Drafting;
using GedCore.Validate.Evidence;

namespace GedCore.Policy;

/// <summary>
/// The editorial rules a server enforces on every changeset it validates or applies.
/// Loaded from a JSON file; every key is optional and an absent rule is not enforced:
/// <c>bannedPhrases</c>, <c>bannedPatterns</c> (regular expressions), and
/// <c>deathPlaceEvidence</c> (a regular expression). Three keys tune check_plausibility's evidence checks instead:
/// <c>sourceTitleScope</c> ("collection"), <c>noteEventWords</c> (tag → regular expression) and <c>requireDate</c> (tags).
/// </summary>
public sealed class ChangesetPolicy
{
    static readonly string[] KnownKeys =
        ["bannedPhrases", "bannedPatterns", "deathPlaceEvidence", "sourceTitleScope", "noteEventWords", "requireDate"];

    public IReadOnlyList<string> BannedPhrases { get; private init; } = [];
    public IReadOnlyList<string> BannedPatterns { get; private init; } = [];

    /// <summary><see cref="BannedPatterns"/> compiled as the policy matches them: ignoring case.</summary>
    public IReadOnlyList<Regex> BannedExpressions { get; private init; } = [];
    public string? DeathPlaceEvidence { get; private init; }

    /// <summary>What the evidence checks read from the policy.</summary>
    public EvidenceOptions EvidenceOptions { get; private init; } = EvidenceOptions.None;

    IReadOnlyList<IPolicyRule> _rules = [];

    /// <exception cref="FormatException">The policy is not valid JSON, names an unknown key, or holds a malformed rule.</exception>
    public static ChangesetPolicy Load(Stream stream)
    {
        JsonElement root;
        try { root = JsonDocument.Parse(stream).RootElement; }
        catch (JsonException ex) { throw new FormatException($"policy file is not valid JSON: {ex.Message}"); }

        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("policy file must be a JSON object.");
        if (root.TryGetProperty("verificationNote", out _))
            throw new FormatException("policy file has \"verificationNote\", which is no longer supported: GedFire never writes verification notes, " +
                "because a person's notes hold only their life story. Delete the key.");
        foreach (var property in root.EnumerateObject().Where(p => !KnownKeys.Contains(p.Name)))
            throw new FormatException($"policy file has unknown key \"{property.Name}\"; accepted keys: {string.Join(", ", KnownKeys)}.");

        var bannedPatterns = ReadStrings(root, "bannedPatterns");
        var policy = new ChangesetPolicy
        {
            BannedPhrases = ReadStrings(root, "bannedPhrases"),
            BannedPatterns = bannedPatterns,
            BannedExpressions = [.. bannedPatterns.Select(p => Compile("bannedPatterns", p))],
            DeathPlaceEvidence = ReadString(root, "deathPlaceEvidence"),
            EvidenceOptions = new EvidenceOptions
            {
                CollectionSourceTitles = ReadSourceTitleScope(root),
                NoteEventWords = ReadNoteEventWords(root),
                RequireDate = [.. ReadStrings(root, "requireDate").Select(tag => Tag("requireDate", tag))],
            },
        };
        policy._rules = policy.BuildRules();
        return policy;
    }

    /// <summary>Every violation of the policy in the selected items of a changeset's JSON (all items when none are given); empty when it complies.</summary>
    /// <param name="document">What the document already holds; nothing when omitted.</param>
    public IReadOnlyList<string> Check(
        string changesetJson, IReadOnlySet<int>? selectedItems = null, IRecordHistory? document = null)
    {
        using var json = JsonDocument.Parse(changesetJson);
        var items = PolicyItem.Read(json.RootElement, selectedItems);
        document ??= EmptyHistory.Instance;
        return [.. _rules.SelectMany(rule => rule.Check(items, document)).Select(v => $"policy: {v}")];
    }

    /// <summary>Each banned phrase or pattern that <paramref name="text"/> contains, as a sentence naming it.</summary>
    public IEnumerable<string> BannedProseIn(string text)
    {
        foreach (string phrase in BannedPhrases.Where(p => text.Contains(p, StringComparison.OrdinalIgnoreCase)))
            yield return $"contains banned phrase \"{phrase.Trim()}\"";
        foreach (var pattern in BannedExpressions)
            if (pattern.Match(text) is { Success: true } hit)
                yield return $"contains \"{hit.Value}\", which matches banned pattern /{pattern}/";
    }

    sealed class EmptyHistory : IRecordHistory
    {
        public static readonly EmptyHistory Instance = new();
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
    }

    List<IPolicyRule> BuildRules()
    {
        var rules = new List<IPolicyRule>();
        if (BannedPhrases.Count > 0 || BannedPatterns.Count > 0)
        {
            rules.Add(new BannedProseRule(BannedPhrases, BannedExpressions));
            rules.Add(new BannedPagePartRule(BannedPhrases, BannedExpressions));
        }
        if (DeathPlaceEvidence is { } evidence) rules.Add(new DeathPlaceEvidenceRule(Compile("deathPlaceEvidence", evidence)));
        return rules;
    }

    static Regex Compile(string key, string pattern)
    {
        try { return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        catch (ArgumentException ex) { throw new FormatException($"policy \"{key}\" holds an invalid regular expression \"{pattern}\": {ex.Message}"); }
    }

    static List<string> ReadStrings(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var element)) return [];
        if (element.ValueKind != JsonValueKind.Array
            || element.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(e.GetString())))
            throw new FormatException($"policy \"{key}\" must be an array of non-blank strings.");
        return [.. element.EnumerateArray().Select(e => e.GetString()!)];
    }

    static string? ReadString(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var element)) return null;
        if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
            throw new FormatException($"policy \"{key}\" must be a non-blank string.");
        return element.GetString();
    }

    static bool ReadSourceTitleScope(JsonElement root) => ReadString(root, "sourceTitleScope") switch
    {
        null => false,
        "collection" => true,
        var other => throw new FormatException($"policy \"sourceTitleScope\" must be \"collection\", not \"{other}\"."),
    };

    static Dictionary<string, Regex> ReadNoteEventWords(JsonElement root)
    {
        var words = new Dictionary<string, Regex>(StringComparer.Ordinal);
        if (!root.TryGetProperty("noteEventWords", out var element)) return words;
        if (element.ValueKind != JsonValueKind.Object)
            throw new FormatException("policy \"noteEventWords\" must be an object from a GEDCOM tag to a regular expression, such as {\"BIRT\": \"\\\\bborn\\\\b\"}.");
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.Value.GetString()))
                throw new FormatException($"policy \"noteEventWords\".{property.Name} must be a non-blank regular expression.");
            words[Tag("noteEventWords", property.Name)] = Compile("noteEventWords", property.Value.GetString()!);
        }
        return words;
    }

    // A GEDCOM tag: upper-case letters, digits and underscores.
    static string Tag(string key, string tag) =>
        Regex.IsMatch(tag, "^_?[A-Z][A-Z0-9_]*$") ? tag : throw new FormatException($"policy \"{key}\" names \"{tag}\", which is not a GEDCOM tag such as BURI.");
}
