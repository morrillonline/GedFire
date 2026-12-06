namespace GedCore.Validate.Evidence;

/// <summary>The diagnostics the evidence rules raise. A rule cleared by commentary reports at Info when the write has commentary.</summary>
internal sealed class EvidenceReport
{
    public List<GedDiagnostic> Diagnostics { get; } = [];

    public void Warn(string code, string message, string? xref, string tag) =>
        Diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, code, message, xref, tag));

    public void Info(string code, string message, string? xref, string tag) =>
        Diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Info, code, message, xref, tag));

    public void WarnUnlessExplained(string code, bool explained, string message, string? xref, string tag)
    {
        if (explained) Info(code, $"{message} Commentary is given; the reviewer judges it.", xref, tag);
        else Warn(code, message, xref, tag);
    }
}
