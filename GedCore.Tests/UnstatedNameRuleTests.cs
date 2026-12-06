using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN533 (UnstatedNameRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class UnstatedNameRuleTests
{
    static IReadOnlyList<GedDiagnostic> Named(string name, string text) =>
        Check(Document(), Changeset(Vital("NAME", $"\"value\": \"{name}\"", Cite(2, text))), [Finding("F-1", text)]);

    [Fact]
    public void AnInitialOnlyTheSurnameBeginsWith_IsWarned()
    {
        var diagnostic = Single(Named("Elizabeth K. /Smith/", "Elizabeth D Smith"), "GEN533");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("\"K.\" is stated in no cited text", diagnostic.Message);
    }

    [Fact]
    public void AnAbbreviatedGivenName_IsTheSameName() => None(Named("William /Smith/", "Wm Smith"), "GEN533");

    [Fact]
    public void AnInitialAGivenNameBegins_IsStated() => None(Named("John E. /Smith/", "John Edward Smith"), "GEN533");

    [Fact]
    public void ANewPersonsMiddleName_IsCheckedAgainstTheItemsCitations()
    {
        string link = """{ "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI1@", "husb": "@I1@", "familyCitations": [CITE] }"""
            .Replace("CITE", Cite(2, "Mary Smith, daughter of John Smith"));

        var diagnostics = Check(Document(), Changeset(link, people: """{ "xref": "@NewI1@", "name": "Mary Dudley /Smith/", "sex": "F" }"""),
            [Finding("F-1", "Mary Smith, daughter of John Smith")]);

        Assert.Contains("\"Dudley\"", Single(diagnostics, "GEN533").Message);
    }
}
