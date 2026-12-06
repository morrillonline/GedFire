using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN601 (UndatedFactRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class UndatedFactRuleTests
{
    static IReadOnlyList<Validate.GedDiagnostic> Written(string fact, string payload, EvidenceOptions? options = null) =>
        Check(Document(), Changeset(Vital(fact, payload, Cite(2, "Bath, Maine 1880"), "\"mode\": \"add\"")), [Finding("F-1", "Bath, Maine 1880")], options);

    [Fact]
    public void ACensusWithoutADate_IsWarned() => Single(Written("CENS", "\"place\": \"Bath, Maine\""), "GEN601");

    [Fact]
    public void ADatedCensus_IsNotWarned() => None(Written("CENS", "\"date\": \"1880\", \"place\": \"Bath, Maine\""), "GEN601");

    [Fact]
    public void RequireDate_AddsATag()
    {
        None(Written("BURI", "\"place\": \"Bath, Maine\""), "GEN601");
        Single(Written("BURI", "\"place\": \"Bath, Maine\"", new EvidenceOptions { RequireDate = ["BURI"] }), "GEN601");
    }
}
