using GedCore.Packages;

namespace GedCore.Tests;

public class PackageChecksTests
{
    sealed class FakeSources(Dictionary<string, SourceDescription>? held = null) : ISourceRecords
    {
        public SourceDescription? Source(string xref) => held?.GetValueOrDefault(xref);
    }

    static IReadOnlyList<string> Check(string[] changesets, ISourceRecords? sources = null, params SameNamePair[] sameNamePeople) =>
        PackageChecks.Check(
            [.. changesets.Select((json, i) => new PackageChangeset(i + 1, json))],
            sources ?? new FakeSources(),
            new PackageOptions(sameNamePeople));

    static string Changeset(string ops, string people = "[]", string newSources = "[]", int item = 1) => $$"""
        { "newSources": {{newSources}},
          "items": [ { "item": {{item}}, "people": {{people}}, "ops": [ {{ops}} ] } ] }
        """;

    static string NewSource(string xref, string title, string? url = null) =>
        $$"""[ { "xref": "{{xref}}", "ops": [ { "op": "createOrUpdateSource", "xref": "{{xref}}", "title": "{{title}}"{{(url is null ? "" : $", \"url\": \"{url}\"")}} } ] } ]""";

    static string Birth(string record, string source, string page, int quay, string extract = "born 1 Jan 1850") =>
        $$"""{ "op": "createOrUpdateVital", "record": "{{record}}", "fact": "BIRT", "date": "1 JAN 1850", "citations": [ { "source": "{{source}}", "page": "{{page}}", "dataText": "{{extract}}", "quay": {{quay}} } ] }""";

    static string People(string xref, string name) => $$"""[ { "xref": "{{xref}}", "name": "{{name}}" } ]""";

    // ---- one value per fact (GEN543, a warning) ----

    static IReadOnlyList<string> Warnings(params string[] changesets) =>
        PackageChecks.Warnings([.. changesets.Select((json, i) => new PackageChangeset(i + 1, json))], new FakeSources());

    static string Born(string record, string date) =>
        $$"""{ "op": "createOrUpdateVital", "record": "{{record}}", "fact": "BIRT", "date": "{{date}}" }""";

    [Fact]
    public void TwoItemsWritingContradictingBirthDates_AreWarnedNamingBoth()
    {
        string warning = Assert.Single(Warnings(Changeset(Born("@I1@", "12 JUL 1880")), Changeset(Born("@I1@", "24 JUL 1880"))));

        Assert.StartsWith("GEN543: changeset 1 item 1 and changeset 2 item 1 write BIRT 12 JUL 1880 and BIRT 24 JUL 1880 on @I1@", warning);
        Assert.Empty(Check([Changeset(Born("@I1@", "12 JUL 1880")), Changeset(Born("@I1@", "24 JUL 1880"))]));
    }

    [Fact]
    public void TwoItemsWritingConsistentBirthDates_AreNotWarned() =>
        Assert.Empty(Warnings(Changeset(Born("@I1@", "1880")), Changeset(Born("@I1@", "12 JUL 1880"))));

    [Fact]
    public void OnePlaceholderInTwoChangesets_IsTwoRecords() =>
        Assert.Empty(Warnings(Changeset(Born("@NewI1@", "12 JUL 1880")), Changeset(Born("@NewI1@", "24 JUL 1880"))));

    // ---- one grade per extract ----

    [Fact]
    public void OneExtractGradedDifferentlyInTwoItems_IsRefusedNamingBoth()
    {
        string error = Assert.Single(Check([Changeset(Birth("@I1@", "@S1@", "p. 4", 1)), Changeset(Birth("@I2@", "@S1@", "p. 4", 2))]));

        Assert.StartsWith("changeset 1 item 1 and changeset 2 item 1 cite @S1@, page \"p. 4\", with the same extract at QUAY 1 and QUAY 2", error);
    }

    [Fact]
    public void OneExtractGradedAlikeInTwoItems_Passes() =>
        Assert.Empty(Check([Changeset(Birth("@I1@", "@S1@", "p. 4", 2)), Changeset(Birth("@I2@", "@S1@", "p. 4", 2))]));

    // A drafted changeset: one fact citing a finding of the table, which holds the finding's extract and, when given, its grades.
    static string Drafted(string record, string fact, int quay, string extract, string grades = "") => $$"""
        { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateVital", "record": "{{record}}", "fact": "{{fact}}", "date": "1850",
            "citations": [ { "source": "@S1@", "page": "p. 4", "quay": {{quay}}, "findings": ["F-1"] } ] } ] } ],
          "findings": [ { "id": "F-1", "extract": "{{extract}}"{{(grades == "" ? "" : $", \"grades\": [ {grades} ]")}} } ] }
        """;

