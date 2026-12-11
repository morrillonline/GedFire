using System.Text;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;
using GedFire.Gen;
using GedFire.Mcp;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>
/// MediaOpDrafter, driven through ChangesetDrafter against a document: each media entry is one createOrUpdateMedia op in an
/// item of its own; an existing object named without files keeps them; portrait sets or clears its images' MEDI.
/// </summary>
public class MediaOpDrafterTests
{
    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Abel /Thorne/
        1 SEX M
        1 OBJE @M1@
        1 OBJE @M2@
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Thorne/
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        0 @M1@ OBJE
        1 FILE https://example.org/lots-1635.jpg
        2 FORM image/jpeg
        2 TITL Cambridge lot plan, 1635
        0 @M2@ OBJE
        1 FILE https://example.org/abel.jpg
        2 FORM image/jpeg
        3 MEDI photo
        2 TITL Abel Thorne
        2 TRAN https://example.org/abel-small.jpg
        3 FORM image/jpeg
        0 @M3@ OBJE
        1 FILE scans/will.pdf
        2 FORM application/pdf
        0 TRLR
        """;

    static DraftResult Draft(params DraftMedia[] media) =>
        new ChangesetDrafter(new ModelDraftLookup(SiteTestSupport.Build70(Document))).Draft([], media: media);

    static GedDocument Applied(DraftResult draft)
    {
        Assert.True(draft.Success, string.Join("; ", draft.Errors));
        var changeset = Changeset.Parse(draft.Changeset!.ToJsonString());
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), changeset, [.. changeset.Items.Select(i => i.Number)], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!));
    }

    static DraftMedia Existing(string xref, bool? portrait = null) => new(xref, null, null, []) { Portrait = portrait };

    [Fact]
    public void MarkingAHeldObjectAPortrait_RestatesItsFiles_SetsOnlyTheMedium_AndThePageShowsItOnTheCard()
    {
        var draft = Draft(Existing("@M2@", portrait: true));

        var op = Assert.Single(OpsOf(draft, "createOrUpdateMedia"));
        var file = Assert.Single(op.GetProperty("files").EnumerateArray());
        Assert.Equal(("https://example.org/abel.jpg", "_PORTRAIT"), (file.GetProperty("path").GetString(), file.GetProperty("medium").GetString()));
        Assert.Equal("@M2@ media", ChangesetOf(draft).GetProperty("items")[0].GetProperty("target").GetString());

        var doc = Applied(draft);
        var held = doc.ByXref["@M2@"].FirstChild("FILE")!;
        Assert.Equal("_PORTRAIT", held.FirstChild("FORM")!.FirstChild("MEDI")!.Value);
        Assert.Equal("https://example.org/abel-small.jpg", held.FirstChild("TRAN")!.Value);

        string page = SiteTestSupport.FamilyPage(SiteTestSupport.Generate(ModelBuilder.Build(doc)));
        Assert.Contains("<figure class=\"portrait\"><img src=\"https://example.org/abel.jpg\"", page);
        Assert.Contains("<figure class=\"bio-media\"><img src=\"https://example.org/lots-1635.jpg\"", page);
    }

    [Fact]
    public void ClearingAPortraitMark_RemovesTheMediumFromItsImages()
    {
        var marked = Applied(Draft(Existing("@M2@", portrait: true)));
        var lookup = new ModelDraftLookup(ModelBuilder.Build(marked));

        var draft = new ChangesetDrafter(lookup).Draft([], media: [Existing("@M2@", portrait: false)]);

        var file = Assert.Single(Assert.Single(OpsOf(draft, "createOrUpdateMedia")).GetProperty("files").EnumerateArray());
        Assert.False(file.TryGetProperty("medium", out _));
        Assert.Contains(draft.Decisions, d => d.Detail == "media @M2@: no longer marked as a portrait");
    }

    [Fact]
    public void ANewObject_IsCreatedAndLinkedToTheFamily()
    {
        var draft = Draft(new DraftMedia("@NewM1@", "Salisbury house lots, 1639",
            [new DraftMediaFile("https://example.org/lots-1639.jpg", "image/jpeg", null, null)], [new DraftMediaLink(null, "@F1@", null)]));

        Assert.Equal("@NewM1@ media: Salisbury house lots, 1639", ChangesetOf(draft).GetProperty("items")[0].GetProperty("target").GetString());
        Assert.Empty(GedCore.Contract.ChangesetContract.Check(ChangesetOf(draft)).Errors);
        var doc = Applied(draft);
        var link = Assert.Single(doc.ByXref["@F1@"].ChildrenByTag("OBJE"));
        Assert.Equal("Salisbury house lots, 1639", doc.ByXref[link.Value].FirstChild("TITL")!.Value);
    }

    [Fact]
    public void LinkingAHeldObject_KeepsItsFiles()
    {
        var doc = Applied(Draft(new DraftMedia("@M1@", null, null, [new DraftMediaLink(null, "@F1@", "Cambridge lots")])));

        Assert.Equal("@M1@", Assert.Single(doc.ByXref["@F1@"].ChildrenByTag("OBJE")).Value);
        Assert.Equal("https://example.org/lots-1635.jpg", Assert.Single(doc.ByXref["@M1@"].ChildrenByTag("FILE")).Value);
    }

    [Theory]
    [InlineData("@M9@", null, "media[0].xref @M9@ is not a media object in the document; give files to create one with a @New<token>@ xref.")]
    [InlineData("@M3@", null, "media[0]: @M3@'s file \"scans/will.pdf\" is outside media/, so it cannot be restated unchanged; give its files in full.")]
    [InlineData("@M1@", "@I9@", "media[0].attachTo[0] names @I9@, which is not a record in the document.")]
    public void AnEntryThatCannotBeDrafted_IsRefused(string xref, string? person, string error)
    {
        var draft = Draft(new DraftMedia(xref, null, null, person is null ? [] : [new DraftMediaLink(person, null, null)]) { Portrait = person is null ? true : null });

        Assert.Equal(error, Assert.Single(draft.Errors));
    }

    [Fact]
    public void APortraitMarkOnAnObjectWithNoImage_IsRefused()
    {
        var draft = Draft(new DraftMedia("@M3@", null, [new DraftMediaFile("media/will.pdf", "application/pdf", null, null)], []) { Portrait = true });

        Assert.Equal("media[0].portrait: the object has no image file to mark as a portrait.", Assert.Single(draft.Errors));
    }
}
