using System.Text.Json.Nodes;
using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>The identity-argument rules that need the draft or the document, through the drafter that applies them.</summary>
public class ArgumentRulesTests
{
    sealed class IdentityLookup(Dictionary<string, string?> held, params string[] families) : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => xref is "@I1@" || held.ContainsKey(xref) ? "Amos /Ashworth/" : null;
        public bool? HasRecord(string xref) => PersonName(xref) is not null || families.Contains(xref);
        public bool? IsFamily(string xref) => families.Contains(xref);
        public HeldValue? ContradictionValue(string person, string field) =>
            held.TryGetValue(person, out string? value) ? new HeldValue(value) : null;
    }

    static JsonObject Argument(string anchors, string exclusions = "[]") =>
        JsonNode.Parse($$"""{ "anchors": {{anchors}}, "identity": "One match.", "exclusions": {{exclusions}} }""")!.AsObject();

    const string OnlyA4 = """[{ "class": "A4", "text": "Same name, town and age." }]""";

    static DraftFinding Spouse(JsonObject argument) =>
        Finding("F-1", Memorial(), "Amos married Ruth.", [], card: "new-spouse") with
        {
            Argument = argument,
            People = [new DraftPerson("@NewI1@", "Ruth /Holt/", "F")],
            Relations = [new DraftRelation(DraftRelation.Spouse, "@I1@", "@NewI1@", "@NewF1@", null, null, null, 2)],
        };

    [Fact]
    public void OnlyNameAnchors_CannotCarryARelationship() =>
        Assert.Contains(ChangesetDrafter.CheckWithoutDocument([Spouse(Argument(OnlyA4))]),
            e => e == "findings[0].argument: every anchor is A4 (name, place and date alone), which cannot carry a relationship; " +
                      "give an A1, A2 or A3 anchor, or draft only facts on the person.");

    [Theory]
    [InlineData("""["A4 Same name, town and age."]""")]
    [InlineData("""[{ "class": "A4", "text": "Same name." }, { "class": "A2", "text": "The household maps." }]""")]
    public void AStringAnchorOrAnotherClass_LiftsTheRule(string anchors) =>
        Assert.DoesNotContain(ChangesetDrafter.CheckWithoutDocument([Spouse(Argument(anchors))]), e => e.Contains("every anchor is A4"));

    [Fact]
    public void OnlyNameAnchors_MayCarryAFactOnThePerson_ButNotOnAHeldFamily()
    {
        var onPerson = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null)]) with { Argument = Argument(OnlyA4) };
        var onFamily = Finding("F-1", Memorial(), "x", [Fact("MARR", "1875", null, record: "@F1@")]) with { Argument = Argument(OnlyA4) };
        var lookup = new IdentityLookup([], "@F1@");

        Assert.DoesNotContain(new ChangesetDrafter(lookup).Check([onPerson]), e => e.Contains("every anchor is A4"));
        Assert.Contains(new ChangesetDrafter(lookup).Check([onFamily]), e => e.Contains("which cannot carry a fact on a family"));
    }

    [Fact]
    public void AContradictionTheTreeNoLongerHolds_IsRefused()
    {
        var finding = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null)]) with
        {
            Argument = Argument("""["x"]""", """[{ "xref": "@I9@", "contradiction": { "field": "birthYear", "record": "1851", "tree": "1867" } }]"""),
        };

        Assert.Contains(new ChangesetDrafter(new IdentityLookup(new() { ["@I9@"] = "1866" })).Check([finding]),
            e => e == "findings[0].argument.exclusions[0].contradiction.tree \"1867\" does not match the tree, which holds \"1866\" for @I9@ birthYear; copy the contradiction from match_record again.");
        Assert.DoesNotContain(new ChangesetDrafter(new IdentityLookup(new() { ["@I9@"] = "1867" })).Check([finding]), e => e.Contains("exclusions"));
    }

    [Fact]
    public void AnExcludedRivalWhoIsNotAPerson_IsRefused()
    {
        var finding = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null)]) with
        {
            Argument = Argument("""["x"]""", """[{ "xref": "@I9@", "fact": "died in 1801" }, { "xref": "@F1@", "fact": "a family" }]"""),
        };

        var errors = new ChangesetDrafter(new IdentityLookup([], "@F1@")).Check([finding]);

        Assert.Contains("findings[0].argument.exclusions[0].xref @I9@ is not a person in the document.", errors);
        Assert.Contains("findings[0].argument.exclusions[1].xref @F1@ is not a person in the document.", errors);
    }

    [Fact]
    public void WithoutADocument_ExclusionsAreNotLookedUp() =>
        Assert.DoesNotContain(ChangesetDrafter.CheckWithoutDocument([Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null)]) with
        {
            Argument = Argument("""["x"]""", """[{ "xref": "@I9@", "contradiction": { "field": "birthYear", "record": "1851", "tree": "1867" } }]"""),
        }]), e => e.Contains("exclusions"));
}
