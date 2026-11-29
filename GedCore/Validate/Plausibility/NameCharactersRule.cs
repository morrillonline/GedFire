using GedCore.Apply;

namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN401: disallowed characters in a name (an Error, so a changeset cannot introduce them); GEN404: punctuation
/// used as a placeholder. A house policy (see <see cref="NameCharacterPolicy"/>), not a FamilySearch or Gramps rule.
/// </summary>
internal sealed class NameCharactersRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            foreach (var nameRec in indi.ChildrenByTag("NAME"))
            {
                string raw = nameRec.FullValue();
                var invalid = NameCharacterPolicy.DisallowedCharacters(raw);
                if (invalid.Count > 0)
                    diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Error, "GEN401",
                        $"{indi.Xref} NAME \"{raw}\" contains disallowed character(s): {string.Join(" ", invalid)}; " +
                        AdviceFor(invalid),
                        indi.Xref, "NAME"));

                if (NameCharacterPolicy.HasPlaceholderPunctuation(raw))
                    diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN404",
                        $"{indi.Xref} NAME \"{raw}\" uses punctuation as a placeholder; " +
                        "use Unknown when a name part is unknown",
                        indi.Xref, "NAME"));
            }
        }
    }

    // A question mark marks a guess ("Polly?"), which belongs in a footnote, not in the name.
    static string AdviceFor(IReadOnlyList<string> invalid) =>
        invalid.Contains("?")
            ? "put a suspected name in a footnote and use Unknown in the name field"
            : "use Unknown for an unknown part, NICK for a nickname, NSFX for a suffix";
}
