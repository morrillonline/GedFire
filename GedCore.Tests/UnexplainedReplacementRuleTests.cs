using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN541 (UnexplainedReplacementRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class UnexplainedReplacementRuleTests
{
    internal static readonly string HeldDeath = """
        1 DEAT
        2 DATE 3 AUG 1890
        2 SOUR @S1@
        3 PAGE p. 9
        3 QUAY 3
        """;

    static IReadOnlyList<GedDiagnostic> Replace(string citations) =>
        Check(Document(HeldDeath), Changeset(Vital("DEAT", "\"date\": \"14 AUG 1890\"", citations, "\"replacedCitations\": \"drop\"")),
            [Finding("F-1", "died 14 Aug 1890")]);

    [Fact]
    public void AReplacementThatDropsCitations_IsWarned()
    {
        var diagnostic = Single(Replace(Cite(3, "died 14 Aug 1890")), "GEN541");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("removes 1 citation(s)", diagnostic.Message);
    }

    [Fact]
    public void Commentary_LowersItToInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info,
            Single(Replace(Cite(3, "died 14 Aug 1890", "The death certificate, made at the time, outweighs the family record.")), "GEN541").Severity);

    [Fact]
    public void AReplacementThatKeepsTheCitations_IsNotWarned() =>
        None(Check(Document(HeldDeath), Changeset(Vital("DEAT", "\"date\": \"14 AUG 1890\"", Cite(3, "died 14 Aug 1890"))),
            [Finding("F-1", "died 14 Aug 1890")]), "GEN541");
}
