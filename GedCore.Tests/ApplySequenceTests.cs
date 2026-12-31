using GedCore.Apply;
using GedCore.Ged70;

namespace GedCore.Tests;

/// <summary>ApplySequence: changesets applied in memory in order, and reported as one run.</summary>
public class ApplySequenceTests
{
    private static readonly byte[] Held = System.Text.Encoding.UTF8.GetBytes(string.Join("\n",
        "0 HEAD", "1 GEDC", "2 VERS 7.0",
        "0 @I1@ INDI", "1 NAME Thomas /Ash/", "1 SEX M", "1 FAMS @F1@",
        "0 @I2@ INDI", "1 NAME Susanna //", "1 SEX F", "1 FAMS @F1@",
        "0 @I3@ INDI", "1 NAME Abel /Ash/",
        "0 @F1@ FAM", "1 HUSB @I1@", "1 WIFE @I2@",
        "0 TRLR", ""));

    private static ApplyResult Apply(ApplySequence sequence, string op)
    {
        var changeset = Changeset.Parse($$"""{ "items": [ { "item": 1, "ops": [ {{op}} ] } ] }""");
        return sequence.Apply(changeset, [1]);
    }

    private const string Occupation = """{ "op": "createOrUpdateStructure", "record": "@I3@", "path": [ { "tag": "OCCU" } ], "value": "Weaver" }""";
    private const string Education = """{ "op": "createOrUpdateStructure", "record": "@I3@", "path": [ { "tag": "EDUC" } ], "value": "Grammar school" }""";

    [Fact]
    public void EachChangesetReadsWhatTheOnesBeforeItLeft_AndSoFarCoversThemAll()
    {
        var sequence = new ApplySequence(Held);

        var first = Apply(sequence, Occupation);
        Assert.True(first.Success, string.Join("; ", first.Errors));
        var second = Apply(sequence, Education);
        Assert.True(second.Success, string.Join("; ", second.Errors));
        var run = sequence.SoFar();

        Assert.Null(run.Before!.ByXref["@I3@"].FirstChild("OCCU"));
        Assert.NotNull(run.After!.ByXref["@I3@"].FirstChild("OCCU"));
        Assert.NotNull(run.After.ByXref["@I3@"].FirstChild("EDUC"));
        Assert.Equal(sequence.Document, run.OutputBytes);
    }

    [Fact]
    public void AFailedChangesetLeavesTheDocumentAsItWas()
    {
        var sequence = new ApplySequence(Held);

        var result = Apply(sequence, """{ "op": "createOrUpdateStructure", "record": "@I99@", "path": [ { "tag": "OCCU" } ], "value": "Weaver" }""");

        Assert.False(result.Success);
        Assert.False(sequence.Changed);
        Assert.Equal(Held, sequence.Document);
    }

    private const string CitedOccupation =
        """{ "op": "createOrUpdateVital", "record": "@I3@", "fact": "OCCU", "value": "Weaver", "citations": [ { "source": "@S1@", "page": "p. 1", "quay": 2 } ] }""";

    private static ApplySequence Cited() => new(System.Text.Encoding.UTF8.GetBytes(
        System.Text.Encoding.UTF8.GetString(Held).Replace("0 TRLR", "0 @S1@ SOUR\n1 TITL Register\n0 @I4@ INDI\n1 NAME Abel /Ash/\n0 TRLR")));

    [Fact]
    public void ABiographyFactFollowsItsPersonThroughALaterMerge()
    {
        var sequence = Cited();
        Assert.True(Apply(sequence, CitedOccupation).Success);
        var merged = Apply(sequence, """{ "op": "mergePerson", "survivor": "@I4@", "duplicate": "@I3@" }""");
        Assert.True(merged.Success, string.Join("; ", merged.Errors));

        var write = Assert.Single(sequence.SoFar().Changes.Biographies);

        Assert.Equal("@I4@", write.Record);
    }

    [Fact]
    public void ABiographyFactALaterChangesetRemoves_IsNotCredited()
    {
        var sequence = Cited();
        Assert.True(Apply(sequence, CitedOccupation).Success);
        var removed = Apply(sequence, """{ "op": "deleteVital", "record": "@I3@", "fact": "OCCU" }""");
        Assert.True(removed.Success, string.Join("; ", removed.Errors));

        Assert.Empty(sequence.SoFar().Changes.Biographies);
    }
}
