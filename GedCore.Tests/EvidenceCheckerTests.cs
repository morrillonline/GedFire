using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary><see cref="EvidenceChecker.Check"/>: the plausibility diagnostics it carries through and regrades.</summary>
public class EvidenceCheckerTests
{
    const string HeldBirth = """
        1 BIRT
        2 DATE 5 JUN 1850
        """;

    static IReadOnlyList<GedDiagnostic> LoseTheDay(string? commentary) =>
        Check(Document(HeldBirth), Changeset(Vital("BIRT", "\"date\": \"1850\"", Cite(2, "born 1850", commentary))), [Finding("F-1", "born 1850")]);

    [Fact]
    public void ALessSpecificReplacement_StaysAWarning() =>
        Assert.Equal(GedDiagnosticSeverity.Warning, Single(LoseTheDay(null), "GEN201").Severity);

    [Fact]
    public void ALessSpecificReplacementWithCommentary_IsInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info, Single(LoseTheDay("The register's day is a transcription error."), "GEN201").Severity);

    [Fact]
    public void TheDiagnostics_AreOrderedBySeverityThenCode()
    {
        var diagnostics = LoseTheDay(null);

        Assert.Equal(diagnostics.OrderBy(d => d.Severity).ThenBy(d => d.Code, StringComparer.Ordinal), diagnostics);
    }
}
