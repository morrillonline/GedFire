using System.Text.Json.Serialization;
using GedCore.Points;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The shared result shape for validate_changeset and apply_changeset: a
// straight mapping of GedCore.Apply.ApplyResult. Deltas and mintedXrefs are
// always empty for validate_changeset (dry-run stops before either is
// computed) and for an apply_changeset run whose ops were all no-ops.
// copiedSources names the source used in place of each shared source an item
// updated (a fresh copy, or an existing source that is exactly the updated one).
// pointsPreview is set only by validate_changeset when the caller supplied cards;
// earned and earnedTotal only when the caller asked with earned: true.
// ---------------------------------------------------------------------------

public sealed record ChangesetResult(
    bool Success,
    List<string> Log,
    List<string> Errors,
    Dictionary<string, int> Deltas,
    Dictionary<string, string> MintedXrefs,
    Dictionary<string, string> CopiedSources,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PointsPreview? PointsPreview = null)
{
    /// <summary>The path the result was also written to when reportPath was given.</summary>
    public string? ReportWrittenTo { get; init; }

    /// <summary>True only when every selected op only strips a citation's quoted text; absent otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StripOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrippedCitations { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrippedCharacters { get; init; }

    /// <summary>True only when every selected op only removes a part of a citation's page; absent otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? PageOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PagesChanged { get; init; }

    /// <summary>The finding files apply_changeset marked consumed; absent when it was given none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? FindingsMarked { get; init; }

    /// <summary>Every card the run earns, drawn or not; absent unless earned: true was given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<GedFire.TargetSelection.EarnedCard>? Earned { get; init; }

    /// <summary>The sum of <see cref="Earned"/>'s points; absent unless earned: true was given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? EarnedTotal { get; init; }

    /// <summary>This result listing <paramref name="earned"/> and their total.</summary>
    public ChangesetResult WithEarned(IReadOnlyList<GedFire.TargetSelection.EarnedCard> earned) =>
        this with { Earned = earned, EarnedTotal = earned.Sum(c => c.Points) };

    /// <summary>This result reporting <paramref name="strip"/> and <paramref name="pages"/>, when there are any.</summary>
    public ChangesetResult WithStrip(GedCore.Apply.QuotationStrip? strip, GedCore.Apply.PageStrip? pages = null)
    {
        var result = strip is null ? this : this with { StripOnly = true, StrippedCitations = strip.Citations, StrippedCharacters = strip.Characters };
        return pages is null ? result : result with { PageOnly = true, PagesChanged = pages.Pages };
    }
}

/// <summary>
/// The quiet response validate_changeset and apply_changeset return when reportPath is
/// given without verbose: the counts of the result the report file holds in full, so a
/// run per item does not fill the caller's context with data it will read from the file.
/// </summary>
public sealed record ChangesetRunDigest(
    bool Success,
    IReadOnlyList<int> Items,
    int ErrorCount,
    int LogCount,
    Dictionary<string, int> Deltas,
    int MintedXrefCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PointsPreviewTotal,
    string ReportWrittenTo)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StripOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrippedCitations { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StrippedCharacters { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? PageOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PagesChanged { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? FindingsMarked { get; init; }

    /// <summary>The run's earned total; absent unless earned: true was given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? EarnedTotal { get; init; }

    /// <summary>The digest of <paramref name="result"/> after it was written to its report file.</summary>
    public static ChangesetRunDigest Of(ChangesetResult result, IReadOnlyList<int> items) =>
        new(result.Success, items, result.Errors.Count, result.Log.Count, result.Deltas,
            result.MintedXrefs.Count, result.PointsPreview?.Total, result.ReportWrittenTo!)
        {
            StripOnly = result.StripOnly,
            StrippedCitations = result.StrippedCitations,
            StrippedCharacters = result.StrippedCharacters,
            PageOnly = result.PageOnly,
            PagesChanged = result.PagesChanged,
            FindingsMarked = result.FindingsMarked,
            EarnedTotal = result.EarnedTotal,
        };
}
