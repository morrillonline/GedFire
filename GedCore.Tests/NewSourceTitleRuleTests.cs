using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN581, GEN582 and GEN583 (NewSourceTitleRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class NewSourceTitleRuleTests
{
    const string Held = """
        0 @S2@ SOUR
        1 TITL Find a Grave
        """;

    static IReadOnlyList<GedDiagnostic> NewSource(string title, EvidenceOptions? options = null)
    {
        string source = $$"""{ "xref": "@NewS1@", "ops": [{ "op": "createOrUpdateSource", "xref": "@NewS1@", "title": "{{title}}", "url": "https://example.org/1", "accessed": "1 JAN 2026" }] }""";
        string vital = Vital("DEAT", "\"date\": \"1890\"", """{ "source": "@NewS1@", "page": "memorial 1", "dataText": "John Smith, died 1890", "quay": 2, "findings": ["F-1"] }""");
        return Check(Document(records: Held), Changeset(vital, newSources: source), [Finding("F-1", "John Smith, died 1890")], options);
    }

    [Fact]
    public void ATitleThatDiffersOnlyInCaseAndPunctuation_IsTheHeldSource() =>
        Assert.Contains("@S2@", Single(NewSource("FIND A GRAVE."), "GEN581").Message);

    [Fact]
    public void ATitleThatContainsAHeldTitle_IsANearDuplicate() => Single(NewSource("Find a Grave Index"), "GEN582");

    [Fact]
    public void AnUnrelatedTitle_IsNotWarned()
    {
        var diagnostics = NewSource("Fictional County Deaths");

        None(diagnostics, "GEN581");
        None(diagnostics, "GEN582");
    }

    [Fact]
    public void ARecordSpecificTitle_IsWarnedOnlyForACollectionScope()
    {
        const string title = "Death certificate, John Smith, 1890";

        None(NewSource(title), "GEN583");
        Single(NewSource(title, new EvidenceOptions { CollectionSourceTitles = true }), "GEN583");
    }

    [Theory]
    [InlineData("United States Census and Records", "The U.S. Census & Records")]
    [InlineData("United States Census", "US Census")]
    public void AbbreviationsAndALeadingThe_ReadAsTheSameTitle(string heldTitle, string newTitle)
    {
        string source = $$"""{ "xref": "@NewS1@", "ops": [{ "op": "createOrUpdateSource", "xref": "@NewS1@", "title": "{{newTitle}}" }] }""";
        string vital = Vital("DEAT", "\"date\": \"1890\"", """{ "source": "@NewS1@", "page": "p. 1", "quay": 2 }""");

        var diagnostics = Check(Document(records: $"0 @S2@ SOUR\n1 TITL {heldTitle}"), Changeset(vital, newSources: source));

        Assert.Contains("@S2@", Single(diagnostics, "GEN581").Message);
    }
}
