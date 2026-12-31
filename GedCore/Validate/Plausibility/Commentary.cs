namespace GedCore.Validate.Plausibility;

/// <summary>A finding whose flagged facts carry commentary on a citation is Info: the explanation is there to judge.</summary>
internal static class Commentary
{
    public static GedDiagnostic Regrade(GedDiagnostic diagnostic, params IEnumerable<GedRecord?> flagged) =>
        flagged.Any(IsOn)
            ? diagnostic with { Severity = GedDiagnosticSeverity.Info, Message = $"{diagnostic.Message}. Commentary is given; the reviewer judges it." }
            : diagnostic;

    // Looked for on the structure's own citations, commentary-only ones included.
    static bool IsOn(GedRecord? structure) =>
        structure?.ChildrenByTag("SOUR").Any(s => s.ChildrenByTag("NOTE").Any(n => n.FullValue().Trim().Length > 0)) == true;
}
