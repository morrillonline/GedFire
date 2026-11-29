using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads a fact record into a <see cref="GedEvent"/>, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class EventParserTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    [Fact]
    public void AnEventsY_IsNoValue_AndAnAttributesPayload_IsItsValue()
    {
        var person = Build("""
            0 @I1@ INDI
            1 DEAT Y
            1 OCCU Miller
            """).Individuals["@I1@"];

        Assert.Equal("", person.Death!.Value);
        Assert.Equal("Miller", Assert.Single(person.Attributes).Value);
    }

    [Fact]
    public void AFamilyEvent_KeepsItsShownDetailsAndPartnersAges_ButNotASharedNotePointerOrBookkeeping()
    {
        var marriage = Build("""
            0 @F1@ FAM
            1 MARR
            2 TYPE Civil
            2 HUSB
            3 AGE 25y
            2 WIFE
            3 AGE 22y
            2 NOTE @N1@
            2 NOTE By licence.
            2 UID 1234
            0 @N1@ SNOTE Shared.
            """).Families["@F1@"].Marriage!;

        Assert.Equal(["TYPE Civil", "HUSB 25y", "WIFE 22y", "NOTE By licence."],
            marriage.Details.Select(d => $"{d.Tag} {d.Value}"));
    }

    [Fact]
    public void ADateAndPlace_AreRead_AndCitationsUnderThemJoinTheEventsOwn()
    {
        var birth = Build("""
            0 @S1@ SOUR
            1 TITL Parish register
            0 @S2@ SOUR
            1 TITL Town map
            0 @S3@ SOUR
            1 TITL Family bible
            0 @I1@ INDI
            1 BIRT
            2 DATE 4 MAR 1801
            3 SOUR @S1@
            2 PLAC Salem, Essex, Massachusetts
            3 SOUR @S2@
            2 SOUR @S3@
            """).Individuals["@I1@"].Birth!;

        Assert.Equal(("4 MAR 1801", "Salem, Essex, Massachusetts"), (birth.Date, birth.Place));
        Assert.Equal(["Parish register", "Town map", "Family bible"], birth.Sources.Select(s => s.Title));
    }

    [Fact]
    public void AnIndividualEvent_ShowsItsDetails_ButNotAnEmptyOneOrBookkeeping()
    {
        var death = Build("""
            0 @I1@ INDI
            1 DEAT
            2 AGE 70y
            2 CAUS Fever
            2 AGNC County clerk
            2 RELI Quaker
            2 ADDR 12 Mill Lane
            2 TYPE
            2 SDATE 1870
            """).Individuals["@I1@"].Death!;

        Assert.Equal(["AGE 70y", "CAUS Fever", "AGNC County clerk", "RELI Quaker", "ADDR 12 Mill Lane"],
            death.Details.Select(d => $"{d.Tag} {d.Value}"));
        Assert.Equal("Fever", death.DetailOf("CAUS"));
    }

    [Fact]
    public void APartnersAge_WithNoValue_IsNotShown()
    {
        var marriage = Build("""
            0 @F1@ FAM
            1 MARR
            2 HUSB
            2 WIFE
            3 AGE 22y
            """).Families["@F1@"].Marriage!;

        Assert.Equal(new GedEventDetail("WIFE", "22y"), Assert.Single(marriage.Details));
    }
}
