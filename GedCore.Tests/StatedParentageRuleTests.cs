using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN606 (StatedParentageRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class StatedParentageRuleTests
{
    const string Text = "John Smith, head; Mary Smith, daughter";

    static IReadOnlyList<GedDiagnostic> NewDaughter(string relationships, string? commentary = null)
    {
        string link = $$"""{ "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI1@", "husb": "@I1@", "familyCitations": [{{Cite(2, Text, commentary)}}] }""";
        string record = $$"""{ "persons": [{ "name": "John Smith", "xref": "@I1@" }, { "name": "Mary Smith" }], "relationships": [{{relationships}}] }""";
        return Check(Document(), Changeset(link, people: """{ "xref": "@NewI1@", "name": "Mary /Smith/", "sex": "F" }"""), [Finding("F-1", Text, record)]);
    }

    [Fact]
    public void ARecordStatingTheChildsParent_Passes() => None(NewDaughter("""{ "type": "child-of", "from": 1, "to": 0 }"""), "GEN606");

    [Fact]
    public void ARecordStatingTheParentOfTheChild_Passes() => None(NewDaughter("""{ "type": "parent-of", "from": 0, "to": 1 }"""), "GEN606");

    [Fact]
    public void ARecordStatingNoParentage_IsWarned() =>
        Assert.Equal(GedDiagnosticSeverity.Warning, Single(NewDaughter("""{ "type": "sibling-of", "from": 0, "to": 1 }"""), "GEN606").Severity);

    [Fact]
    public void Commentary_LowersItToInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info,
            Single(NewDaughter("", "The household lists her as daughter; the head is her father."), "GEN606").Severity);
}
