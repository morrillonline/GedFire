using GedCore.Apply;
using GedCore.Drafting;
using GedFire.Gen;
using GedFire.Mcp;

namespace GedCore.Tests;

public class ModelDraftLookupTests
{
    static ModelDraftLookup Lookup()
    {
        var model = new GedModel();
        model.Sources["@S1@"] = new GedSourceRecord { Xref = "@S1@", Title = "Find a Grave", Author = "" };
        model.Sources["@S2@"] = new GedSourceRecord { Xref = "@S2@", Title = "County Register", Author = "Clerk" };
        model.Individuals["@I1@"] = new GedIndividual { Xref = "@I1@", Fullname = "Gladys Giedd" };
        model.Individuals["@I2@"] = new GedIndividual { Xref = "@I2@", Fullname = "" };
        var death = new GedEvent { Tag = "DEAT" };
        death.Sources.Add(new GedSourceRef { GlobalSource = model.Sources["@S1@"], Page = "Memorial #0", DataText = "", Quay = 2 });
        model.Individuals["@I1@"].Death = death;
        model.Individuals["@I1@"].NarrativeNotes.Add(new GedNarrativeNote { Text = "A note." });
        return new ModelDraftLookup(model);
    }

    [Fact]
    public void FindSource_MatchesTitleExactlyIgnoringCase() =>
        Assert.Equal("@S1@", Lookup().FindSource("find a grave ", null));

    [Fact]
    public void FindSource_IgnoresPunctuationNoise() =>
        Assert.Equal("@S1@", Lookup().FindSource("Find a Grave.", null));

    [Fact]
    public void FindSource_DistinguishesYearRanges()
    {
        var model = new GedModel();
        model.Sources["@S1@"] = new GedSourceRecord { Xref = "@S1@", Title = "U.S., Social Security Death Index, 1935-2014", Author = "" };

        Assert.Equal("@S1@", new ModelDraftLookup(model).FindSource("U.S., Social Security Death Index, 1935-2014", null));
        Assert.Null(new ModelDraftLookup(model).FindSource("U.S., Social Security Death Index, 1935-2013", null));
    }

    [Fact]
    public void FindSource_IsNotASubstringSearch() =>
        Assert.Null(Lookup().FindSource("Find a", null));

    [Fact]
    public void SourceRecord_GivesTitleAndAuthorOfASource_AndNullForAnyOtherXref()
    {
        Assert.Equal(new ExistingSource("County Register", "Clerk"), Lookup().SourceRecord("@S2@"));
        Assert.Equal(new ExistingSource("Find a Grave", null), Lookup().SourceRecord("@S1@"));
        Assert.Null(Lookup().SourceRecord("@I1@"));
    }

    [Fact]
    public void FindSource_RequiresTheAuthorWhenGiven()
    {
        Assert.Equal("@S2@", Lookup().FindSource("County Register", "clerk"));
        Assert.Null(Lookup().FindSource("County Register", "Someone Else"));
    }

    [Fact]
    public void PersonName_ReturnsTheRecordedNameOrNull()
    {
        Assert.Equal("Gladys Giedd", Lookup().PersonName("@I1@"));
        Assert.Null(Lookup().PersonName("@I2@"));
        Assert.Null(Lookup().PersonName("@I9@"));
    }

    [Fact]
    public void HasPerson_DistinguishesAnUnnamedPersonFromAMissingRecord()
    {
        Assert.True(Lookup().HasPerson("@I2@"));
        Assert.False(Lookup().HasPerson("@I9@"));
        Assert.Null(Lookup().PersonSurname("@I2@"));
    }

    [Fact]
    public void PersonSurname_ReturnsTheRawSurnameForNameGuards()
    {
        var model = new GedModel();
        model.Individuals["@I1@"] = new GedIndividual { Xref = "@I1@", Fullname = "Ann Test", LastNameRaw = "Test" };
        Assert.Equal("Test", new ModelDraftLookup(model).PersonSurname("@I1@"));
    }

    [Fact]
    public void FactsOn_ReturnsEachInstanceWithItsDatePlaceAndCitations()
    {
        var lookup = Lookup();

        var death = Assert.Single(lookup.FactsOn("@I1@", "DEAT"));
        Assert.Null(death.Date);
        var citation = Assert.Single(death.Citations);
        Assert.Equal(new GedCore.Drafting.ExistingCitation("@S1@", "Memorial #0", null, 2, "Find a Grave"), citation);
        Assert.Empty(lookup.FactsOn("@I1@", "BIRT"));
        Assert.Empty(lookup.FactsOn("@I9@", "DEAT"));
    }

