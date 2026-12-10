using System.Text;
using System.Text.RegularExpressions;
using GedCore.Apply;
using GedCore.Cleanup;
using GedCore.Ged70;
using GedCore.Policy;

namespace GedCore.Tests;

public class PagePathStripperTests
{
    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Ezra /Quillfeather/
        1 BIRT
        2 DATE 1801
        2 SOUR @S1@
        3 PAGE Births, p. 14; raw cache lake/raw/fg/123.html
        3 DATA
        4 TEXT Ezra son of Amos born 1801
        3 QUAY 3
        3 NOTE The clerk wrote the year only.
        1 RESI
        2 SOUR @S1@
        3 PAGE Census, sheet 4; raw cache lake/raw/r1.html
        1 RESI
        2 SOUR @S1@
        3 PAGE Census, sheet 9; raw cache lake/raw/r2.html
        1 DEAT
        2 DATE 1877
        2 SOUR @S1@
        3 PAGE lake/raw/fg/125.html
        2 SOUR @S1@
        3 PAGE p. 3
        1 NOTE Ezra farmed at Larkspur.
        2 SOUR @S1@
        3 PAGE Pg183No.12 (lake/raw/fg/124.html), entry 3
        0 @I2@ INDI
        1 NAME Amos /Quillfeather/
        1 BURI
        2 SOUR @S1@
        3 PAGE copied from lake/raw/a and lake/raw/b
        0 @S1@ SOUR
        1 TITL Fictional County Register
        0 TRLR
        """;

    static readonly Regex[] Banned = [new(@"\blake[\\/]raw[\\/]", RegexOptions.IgnoreCase)];

    static string Crlf(string text) => text.ReplaceLineEndings("\r\n") + "\r\n";

    static PageStripResult Draft(string document = Document) => PagePathStripper.Draft(Ged70Parser.Parse(Crlf(document)), Banned);

    static ApplyResult Apply(PageStripResult drafted, bool dryRun = false)
    {
        var changeset = Changeset.Parse(drafted.Changeset.ToJsonString());
        return ChangesetApplier.Run(Encoding.UTF8.GetBytes(Crlf(Document)), changeset, [.. changeset.Items.Select(i => i.Number)], dryRun);
    }

    [Fact]
    public void TheBannedPartOfEachPage_IsRemovedWithItsSeparator()
    {
        var report = Draft().Report;

        Assert.Equal(
            [("BIRT 1801", "Births, p. 14"), ("RESI", "Census, sheet 4"), ("RESI", "Census, sheet 9"),
             ("note \"Ezra farmed at Larkspur.\"", "Pg183No.12, entry 3")],
            report.Rewritten.Select(r => (r.Structure, r.NewPage)));
        Assert.Equal(" (lake/raw/fg/124.html)", report.Rewritten[3].Part);
    }

    [Fact]
    public void APageThatIsAllBannedText_OrHoldsItInNoSeparablePart_IsLeftAlone()
    {
        var report = Draft().Report;

        Assert.Equal(
            [("DEAT 1877", PagePathStripper.WholePage), ("BURI", PagePathStripper.NotSeparable)],
            report.LeftAlone.Select(k => (k.Structure, k.Reason)));
    }

    [Fact]
    public void TheChangesetValidatesAsPageOnly_ChangesNothingElse_AndSatisfiesThePolicy()
    {
        var drafted = Draft();

        var validated = Apply(drafted, dryRun: true);
        var applied = Apply(drafted);

        Assert.True(validated.Success, string.Join("; ", validated.Errors));
        Assert.Equal(new PageStrip(4), validated.PageStrip);
        var policy = ChangesetPolicy.Load(new MemoryStream("""{ "bannedPatterns": ["\\blake[\\\\/]raw[\\\\/]"] }"""u8.ToArray()));
        Assert.Empty(policy.Check(drafted.Changeset.ToJsonString()));
        var birth = Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].FirstChild("BIRT")!.FirstChild("SOUR")!;
        Assert.Equal(["Births, p. 14", "Ezra son of Amos born 1801", "3", "The clerk wrote the year only."],
            [birth.FirstChild("PAGE")!.Value, birth.FirstChild("DATA")!.FirstChild("TEXT")!.Value, birth.FirstChild("QUAY")!.Value,
             birth.FirstChild("NOTE")!.Value]);
    }

    [Fact]
    public void ASecondRunOnTheCleanedTree_DraftsNoItems()
    {
        var applied = Apply(Draft());

        var again = PagePathStripper.Draft(Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)), Banned);

        Assert.Empty(again.Changeset["items"]!.AsArray());
        Assert.Empty(again.Report.Rewritten);
    }

    [Fact]
    public void TwoCitationsWithOnePageWhereTheOpSearches_AreLeftAlone()
    {
        string twins = Document.Replace("Census, sheet 9; raw cache lake/raw/r2.html", "Census, sheet 4; raw cache lake/raw/r1.html");

        var report = Draft(twins).Report;

        Assert.Equal(2, report.LeftAlone.Count(k => k.Structure == "RESI" && k.Reason == PagePathStripper.SamePageTwice));
    }

    [Fact]
    public void BannedTextInNoLocalPath_IsLeftAlone_EvenInAWebAddress()
    {
        string pages = Document
            .Replace("3 PAGE p. 3", "3 PAGE Roll 599, File S43023/BLWT1396-150")
            .Replace("3 PAGE copied from lake/raw/a and lake/raw/b", "3 PAGE Burials (https://example.org/lake/raw/b)");
        Regex[] banned = [.. Banned, new(@"\bS\d{5}\b")];

        var report = PagePathStripper.Draft(Ged70Parser.Parse(Crlf(pages)), banned).Report;

        Assert.Equal(
            [("Roll 599, File S43023/BLWT1396-150", PagePathStripper.NotAPath), ("Burials (https://example.org/lake/raw/b)", PagePathStripper.NotAPath)],
            report.LeftAlone.Where(k => k.Reason == PagePathStripper.NotAPath).Select(k => (k.Page, k.Reason)));
        Assert.Equal(4, report.Rewritten.Count);
    }
}
