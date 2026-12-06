using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN405 for a wife the changeset creates (NewWifeSurnameRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class NewWifeSurnameRuleTests
{
    static IReadOnlyList<GedDiagnostic> NewWife(string name, string? commentary = null, string? record = null)
    {
        string spouse = $$"""{ "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@", "familyCitations": [{{Cite(2, "John Smith and Mary Smith, his wife", commentary)}}] }""";
        return Check(Document(), Changeset(spouse, people: $$"""{ "xref": "@NewI1@", "name": "{{name}}", "sex": "F" }"""),
            [Finding("F-1", "John Smith and Mary Smith, his wife", record)]);
    }

    [Fact]
    public void ANewWifeWithHerHusbandsSurname_IsWarned()
    {
        var diagnostic = Single(NewWife("Mary /Smith/"), "GEN405");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("use Unknown when the maiden name is not known", diagnostic.Message);
    }

    [Fact]
    public void Commentary_LowersItToInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info, Single(NewWife("Mary /Smith/", "Her father was John's uncle; both were born Smith."), "GEN405").Severity);

    [Fact]
    public void AFindingOfHerItemGivingThatMaidenName_LowersItToInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info,
            Single(NewWife("Mary /Smith/", record: """{ "persons": [{ "name": "Mary Smith", "maidenName": "Smith" }] }"""), "GEN405").Severity);

    [Fact]
    public void ANewWifeWithAnotherSurname_IsNotFlagged() => None(NewWife("Mary /Jones/"), "GEN405");
}