    [Fact]
    public void AFactGradedFromItsOwnExcerpt_PassesBesideTheRestOfTheExtractAtAnotherGrade()
    {
        const string grades = """{ "quay": 1, "excerpt": "died 1850" }, { "quay": 2 }""";

        Assert.Empty(Check([
            Drafted("@I1@", "DEAT", 1, "born and died 1850", grades),
            Drafted("@I2@", "BIRT", 2, "born and died 1850", grades)]));
    }

    [Fact]
    public void OneDraftedExtractGradedDifferently_IsRefused_AlsoWhenTheTableStatesNoGrades()
    {
        Assert.Single(Check([Drafted("@I1@", "DEAT", 1, "died 1850", """{ "quay": 1 }"""), Drafted("@I2@", "BIRT", 2, "died 1850", """{ "quay": 2 }""")]));
        Assert.Single(Check([Drafted("@I1@", "DEAT", 1, "died 1850"), Drafted("@I2@", "BIRT", 2, "died 1850")]));
    }

    [Fact]
    public void TwoDraftedExtractsOfOnePage_AreGradedApart() =>
        Assert.Empty(Check([Drafted("@I1@", "DEAT", 1, "died 1850"), Drafted("@I2@", "BIRT", 2, "born 1850")]));

    [Fact]
    public void TwoPlaceholdersWithOneUrl_AreOneSource()
    {
        string first = Changeset(Birth("@I1@", "@NewSource1@", "p. 4", 1),
            newSources: NewSource("@NewSource1@", "Parish Register", "https://records.example.org/register/?page=1"));
        string second = Changeset(Birth("@I2@", "@NewSource1@", "p. 4", 2),
            newSources: NewSource("@NewSource1@", "Register of the Parish", "https://records.example.org/register"));

        Assert.Contains("cite Parish Register, page \"p. 4\"", Assert.Single(Check([first, second])));
    }

    [Fact]
    public void TwoPlaceholdersWithDifferentUrls_AreTwoSources()
    {
        string first = Changeset(Birth("@I1@", "@NewSource1@", "p. 4", 1),
            newSources: NewSource("@NewSource1@", "Parish Register", "https://records.example.org/a"));
        string second = Changeset(Birth("@I2@", "@NewSource1@", "p. 4", 2),
            newSources: NewSource("@NewSource1@", "Parish Register", "https://records.example.org/b"));

        Assert.Empty(Check([first, second]));
    }

    [Fact]
    public void APlaceholderAndAnExistingSourceWithOneTitle_AreOneSource()
    {
        var sources = new FakeSources(new() { ["@S7@"] = new SourceDescription("Parish Register", null) });
        string first = Changeset(Birth("@I1@", "@NewSource1@", "p. 4", 1), newSources: NewSource("@NewSource1@", "parish register."));

        Assert.Single(Check([first, Changeset(Birth("@I2@", "@S7@", "p. 4", 2))], sources));
    }

    // ---- one name per new person ----

    static string NewChild(string xref, string name) =>
        Changeset($$"""{ "op": "createOrUpdateChild", "family": "@F1@", "child": "{{xref}}" }""", People(xref, name));

    [Fact]
    public void TwoNewPeopleWithOneFirstGivenNameAndSurname_AreRefusedNamingBoth()
    {
        string error = Assert.Single(Check([NewChild("@NewI_a@", "Mason /Vale/"), NewChild("@NewI_b@", "Mason Sherlock /Vale/")]));

        Assert.StartsWith("changeset 1 item 1 creates @NewI_a@ \"Mason Vale\" and changeset 2 item 1 creates @NewI_b@ \"Mason Sherlock Vale\"", error);
        Assert.Contains("sameNamePeople: [[\"@NewI_a@\", \"@NewI_b@\"]]", error);
    }

    [Fact]
    public void ADeclaredSameNamePair_Passes() =>
        Assert.Empty(Check([NewChild("@NewI_a@", "Mason /Vale/"), NewChild("@NewI_b@", "Mason Sherlock /Vale/")],
            null, new SameNamePair("@NewI_b@", "@NewI_a@")));

    [Fact]
    public void TwoNewPeopleWithDifferentFirstNames_Pass() =>
        Assert.Empty(Check([NewChild("@NewI_a@", "Mason /Vale/"), NewChild("@NewI_b@", "John /Vale/")]));

    [Fact]
    public void ADeclaredPairNoChangesetCreates_IsRefused() =>
        Assert.Contains("sameNamePeople names @NewI_z@, which no changeset in the package creates",
            Assert.Single(Check([NewChild("@NewI_a@", "Mason /Vale/")], null, new SameNamePair("@NewI_a@", "@NewI_z@"))));
}
