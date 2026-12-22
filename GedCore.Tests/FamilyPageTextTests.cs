using GedCore.Proposals;
using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

public class FamilyPageTextTests
{
    const string Ged = """
        0 @I1@ INDI
        1 NAME John /Ash/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ann /Hale/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Levi /Ash/
        1 SEX M
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        """;

    static IReadOnlyList<PrintedBlock> Changes(string after) => FamilyPageText.Changes(Build55(Ged), Build55(after));

    static string With(string person, string events) =>
        Ged.ReplaceLineEndings("\n").Replace($"1 NAME {person}\n", $"1 NAME {person}\n{events}\n");

    [Fact]
    public void AnUnchangedTree_ChangesNoPage() => Assert.Empty(Changes(Ged));

    [Fact]
    public void ANewFact_IsGivenAsItsSentenceAndItsCardRow_WithoutFootnoteMarks()
    {
        var blocks = Changes(With("John /Ash/", "1 PROB\n2 DATE 2 JAN 1779\n2 SOUR Court file"));

        Assert.Equal(["Register sketch, John Ash and Ann Hale (@F1@)", "Cards, John Ash and Ann Hale (@F1@)"], blocks.Select(b => b.Heading));
        Assert.Equal(["His estate was probated 2 January 1779."], blocks[0].Lines);
        Assert.Equal(["John Ash — Probate: 2 January 1779"], blocks[1].Lines);
    }

    [Fact]
    public void AFactTheSketchOmits_IsStillGivenAsItsCardRow()
    {
        var block = Assert.Single(Changes(With("Ann /Hale/", "1 OCCU Weaver")));

        Assert.Equal(["Ann Hale — Occupation: Weaver"], block.Lines);
    }

    [Fact]
    public void ANote_IsNotAFactLine() => Assert.Empty(Changes(With("Levi /Ash/", "1 NOTE He kept the mill.")));
}
