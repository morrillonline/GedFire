using System.Text.RegularExpressions;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN532: a place whose first level names a word no cited text states. Only the first level is read, without a trailing
/// County, Co., Parish, Township or Twp.; the higher levels are jurisdiction. Cleared by commentary.
/// </summary>
internal sealed partial class UnstatedPlaceRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.WrittenPlace is not null))
        {
            var text = context.TextOf(write.Citations);
            if (text.IsEmpty) continue;

            string level = JurisdictionWord().Replace(write.WrittenPlace!.Split(',')[0].Trim(), "");
            var missing = CitedText.Words(level).Where(w => w.Length >= 3 && w.Any(char.IsLetter) && !text.HasWord(w)).Distinct().ToList();
            if (missing.Count > 0)
                report.WarnUnlessExplained("GEN532", EvidenceContext.HasCommentary(write.Citations),
                    $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} place \"{write.WrittenPlace}\": " +
                    $"{string.Join(", ", missing.Select(w => $"\"{w}\""))} is stated in no cited text.", write.Record, write.Tag);
        }
    }

    [GeneratedRegex(@"\s+(County|Co\.?|Parish|Township|Twp\.?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex JurisdictionWord();
}
