using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN542 (UncitedConflictRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class UncitedConflictRuleTests
{
    const string TwoDeathDates = """
        [{ "id": "F-1", "item": 1, "claims": [{ "record": "@I1@", "fact": "DEAT", "date": "3 AUG 1890" }] },
         { "id": "F-2", "item": 1, "claims": [{ "record": "@I1@", "fact": "DEAT", "date": "14 AUG 1890" }] }]
        """;

    static IReadOnlyList<GedDiagnostic> Death(string citations) =>
        Check(Document(), Changeset(Vital("DEAT", "\"date\": \"3 AUG 1890\"", citations), TwoDeathDates),
            [Finding("F-1", "died 3 Aug 1890"), Finding("F-2", "died 14 Aug 1890")]);

    static readonly string Second = Cite(1, "died 14 Aug 1890", finding: "F-2", page: "p. 2");

    [Fact]
    public void AConflictingFindingTheFactDoesNotCite_IsWarned()
    {
        var diagnostic = Single(Death(Cite(2, "died 3 Aug 1890")), "GEN542");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("finding F-2 (14 AUG 1890), which the fact does not cite", diagnostic.Message);
    }

    [Fact]
    public void BothCitedWithoutCommentary_IsStillWarned() =>
        Assert.Equal(GedDiagnosticSeverity.Warning, Single(Death(Cite(2, "died 3 Aug 1890") + ", " + Second), "GEN542").Severity);

    [Fact]
    public void BothCitedWithCommentary_IsInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info,
            Single(Death(Cite(2, "died 3 Aug 1890", "The register was written the day after the death.") + ", " + Second), "GEN542").Severity);
}
