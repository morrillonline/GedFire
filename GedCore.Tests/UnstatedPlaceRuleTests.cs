using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN532 (UnstatedPlaceRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class UnstatedPlaceRuleTests
{
    static IReadOnlyList<GedDiagnostic> Placed(string place, string text) =>
        Check(Document(), Changeset(Vital("DEAT", $"\"place\": \"{place}\"", Cite(2, text))), [Finding("F-1", text)]);

    [Fact]
    public void ATownNoCitedTextNames_IsWarned()
    {
        var diagnostic = Single(Placed("Derby, Orleans, Vermont", "died at Holland, Vermont"), "GEN532");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("\"derby\" is stated in no cited text", diagnostic.Message);
    }

    [Fact]
    public void ATrailingCountyWord_IsNotRequired() => None(Placed("Stanstead Co., Quebec", "died in Stanstead"), "GEN532");

    [Fact]
    public void OnlyTheFirstLevel_IsCompared() => None(Placed("Holland, Orleans, Vermont", "died at Holland"), "GEN532");
}
