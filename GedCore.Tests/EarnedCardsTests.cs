using System.Text;
using GedCore.Apply;
using GedCore.Points;
using GedFire.TargetSelection;

namespace GedCore.Tests;

/// <summary>EarnedCards: every card a run earns by what it writes, drawn or not, priced as select_targets prices it.</summary>
public class EarnedCardsTests
{
    // The Ash family: John and Mary with seven children, among them Ruth; Paul, unmarried; Mark and Jane, a young childless
    // couple; and Ezra Pike, outside the Ash study. Every place is in Massachusetts, so no region adds difficulty.
    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME John /Ash/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1850
        2 PLAC Salem, Essex, Massachusetts
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Wood/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Ruth /Ash/
        1 SEX F
        1 BIRT
        2 DATE 5 MAR 1875
        2 PLAC Salem, Essex, Massachusetts
        1 FAMC @F1@
        1 NOTE Ruth kept house for her father.
        2 SOUR @S1@
        3 PAGE p. 1
        0 @I4@ INDI
        1 NAME Abel /Ash/
        1 FAMC @F1@
        0 @I5@ INDI
        1 NAME Cora /Ash/
        1 FAMC @F1@
        0 @I6@ INDI
        1 NAME Dan /Ash/
        1 FAMC @F1@
        0 @I7@ INDI
        1 NAME Edna /Ash/
        1 FAMC @F1@
        0 @I8@ INDI
        1 NAME Fred /Ash/
        1 FAMC @F1@
        0 @I9@ INDI
        1 NAME Gail /Ash/
        1 FAMC @F1@
        0 @I20@ INDI
        1 NAME Paul /Ash/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1880
        2 PLAC Salem, Essex, Massachusetts
        0 @I30@ INDI
        1 NAME Ezra /Pike/
        1 SEX M
        0 @I40@ INDI
        1 NAME Mark /Ash/
        1 SEX M
        1 BIRT
        2 DATE 1988
        1 FAMS @F2@
        0 @I41@ INDI
        1 NAME Jane /Cole/
        1 SEX F
        1 BIRT
        2 DATE 1990
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        1 CHIL @I4@
        1 CHIL @I5@
        1 CHIL @I6@
        1 CHIL @I7@
        1 CHIL @I8@
        1 CHIL @I9@
        1 MARR
        2 DATE 1872
        0 @F2@ FAM
        1 HUSB @I40@
        1 WIFE @I41@
        0 @S1@ SOUR
        1 TITL Town register
        0 TRLR
        """;

    const string Cite = """[{ "source": "@S1@", "page": "p. 3", "quay": 2 }]""";

    static readonly ICardScope Ash = new StudyScope(["Ash"]);

    static ApplyResult Run(string ops, string people = "")
    {
        string json = $$"""{ "items": [ { "item": 1, {{(people.Length > 0 ? $"\"people\": [{people}]," : "")}} "ops": [{{ops}}] } ] }""";
        var run = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document.ReplaceLineEndings("\n")), Changeset.Parse(json), [1], dryRun: true);
        Assert.True(run.Success, string.Join("; ", run.Errors));
        return run;
    }

    static IReadOnlyList<EarnedCard> Earned(ApplyResult run, ICardScope? scope = null, IReadOnlyList<PointsCard>? drawn = null) =>
        EarnedCards.Find(run, scope ?? Ash, drawn, drawn is null ? null : CardScorer.Preview(drawn, run.Changes));

    static string Minted(ApplyResult run, string placeholder) => run.MintedInMemory[placeholder];

    const string Philip = """{ "xref": "@NewI1@", "name": "Philip /Ash/", "sex": "M" }""";

    const string PhilipJoinsTheAshes = """{ "op": "createOrUpdateChild", "family": "@F1@", "child": "@NewI1@", "familyCitations": CITE }""";

    // ---- the acceptance cases ----

    [Fact]
    public void AWomansCitedBiographyNote_EarnsHerBiographyCard_PricedForHerBirthEraAndRegion()
    {
        var run = Run($$"""
            { "op": "createOrUpdateNote", "record": "@I3@", "purpose": "biography",
              "text": "Ruth taught at the district school for twenty years.", "citations": {{Cite}} }
            """);

        var card = Assert.Single(Earned(run));

        // Born 1875 (era 1) in Massachusetts (region 0): Uncommon, so 3 points and a bonus of 5.
        Assert.Equal(("biography", "@I3@", 8, "@I3@|biography"), (card.Class, card.Xref, card.Points, card.CardKey));
        Assert.Equal("cited note on @I3@ with text none of its notes held", card.Wrote);
    }

    [Fact]
    public void AChildAddedToAFamilyOfSeven_EarnsANewChildCard_AndTwoChildrenEarnTwo()
    {
        const string Second = """{ "xref": "@NewI2@", "name": "Hugh /Ash/", "sex": "M" }""";
        var one = Run(PhilipJoinsTheAshes.Replace("CITE", Cite), Philip);
        var two = Run(PhilipJoinsTheAshes.Replace("CITE", Cite) + ", " + PhilipJoinsTheAshes.Replace("@NewI1@", "@NewI2@").Replace("CITE", Cite), $"{Philip}, {Second}");

        var card = Assert.Single(Earned(one), c => c.Class == "new-child");
        Assert.Equal(("@I1@", "@F1@", 10), (card.Xref, card.Family, card.Points));
        Assert.Equal($"CHIL {Minted(one, "@NewI1@")} in @F1@", card.Wrote);
        Assert.Equal(2, Earned(two).Count(c => c.Class == "new-child"));
    }

    [Fact]
    public void ACreatedChildWithACitedBirth_EarnsHisOwnCards_BesideTheNewChildCardOfTheFamily()
    {
        var run = Run(PhilipJoinsTheAshes.Replace("CITE", Cite) + $$"""
            , { "op": "createOrUpdateVital", "record": "@NewI1@", "fact": "BIRT", "date": "2 FEB 1880",
                "place": "Salem, Essex, Massachusetts", "citations": {{Cite}} }
            """, Philip);
        string philip = Minted(run, "@NewI1@");

        var earned = Earned(run);

        Assert.Equal(10, Assert.Single(earned, c => c.Class == "new-child").Points);
        var enrich = Assert.Single(earned, c => c.Class == "enrich-person");
        Assert.Equal((philip, 3 + 5, $"BIRT {philip} (date and place and citation)"), (enrich.Xref, enrich.Points, enrich.Wrote));
        Assert.DoesNotContain(earned, c => c.Class == "new-parent");
    }

    [Fact]
    public void ACreatedWifeAndTwoChildren_EarnHimOneNewSpouseCard_AndTwoNewChildCards()
    {
        var run = Run($$"""
            { "op": "createOrUpdateSpouse", "person": "@I20@", "spouse": "@NewI1@", "family": "@NewF1@", "familyCitations": {{Cite}} },
            { "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI2@", "familyCitations": {{Cite}} },
            { "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI3@", "familyCitations": {{Cite}} }
            """, """
            { "xref": "@NewI1@", "name": "Ann /Lee/", "sex": "F" },
            { "xref": "@NewI2@", "name": "Ida /Ash/", "sex": "F" },
            { "xref": "@NewI3@", "name": "Jay /Ash/", "sex": "M" }
            """);

        var earned = Earned(run);

        var spouse = Assert.Single(earned, c => c.Class == "new-spouse");
        Assert.Equal(("@I20@", 10), (spouse.Xref, spouse.Points));
        Assert.Equal(["@I20@", "@I20@"], earned.Where(c => c.Class == "new-child").Select(c => c.Xref));
        // His wife bears no study surname, so the study deals her only Enrich person, and she wrote nothing it lists.
        Assert.DoesNotContain(earned, c => c.Xref == Minted(run, "@NewI1@"));
    }

    [Fact]
    public void AChildOfAYoungCouple_StillEarnsTheNewChildCard()
    {
        var run = Run("""{ "op": "createOrUpdateChild", "family": "@F2@", "child": "@NewI1@" }""", Philip);

        Assert.Equal("@I40@", Assert.Single(Earned(run), c => c.Class == "new-child").Xref);
    }

    static IEnumerable<string> RelativeCards(ApplyResult run) =>
        Earned(run).Where(c => c.Class is "new-child" or "new-parent").Select(c => c.Class);

    [Fact]
    public void ANewChildAndThatChildsTwoChildren_EarnThreeNewChildCards_AndNoNewParentCard()
    {
        var run = Run($$"""
            { "op": "createOrUpdateChild", "family": "@F1@", "child": "@NewI1@" },
            { "op": "createOrUpdateSpouse", "person": "@NewI1@", "spouse": "@NewI4@", "family": "@NewF1@", "familyCitations": {{Cite}} },
            { "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI2@" },
            { "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI3@" }
            """, $$"""
            {{Philip}},
            { "xref": "@NewI2@", "name": "Ida /Ash/", "sex": "F" },
            { "xref": "@NewI3@", "name": "Jay /Ash/", "sex": "M" },
            { "xref": "@NewI4@", "name": "Ann /Ash/", "sex": "F" }
            """);

        // The children's mother is new too, and no one's child, so hers is the one New parent card.
        Assert.Equal(["new-child", "new-child", "new-child", "new-parent"], RelativeCards(run).Order());
    }

    [Fact]
    public void AParentNewToTheTree_EarnsOneNewParentCard_HeldByTheChild()
    {
        var run = Run($$"""{ "op": "createOrUpdateParent", "person": "@I20@", "role": "father", "parent": "@NewI1@", "family": "@NewF1@", "familyCitations": {{Cite}} }""", Philip);

        var card = Assert.Single(Earned(run), c => c.Class is "new-child" or "new-parent");

        Assert.Equal(("new-parent", "@I20@", $"father {Minted(run, "@NewI1@")} of @I20@ in {Minted(run, "@NewF1@")}"), (card.Class, card.Xref, card.Wrote));
    }

    [Fact]
    public void LinkingAHeldChildToAHeldParent_EarnsNeitherCard()
    {
        var run = Run($$"""{ "op": "createOrUpdateChild", "family": "@F1@", "child": "@I20@", "familyCitations": {{Cite}} }""");

        Assert.Empty(RelativeCards(run));
    }

    [Fact]
    public void AChangesetThatWritesNothingNew_EarnsNothing()
    {
        var run = Run("""{ "op": "createOrUpdateVital", "record": "@I1@", "fact": "BIRT", "date": "1 JAN 1850" }""");

        Assert.Empty(Earned(run));
    }

    [Fact]
    public void AFactWrittenForSomeoneOutOfScope_EarnsNothingForThem()
    {
        var run = Run($$"""{ "op": "createOrUpdateVital", "record": "@I30@", "fact": "OCCU", "value": "Cooper", "citations": {{Cite}} }""");

        Assert.Empty(Earned(run));
        Assert.Equal("@I30@", Assert.Single(Earned(run, new StudyScope(["Pike"]))).Xref);
    }

    [Fact]
    public void ADrawnCardTheChangesetCloses_LendsTheEarnedCardItsPriceAndKey()
    {
        var run = Run(PhilipJoinsTheAshes.Replace("CITE", Cite), Philip);
        var drawn = new PointsCard("@I1@", "new-child", "children", null, 12) { Family = "@F1@" };

        var card = Assert.Single(Earned(run, drawn: [drawn]), c => c.Class == "new-child");

        Assert.Equal((12, "@I1@|new-child|children", "children"), (card.Points, card.CardKey, card.Gap));
    }

    [Fact]
    public void ADrawnCardAnEarnedCardAlreadyPaysFor_IsNotListedTwice()
    {
        var run = Run($$"""{ "op": "createOrUpdateVital", "record": "@I3@", "fact": "DEAT", "date": "9 SEP 1940", "place": "Salem, Essex, Massachusetts", "citations": {{Cite}} }""");
        var drawn = new PointsCard("@I3@", "enrich-person", "enrich-death", null, 7);

        var card = Assert.Single(Earned(run, drawn: [drawn]));

        Assert.Equal(("@I3@|enrich-person", null), (card.CardKey, card.Gap));
    }

    [Fact]
    public void ADrawnCardThePreviewClosesThatNoEarnedCardCovers_IsListedAsThePreviewPaidIt()
    {
        var run = Run("""
            { "op": "createOrUpdateNote", "record": "@I3@", "purpose": "biography", "text": "Ruth kept house for her father.",
              "citations": [{ "source": "@S1@", "page": "p. 9", "quay": 2 }] }
            """);
        var drawn = new PointsCard("@I3@", "biography", null, null, 8);

        var card = Assert.Single(Earned(run, drawn: [drawn]));

        Assert.Equal(("@I3@|biography", 8, "biography note on @I3@ citing @S1@ \"p. 9\""), (card.CardKey, card.Points, card.Wrote));
        Assert.Empty(Earned(run));
    }

    // ---- scope ----

    [Fact]
    public void WithScopeXrefs_APersonTheChangesetLinksToAListedPerson_IsInScope()
    {
        var run = Run(PhilipJoinsTheAshes.Replace("CITE", Cite), Philip);

        var listed = Earned(run, new PeopleScope(["@I1@"]));
        var unlisted = Earned(run, new PeopleScope(["@I20@"]));

        Assert.Contains(listed, c => c.Class == "new-child" && c.Xref == "@I1@");
        Assert.Empty(unlisted);
    }

    [Fact]
    public void AFamilysMarriageGap_IsEarnedByTheHusbandAlone()
    {
        var run = Run($$"""{ "op": "createOrUpdateVital", "record": "@F1@", "fact": "MARR", "date": "4 MAY 1872", "place": "Salem, Essex, Massachusetts", "citations": {{Cite}} }""");

        var card = Assert.Single(Earned(run));

        Assert.Equal(("enrich-person", "@I1@", "MARR @F1@ (date and place and citation)"), (card.Class, card.Xref, card.Wrote));
    }

    [Fact]
    public void ADrawnNewParentCardForOneSibling_IsPaidOnce_AsThatSiblings()
    {
        var run = Run($$"""
            { "op": "createOrUpdateParent", "person": "@I20@", "role": "father", "parent": "@NewI1@", "family": "@NewF1@", "familyCitations": {{Cite}} },
            { "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@I30@", "familyCitations": {{Cite}} }
            """, Philip);
        var drawn = new[] { new PointsCard("@I30@", "new-parent", null, null, 10) };

        var card = Assert.Single(Earned(run, new StudyScope(["Ash", "Pike"]), drawn), c => c.Class == "new-parent");

        Assert.Equal("@I30@", card.Xref);
    }
}
