using GedFire.Mcp;

namespace GedCore.Tests;

/// <summary>get_record shows every fact, name and citation the file holds, and a source names all that cite it.</summary>
public class RecordViewCompletenessTests
{
    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @S1@ SOUR
        1 TITL Town Records
        0 @I1@ INDI
        1 NAME Asa /Thorne/
        1 NAME Asa /Thorn/
        2 TYPE AKA
        2 SOUR @S1@
        3 PAGE alias
        1 BIRT
        2 DATE 1800
        1 BIRT
        2 DATE 1801
        2 SOUR @S1@
        1 OCCU cooper
        2 DATE 1830
        2 SOUR @S1@
        1 NMR 0
        1 _MILT private
        2 DATE 1814
        1 _UID 123
        1 SOUR @S1@
        2 PAGE record
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 MARR Y
        1 DIV
        2 DATE 1840
        1 NCHI 7
        2 SOUR @S1@
        1 NOTE Moved west.
        2 SOUR @S1@
        0 @M1@ OBJE
        1 FILE scan.jpg
        2 FORM image/jpeg
        1 SOUR @S1@
        0 TRLR
        """;

    static readonly GedFire.Gen.GedModel Model = MatchTestModels.Build(Ged);
    static readonly RecordMapper Mapper = new("media");

    static PersonRecord Person => (PersonRecord)Mapper.Map(Model, "@I1@");
    static FamilyRecord Family => (FamilyRecord)Mapper.Map(Model, "@F1@");

    [Fact]
    public void APerson_ShowsItsAttributes_LaterFacts_AndExtensionFacts()
    {
        Assert.Equal(["BIRT", "OCCU", "NMR", "_MILT"], Person.OtherEvents.Select(e => e.Tag));
        var occupation = Person.OtherEvents.Single(e => e.Tag == "OCCU");
        Assert.Equal(("cooper", "1830", "@S1@"), (occupation.Value, occupation.Date, occupation.Citations.Single().Source));
    }

    [Fact]
    public void APerson_ShowsItsOtherNames_AndRecordCitations()
    {
        var name = Assert.Single(Person.OtherNames!);
        Assert.Equal(("Asa Thorn", "AKA", "alias"), (name.Name, name.Type, name.Citations.Single().Page));
        Assert.Equal("record", Assert.Single(Person.Citations!).Page);
    }

    [Fact]
    public void AFamily_ShowsItsOtherFactsAndNotes()
    {
        Assert.Equal(["DIV", "NCHI"], Family.OtherEvents.Select(e => e.Tag));
        Assert.Equal("7", Family.OtherEvents[1].Value);
        Assert.Equal("@S1@", Family.OtherEvents[1].Citations.Single().Source);
        Assert.Equal("Moved west.", Assert.Single(Family.Notes).Text);
    }

    [Fact]
    public void ASource_NamesEveryStructureThatCitesIt()
    {
        var source = (SourceRecord)Mapper.Map(Model, "@S1@");

        Assert.Equal(
            [
                new("@I1@", "person", "name", "NAME"), new("@I1@", "person", "birth", "BIRT"),
                new("@I1@", "person", "attribute", "OCCU"), new("@I1@", "person", "personCitation", "SOUR"),
                new("@F1@", "family", "familyEvent", "NCHI"), new("@F1@", "family", "note", "NOTE"),
                new CitedByEntry("@M1@", "media", "other", "SOUR"),
            ],
            source.CitedBy);
    }

    [Fact]
    public void ThePrivacyFilter_ClearsWhatOnlyTheRecordViewShows()
    {
        var model = MatchTestModels.Build(Ged.Replace("1 _MILT", "1 RESN PRIVACY\n1 _MILT"));

        GedFire.Gen.PrivacyFilter.Apply(model, 2026);

        var person = model.Individuals["@I1@"];
        Assert.Empty(person.Facts);
        Assert.Empty(person.OtherNames);
        Assert.Empty(person.Sources);
        Assert.Empty(model.Families["@F1@"].Facts);
    }

    [Fact]
    public void ASourceCitedOnlyByAnAttribute_IsEmbeddedWithThePerson()
    {
        var model = MatchTestModels.Build("0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @S1@ SOUR\n1 TITL T\n0 @I1@ INDI\n1 NAME A /B/\n1 OCCU x\n2 SOUR @S1@\n0 TRLR\n");

        var person = (PersonRecord)Mapper.Map(model, "@I1@", includeSources: true);

        Assert.Equal("@S1@", Assert.Single(person.Sources!).Xref);
    }
}
