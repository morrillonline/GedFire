using System.Text;
using GedCore.Apply;
using GedCore.Cleanup;
using GedCore.Drafting;
using GedCore.Ged70;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

public class QuotationStripperTests
{
    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Jacob /Test/
        1 BIRT
        2 DATE 1648
        2 SOUR @S1@
        3 PAGE p. 10
        3 DATA
        4 TEXT Jacob son of John born 3 May 1648
        3 QUAY 2
        3 NOTE The clerk wrote the day twice.
        2 SOUR @S4@
        3 PAGE Notebook 2
        3 DATA
        4 TEXT My grandmother said he was born in the spring.
        1 RELI Quaker
        2 SOUR @S2@
        3 PAGE Will, p. 3
        3 DATA
        4 TEXT being of the people called Quakers
        3 QUAY 3
        1 EVEN Constable
        2 TYPE Town office
        2 DATE 1690
        2 SOUR @S2@
        3 PAGE Will, p. 3
        3 DATA
        4 TEXT chosen constable 1690
        1 EVEN Constable
        2 TYPE Town office
        2 DATE 1695
        2 SOUR @S2@
        3 PAGE Will, p. 3
        3 DATA
        4 TEXT chosen constable again 1695
        1 DEAT
        2 DATE 1718
        2 SOUR @S2@
        3 PAGE Will, p. 4
        3 DATA
        4 TEXT proved 1718
        2 SOUR @S2@
        3 DATA
        4 TEXT will proved
        1 NOTE Jacob kept an inn at the ferry.
        2 SOUR @S2@
        3 PAGE Will, p. 3
        3 DATA
        4 TEXT my inn at the ferry
        3 QUAY 3
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Apphia /Test/
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        1 SOUR @S3@
        2 PAGE p. 161
        2 DATA
        3 TEXT Henry son of Jacob born 1670 … Apphia dau. of Jacob born 1672
        2 QUAY 3
        0 @S1@ SOUR
        1 TITL Town Births
        0 @S2@ SOUR
        1 TITL Probate Records
        0 @S3@ SOUR
        1 TITL Salisbury Births
        0 @S4@ SOUR
        1 TITL Personal note
        0 TRLR
        """;

    static readonly FakeLookup Catalog = new(sources: new()
    {
        ["Town Births"] = "@S1@", ["Probate Records"] = "@S2@", ["Salisbury Births"] = "@S3@",
    });

    static DraftSource Source(string name, string locator) => new(name, null, null, locator, null, "original", "primary");

    static readonly DraftFinding[] Findings =
    [
        Finding("F-BIRTH", Source("Town Births", "p. 10"), "Jacob son of John born 3 May 1648; Mary dau. of John born 1650", []),
        Finding("F-WILL", Source("Probate Records", "Will, p. 3"),
            "I Jacob, being of the people called Quakers, chosen constable 1690 and chosen constable again 1695, give my inn at the ferry", []),
        Finding("F-PROVED", Source("Probate Records", "Will, p. 4"), "The will was presented to the court.", []),
        Finding("F-HENRY", Source("Salisbury Births", "p. 161"), "Henry son of Jacob born 1670", []),
        Finding("F-APPHIA", Source("Salisbury Births", "p. 161"), "Apphia dau. of Jacob born 1672", []),
    ];

static string Edited(params (string From, string To)[] edits) =>
        edits.Aggregate(Document.ReplaceLineEndings("\n"), (text, edit) => text.Replace(edit.From, edit.To));

    static GedDocument Parse(string text) => Ged70Parser.Parse(text.ReplaceLineEndings("\r\n") + "\r\n");

    static QuotationStripResult Draft(string document = Document, int minLength = 0) =>
        QuotationStripper.Draft(Parse(document), Findings, Catalog, minLength);

    static ApplyResult Apply(QuotationStripResult drafted, string document = Document, bool dryRun = false)
    {
        var changeset = Changeset.Parse(drafted.Changeset.ToJsonString());
        return ChangesetApplier.Run(Encoding.UTF8.GetBytes(document.ReplaceLineEndings("\r\n") + "\r\n"), changeset,
            [.. changeset.Items.Select(i => i.Number)], dryRun);
    }

    [Fact]
    public void EveryQuotationCopiedFromAFinding_IsStripped_OnFactsAttributesNotesAndFamilies()
    {
        var report = Draft().Report;

        Assert.Equal(
            [("@I1@", "BIRT 1648"), ("@I1@", "RELI Quaker"), ("@I1@", "EVEN Constable 1690"), ("@I1@", "EVEN Constable 1695"),
             ("@I1@", "note \"Jacob kept an inn at the ferry.\""), ("@F1@", "family record")],
            report.Stripped.Select(s => (s.Record, s.Structure)));
        Assert.Equal(["F-WILL"], report.Stripped[1].Findings);
    }

    [Fact]
    public void ApplyingTheCleanup_RemovesOnlyTheText_AndValidationCallsItStripOnly()
    {
        var drafted = Draft();

        var validated = Apply(drafted, dryRun: true);
        var applied = Apply(drafted);

        Assert.True(validated.Success, string.Join("; ", validated.Errors));
        Assert.Equal(new QuotationStrip(6, drafted.Report.Totals.Characters), validated.QuotationStrip);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var jacob = Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"];
        var birth = jacob.FirstChild("BIRT")!.ChildrenByTag("SOUR").First();
        Assert.Equal(["PAGE", "QUAY", "NOTE"], birth.Children.Select(c => c.Tag));
        Assert.Equal("1648", jacob.FirstChild("BIRT")!.FirstChild("DATE")!.Value);
        Assert.Equal("Jacob kept an inn at the ferry.", jacob.FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void ASecondRunOnTheCleanedTree_DraftsAnEmptyChangeset()
    {
        var applied = Apply(Draft());

        var again = QuotationStripper.Draft(Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)), Findings, Catalog);

        Assert.Empty(again.Changeset["items"]!.AsArray());
        Assert.Empty(again.Report.Stripped);
    }

    [Fact]
    public void ATextJoiningQuotationsOfTwoFindingsOfOnePage_IsStrippedOnce_NamingBoth()
    {
        var family = Assert.Single(Draft().Report.Stripped, s => s.Record == "@F1@");

        Assert.Equal(["F-HENRY", "F-APPHIA"], family.Findings);
    }

    [Fact]
    public void QuotationsNoFindingHolds_AreLeftAlone_WithTheReason()
    {
        var report = Draft().Report;

        Assert.Equal(
            [("@S4@", "Notebook 2", QuotationStripper.NoFinding), ("@S2@", "Will, p. 4", QuotationStripper.NotInExtract),
             ("@S2@", null, QuotationStripper.NoPage)],
            report.LeftAlone.Select(k => (k.Source, k.Page, k.Reason)));
        Assert.Equal(new Dictionary<string, int>
        {
            [QuotationStripper.NoFinding] = 1, [QuotationStripper.NoPage] = 1, [QuotationStripper.NotInExtract] = 1,
        }, report.Totals.LeftAlone);
    }

    [Fact]
    public void AMinimumLength_LeavesShorterQuotationsAlone()
    {
        var report = Draft(minLength: 25).Report;

        Assert.Contains(report.LeftAlone, k => k.Structure == "EVEN Constable 1690" && k.Reason == QuotationStripper.TooShort);
        Assert.DoesNotContain(report.Stripped, s => s.Structure == "EVEN Constable 1690");
    }

    [Fact]
    public void FactsNoSelectorCanPickOut_AreStrippedByTheirCitationsOwnText()
    {
        string twins = Document.Replace("2 DATE 1695", "2 DATE 1690");

        var drafted = Draft(twins);
        var applied = Apply(drafted, twins);

        Assert.Equal(2, drafted.Report.Stripped.Count(s => s.Structure == "EVEN Constable 1690"));
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var constables = Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("EVEN");
        Assert.All(constables, c => Assert.Null(c.FirstChild("SOUR")!.FirstChild("DATA")));
    }

    [Fact]
    public void TwinFactsQuotingTheSameText_AreLeftAlone()
    {
        string twins = Document.Replace("2 DATE 1695", "2 DATE 1690").Replace("chosen constable again 1695", "chosen constable 1690");

        var report = Draft(twins).Report;

        Assert.Equal(2, report.LeftAlone.Count(k => k.Structure == "EVEN Constable 1690" && k.Reason == QuotationStripper.QuotedTwice));
    }

    [Fact]
    public void AQuotationUnderAnotherSourceTitle_IsMatchedByItsPage()
    {
        string retitled = Edited(("1 SOUR @S3@\n2 PAGE p. 161", "1 SOUR @S5@\n2 PAGE p. 161"), ("0 TRLR", "0 @S5@ SOUR\n1 TITL Salisbury VR\n0 TRLR"));

        var family = Assert.Single(Draft(retitled).Report.Stripped, s => s.Record == "@F1@");

        Assert.Equal(QuotationStripper.ByPage, family.Rule);
        Assert.Equal(["F-HENRY", "F-APPHIA"], family.Findings);
    }

    [Fact]
    public void ALongQuotationOnAnyPage_IsMatchedByItsText_AndAShortOneIsNot()
    {
        string moved = Edited(
            ("3 PAGE Will, p. 3\n3 DATA\n4 TEXT my inn at the ferry", "3 PAGE Will, page three\n3 DATA\n4 TEXT my inn at the ferry"),
            ("4 TEXT being of the people called Quakers", "4 TEXT I Jacob, being of the people called Quakers, chosen constable"),
            ("1 RELI Quaker\n2 SOUR @S2@\n3 PAGE Will, p. 3", "1 RELI Quaker\n2 SOUR @S1@\n3 PAGE Register 4"));

        var report = Draft(moved).Report;

        var religion = Assert.Single(report.Stripped, s => s.Structure == "RELI Quaker");
        Assert.Equal(QuotationStripper.ByText, religion.Rule);
        Assert.Equal(["F-WILL"], religion.Findings);
        Assert.Contains(report.LeftAlone, k => k.Page == "Will, page three" && k.Reason == QuotationStripper.NoFinding);
        Assert.All(report.Stripped.Where(s => s.Structure != "RELI Quaker"), s => Assert.Equal(QuotationStripper.ByTitleAndPage, s.Rule));
    }

    [Fact]
    public void ThePersonalNoteSource_IsNeverStripped()
    {
        string personal = Edited(
            ("1 TITL Personal note", "1 TITL Personal note\n1 NOTE NOCITATION: TRUE|"), ("2 SOUR @S1@\n3 PAGE p. 10", "2 SOUR @S4@\n3 PAGE p. 10"));

        var report = Draft(personal).Report;

        Assert.Equal(2, report.LeftAlone.Count(k => k.Source == "@S4@" && k.Reason == QuotationStripper.PersonalNote));
        Assert.DoesNotContain(report.Stripped, s => s.Source == "@S4@");
    }

    [Fact]
    public void TextNotInTheExtract_IsReportedWithWhereItPartsFromTheFinding()
    {
        string revised = Document.Replace("4 TEXT being of the people called Quakers", "4 TEXT I Jacob, being of the people called Friends");

        var kept = Assert.Single(Draft(revised).Report.LeftAlone, k => k.Structure == "RELI Quaker");

        Assert.Equal(QuotationStripper.NotInExtract, kept.Reason);
        Assert.Equal(new QuotationDivergence("F-WILL", "of the people called", "Friends", "Quakers, chosen constable 1690"), kept.Divergence);
    }

    [Fact]
    public void TheDraftedChangeset_Validates_WhenTheTreeHoldsABlankText_AQuayOutOfRange_AndAGarbledName()
    {
        string awkward = Document.ReplaceLineEndings("\n")
            .Replace("4 TEXT being of the people called Quakers\n3 QUAY 3", "4 TEXT being of the people called Quakers\n3 QUAY 5")
            .Replace("4 TEXT proved 1718", "4 TEXT")
            .Replace("1 NAME Apphia /Test/", "1 NAME Apphia /CÃ´tÃ©/\n1 BIRT\n2 DATE 1672\n2 SOUR @S3@\n3 PAGE p. 161\n3 DATA\n4 TEXT Apphia dau. of Jacob born 1672");

        var drafted = Draft(awkward);
        var validated = Apply(drafted, awkward, dryRun: true);

        Assert.True(validated.Success, string.Join("; ", validated.Errors));
        Assert.Contains(drafted.Report.LeftAlone, k => k.Structure == "RELI Quaker" && k.Reason == QuotationStripper.BadQuay);
        Assert.Contains(drafted.Report.LeftAlone, k => k.Page == "Will, p. 4" && k.Reason == QuotationStripper.Blank);
        Assert.Contains(drafted.Changeset["items"]!.AsArray(), i => (string?)i!["target"] == "@I2@: finding quotations");
    }

    [Fact]
    public void TheChangesetCarriesEachFindingsEvidence()
    {
        var table = Draft().Changeset["findings"]!.AsArray();

        var will = Assert.Single(table, f => (string?)f!["id"] == "F-WILL")!;
        Assert.Equal("@S2@", (string?)will["source"]!["ref"]);
        Assert.StartsWith("I Jacob, being of the people", (string?)will["extract"]);
    }
}
