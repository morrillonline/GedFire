using System.Text;
using GedCore.Ged70;
using GedCore.Import;

namespace GedCore.Tests;

public class GedcomMergerTests
{
    const string Master = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Ezra /Quill/
        1 BIRT
        2 DATE 1840
        2 SOUR @S1@
        3 PAGE p. 2
        1 RESI
        2 DATE 1860
        2 PLAC Dunmore, Vermont
        1 NOTE Ezra kept the mill on Dunmore Brook.
        0 @S1@ SOUR
        1 TITL Dunmore Town Book
        1 AUTH Dunmore Clerk
        0 TRLR
        """;

    static ImportOutcome Merge(string source)
    {
        using var read = ImportSource.Read(new MemoryStream(Encoding.UTF8.GetBytes(source)), new NoImportMedia());
        var people = new Dictionary<string, PersonDecision> { ["@P1@"] = PersonDecision.Matched("@I1@") };
        var media = new MediaPlanner(new NoImportMedia(), Path.Combine(Path.GetTempPath(), "gedfire-unused-" + Guid.NewGuid()));
        return GedcomMerger.Merge(Encoding.UTF8.GetBytes(Master), read.Document, people, media);
    }

    static GedRecord Ezra(ImportOutcome outcome) =>
        Ged70Parser.Read(new MemoryStream(outcome.OutputBytes!)).ByXref["@I1@"];

    static string Source(string facts) => $"""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @P1@ INDI
        1 NAME Ezra /Quill/
        {facts}
        0 @T1@ SOUR
        1 TITL Dunmore  town book
        1 AUTH Dunmore Clerk
        0 TRLR
        """;

    [Fact]
    public void ANoteDifferingOnlyInCaseSpacingAndPunctuation_IsNotAddedAgain()
    {
        var outcome = Merge(Source("1 NOTE ezra kept the mill, on Dunmore   Brook"));

        Assert.True(outcome.Success);
        Assert.Null(outcome.OutputBytes);
        Assert.Equal(0, outcome.Report.Counts.NotesAdded);
    }

    [Fact]
    public void AnotherNote_IsAdded()
    {
        var outcome = Merge(Source("1 NOTE He served as town clerk."));

        Assert.Equal(2, Ezra(outcome).ChildrenByTag("NOTE").Count());
        Assert.Equal(1, outcome.Report.Counts.NotesAdded);
    }

    [Fact]
    public void TheSameSourceIsReused_ACitationHeldIsNotRepeated_AndANewPageIsAddedToTheAgreeingFact()
    {
        var outcome = Merge(Source("""
            1 BIRT
            2 DATE 1840
            2 SOUR @T1@
            3 PAGE p.  2
            2 SOUR @T1@
            3 PAGE p. 9
            3 QUAY 1
            """));

        var citations = Ezra(outcome).FirstChild("BIRT")!.ChildrenByTag("SOUR").ToList();
        Assert.Equal(["p. 2", "p. 9"], citations.Select(c => c.FirstChild("PAGE")!.Value));
        Assert.All(citations, c => Assert.Equal("@S1@", c.Value));
        Assert.Equal("1", citations[1].FirstChild("QUAY")!.Value);
        Assert.Equal((1, 0), (outcome.Report.Counts.CitationsAdded, outcome.Report.Counts.SourcesAdded));
    }

    [Fact]
    public void ARepeatableFactOnANewDate_IsAdded_AndOneOnAHeldDateThatDiffers_IsAConflict()
    {
        var outcome = Merge(Source("""
            1 RESI
            2 DATE 1870
            2 PLAC Hartwell, Vermont
            1 RESI
            2 DATE 1860
            2 PLAC Hartwell, Vermont
            """));

        Assert.Equal(["1860", "1870"], Ezra(outcome).ChildrenByTag("RESI").Select(r => r.FirstChild("DATE")!.Value).Order());
        var conflict = Assert.Single(outcome.Report.Conflicts);
        Assert.Equal(("RESI", "1860, Dunmore, Vermont", "1860, Hartwell, Vermont"),
            (conflict.Fact, conflict.Master.Value, conflict.Source.Value));
    }
}
