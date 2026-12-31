namespace GedCore.Apply;

/// <summary>What one or more runs wrote that biography credit is judged from.</summary>
internal sealed class BiographyEvidence
{
    readonly Dictionary<string, List<BiographyCitation>> _citations = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<string>> _texts = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _sourceOrigins = new(StringComparer.Ordinal);

    /// <summary>The citations biography notes added, by person.</summary>
    public IReadOnlyDictionary<string, List<BiographyCitation>> Citations => _citations;

    /// <summary>The texts of the biography notes written, by person.</summary>
    public IReadOnlyDictionary<string, List<string>> Texts => _texts;

    /// <summary>The source a copy made by a run stands in for; any other source stands for itself.</summary>
    public string Original(string source) => _sourceOrigins.GetValueOrDefault(source, source);

    public static BiographyEvidence Of(ApplyState state)
    {
        var evidence = new BiographyEvidence();
        Append(evidence._citations, state.BiographyCitationsAdded);
        Append(evidence._texts, state.BiographyTextsWritten);
        foreach (var (original, copy) in state.CopiedSources) evidence._sourceOrigins.TryAdd(copy, original);
        return evidence;
    }

    /// <summary>Adds what a later run wrote.</summary>
    public void Add(BiographyEvidence later)
    {
        Append(_citations, later._citations);
        Append(_texts, later._texts);
        foreach (var (copy, original) in later._sourceOrigins) _sourceOrigins.TryAdd(copy, Original(original));
    }

    /// <summary>The same evidence with what was written on each merged duplicate on its survivor.</summary>
    public BiographyEvidence OnSurvivors(IReadOnlyList<(string Survivor, string Duplicate)> merges)
    {
        var moved = new BiographyEvidence();
        moved.Add(this);
        foreach (var (survivor, duplicate) in merges)
        {
            Move(moved._citations, duplicate, survivor);
            Move(moved._texts, duplicate, survivor);
        }
        return moved;
    }

    static void Append<T>(Dictionary<string, List<T>> into, IReadOnlyDictionary<string, List<T>> from)
    {
        foreach (var (person, written) in from)
        {
            if (!into.TryGetValue(person, out var list)) into[person] = list = [];
            list.AddRange(written);
        }
    }

    static void Move<T>(Dictionary<string, List<T>> written, string from, string to)
    {
        if (written.Remove(from, out var moved)) Append(written, new Dictionary<string, List<T>> { [to] = moved });
    }
}