    [Fact]
    public void FactsOn_LeavesOutCommentaryThatCitesNoSource()
    {
        var model = ModelBuilder.Build(GedCore.Ged70.Ged70Parser.Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 29 NOV 1760
            2 SOUR @VOID@
            3 NOTE The day is a family tradition.
            0 TRLR
            """));

        var birth = Assert.Single(new ModelDraftLookup(model).FactsOn("@I1@", "BIRT"));

        Assert.Empty(birth.Citations);
    }

    [Fact]
    public void FactsOn_ListsEveryInstanceOfARepeatableTag()
    {
        var model = new GedModel();
        model.Individuals["@I1@"] = new GedIndividual { Xref = "@I1@" };
        model.Individuals["@I1@"].Census.Add(new GedEvent { Tag = "CENS", Date = "1900", Place = "Salem" });
        model.Individuals["@I1@"].Census.Add(new GedEvent { Tag = "CENS", Date = "1910", Place = "" });

        var facts = new ModelDraftLookup(model).FactsOn("@I1@", "CENS");

        Assert.Equal([("1900", "Salem"), ("1910", null)], facts.Select(f => (f.Date, f.Place)));
    }

    [Fact]
    public void FactsOn_ReadsAttributesAndResidences_AndKeepsACensusApartFromAResidence()
    {
        var person = new GedIndividual { Xref = "@I1@" };
        person.Census.Add(new GedEvent { Tag = "CENS", Date = "1900" });
        person.Census.Add(new GedEvent { Tag = "RESI", Date = "1905" });
        person.Attributes.Add(new GedEvent { Tag = "OCCU", Value = "Miller", Date = "1910" });
        var model = new GedModel();
        model.Individuals["@I1@"] = person;
        var lookup = new ModelDraftLookup(model);

        Assert.Equal(["1900"], lookup.FactsOn("@I1@", "CENS").Select(f => f.Date));
        Assert.Equal(["1905"], lookup.FactsOn("@I1@", "RESI").Select(f => f.Date));
        Assert.Equal(["1910"], lookup.FactsOn("@I1@", "OCCU").Select(f => f.Date));
    }

    [Fact]
    public void FactsOn_AFamily_ListsEveryInstanceOfTheTag_IncludingALaterMarriage()
    {
        var family = new GedFamily { Xref = "@F1@", Marriage = new GedEvent { Tag = "MARR", Date = "1828" } };
        family.OtherEvents.Add(new GedEvent { Tag = "MARR", Date = "1830" });
        family.OtherEvents.Add(new GedEvent { Tag = "ENGA", Date = "1827" });
        var model = new GedModel();
        model.Families["@F1@"] = family;
        var lookup = new ModelDraftLookup(model);

        Assert.Equal(["1828", "1830"], lookup.FactsOn("@F1@", "MARR").Select(f => f.Date));
        Assert.Equal(["1827"], lookup.FactsOn("@F1@", "ENGA").Select(f => f.Date));
    }

    [Fact]
    public void NotesOn_ReturnsAPersonsNoteTexts()
    {
        Assert.Equal(["A note."], Lookup().NotesOn("@I1@"));
        Assert.Empty(Lookup().NotesOn("@I2@"));
    }

    [Fact]
    public void NotesOn_ReturnsAFamilysNoteTexts()
    {
        var model = new GedModel();
        var family = new GedFamily { Xref = "@F1@" };
        family.NarrativeNotes.Add(new GedNarrativeNote { Text = "A family note." });
        model.Families["@F1@"] = family;

        Assert.Equal(["A family note."], new ModelDraftLookup(model).NotesOn("@F1@"));
    }

    [Fact]
    public void NameTextsOn_ListsEveryParagraphTheNamePrints_WithItsHeldTextAndWhereItIsHeld()
    {
        var model = ModelBuilder.Build(GedCore.Ged70.Ged70Parser.Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Abel /Thorne/
            2 SOUR @S1@
            3 PAGE p. 4
            3 DATA
            4 TEXT A quoted line.
            2 SOUR @S2@
            3 DATA
            4 TEXT He was unsure.
            2 SOUR @S1@
            3 PAGE p. 9
            3 QUAY 2
            3 DATA
            4 TEXT Inline: TRUE|He died at sea.
            2 NOTE He was a Friend.
            3 SOUR @S1@
            4 PAGE p. 2
            2 NOTE He was called Abe.
            0 @S1@ SOUR
            1 TITL Town Book
            0 @S2@ SOUR
            1 TITL Personal note
            1 NOTE Personal note
            2 CONT NoCitation: TRUE|
            0 TRLR
            """));

        Assert.Equal(
            [new PrintedNameText(PrintedNameTextKind.PersonalNoteCitation, "He was unsure.", "He was unsure.", "@S2@"),
             new PrintedNameText(PrintedNameTextKind.InlineCitationText, "Inline: TRUE|He died at sea.", "He died at sea.", "@S1@", "p. 9", 2),
             new PrintedNameText(PrintedNameTextKind.NameNote, "He was a Friend.", "He was a Friend."),
             new PrintedNameText(PrintedNameTextKind.NameNote, "He was called Abe.", "He was called Abe.")],
            new ModelDraftLookup(model).NameTextsOn("@I1@"));
    }

    [Fact]
    public void Relatives_AreReadFromTheModelsFamilies()
    {
        var model = new GedModel();
        var father = new GedIndividual { Xref = "@I1@", FirstName = "Nathaniel", LastNameRaw = "Morrill" };
        var mother = new GedIndividual { Xref = "@I2@", FirstName = "Eula", MiddleName = "Marie", LastNameRaw = "Hicks" };
        var child = new GedIndividual { Xref = "@I3@", FirstName = "Abel", LastNameRaw = "Morrill" };
        var family = new GedFamily { Xref = "@F1@", Husband = father, Wife = mother };
        family.Children.Add(child);
        father.FamSpouse.Add(family);
        mother.FamSpouse.Add(family);
        child.FamChild = family;
        foreach (var person in new[] { father, mother, child }) model.Individuals[person.Xref] = person;
        model.Families["@F1@"] = family;
        var lookup = new ModelDraftLookup(model);

        Assert.Equal(new Relative("@I2@", "Eula Marie /Hicks/"), lookup.Partner("@F1@", "WIFE"));
        Assert.Equal(["@F1@"], lookup.FamiliesAsChild("@I3@"));
        Assert.Equal(["@F1@"], lookup.FamiliesAsPartner("@I1@"));
        Assert.Equal([new Relative("@I3@", "Abel /Morrill/")], lookup.Children("@F1@"));
        Assert.Null(lookup.Person("@I9@"));
    }
}
