using GedCore.Apply;

namespace GedCore.Tests;

public class DeleteCitationTextOpTests : ApplyTestBase
{
    const string Quoted = "Allen, son of Harvey and Nellie, born 1928";

    static List<string> WithBirthCitation(params string[] citationLines)
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("2 PLAC Minnesota") + 1, citationLines);
        return lines;
    }

    static string[] QuotedCitation(string page = "p. 12", string quay = "3", string text = Quoted) =>
        ["2 SOUR @S00001@", $"3 PAGE {page}", "3 DATA", $"4 TEXT {text}", $"3 QUAY {quay}", "3 NOTE The clerk wrote the year only."];

    static string Strip(string selector, string text = Quoted) =>
        $$"""
        { "items": [ { "item": 1, "ops": [
          { "op": "deleteCitationText", "record": "@I00001@", {{selector}}, "source": "@S00001@", "text": "{{text}}" } ] } ] }
        """;

    const string Birth = "\"fact\": \"BIRT\", \"page\": \"p. 12\", \"quay\": 3";

    GedRecord BirthCitation() => Assert.Single(ReadDoc().ByXref["@I00001@"].FirstChild("BIRT")!.ChildrenByTag("SOUR"));

    [Fact]
    public void TheQuotedText_IsRemoved_AndThePageGradeAndCommentaryStay()
    {
        WriteFile(WithBirthCitation(QuotedCitation()));

        var result = RunExpectSuccess(Strip(Birth));

        var citation = BirthCitation();
        Assert.Equal(["PAGE", "QUAY", "NOTE"], citation.Children.Select(c => c.Tag));
        Assert.Equal("p. 12", citation.FirstChild("PAGE")!.Value);
        Assert.Equal("The clerk wrote the year only.", citation.FirstChild("NOTE")!.FullValue());
        Assert.Contains(result.Log, l => l.EndsWith($"TEXT removed ({Quoted.Length} chars)"));
    }

    [Fact]
    public void ADataStructureHoldingMoreThanTheText_IsKept()
    {
        WriteFile(WithBirthCitation("2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", "4 DATE 1 JAN 1929", $"4 TEXT {Quoted}", "3 QUAY 3"));

        RunExpectSuccess(Strip(Birth));

        Assert.Equal(["DATE"], BirthCitation().FirstChild("DATA")!.Children.Select(c => c.Tag));
    }

    [Fact]
    public void AHeldTextThatDiffers_IsRefused_AndTheFileIsUntouched()
    {
        WriteFile(WithBirthCitation(QuotedCitation()));
        byte[] before = ReadBytes();

        var result = Run(Strip(Birth, "A different text"));

        Assert.False(result.Success);
        Assert.Contains("the citation of @S00001@ on page \"p. 12\" at QUAY 3 holds a different text", string.Join("; ", result.Errors));
        Assert.Equal(before, ReadBytes());
    }

    [Theory]
    [InlineData("\"fact\": \"BIRT\", \"page\": \"p. 99\", \"quay\": 3")]
    [InlineData("\"fact\": \"BIRT\", \"page\": \"p. 12\", \"quay\": 2")]
    [InlineData("\"fact\": \"BIRT\", \"page\": \"p. 12\"")]
    public void ASelectorMatchingNoCitation_IsRefused(string selector)
    {
        WriteFile(WithBirthCitation(QuotedCitation()));

        var result = Run(Strip(selector));

        Assert.Contains("no citation of @S00001@", string.Join("; ", result.Errors));
    }

    [Fact]
    public void ASecondRun_IsRefused_BecauseTheTextIsGone()
    {
        WriteFile(WithBirthCitation(QuotedCitation()));
        RunExpectSuccess(Strip(Birth));

        Assert.Contains("holds a different text", string.Join("; ", Run(Strip(Birth)).Errors));
    }

    [Fact]
    public void TwoCitationsQuotingTheSameText_AreRefusedAsAmbiguous()
    {
        WriteFile(WithBirthCitation([.. QuotedCitation(), .. QuotedCitation()]));

        var result = Run(Strip(Birth));

        Assert.Contains("2 citations of @S00001@ on page \"p. 12\" at QUAY 3 quote that text", string.Join("; ", result.Errors));
    }

    [Fact]
    public void OnePageQuotedAtTwoGrades_IsStrippedOneGradeAtATime()
    {
        WriteFile(WithBirthCitation([.. QuotedCitation(), .. QuotedCitation(quay: "1")]));

        RunExpectSuccess(Strip(Birth));

        var citations = ReadDoc().ByXref["@I00001@"].FirstChild("BIRT")!.ChildrenByTag("SOUR").ToList();
        Assert.Equal([("3", false), ("1", true)], citations.Select(c => (c.FirstChild("QUAY")!.Value, c.FirstChild("DATA") is not null)));
    }

    [Fact]
    public void ANotesCitation_IsSelectedByTheNotesText()
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("1 FAMS @F00002@"),
            ["1 NOTE Allen farmed near Duluth.", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", $"4 TEXT {Quoted}", "3 QUAY 3"]);
        WriteFile(lines);

        RunExpectSuccess(Strip("\"note\": \"Allen farmed near Duluth.\", \"page\": \"p. 12\", \"quay\": 3"));

        var note = ReadDoc().ByXref["@I00001@"].FirstChild("NOTE")!;
        Assert.Null(Assert.Single(note.ChildrenByTag("SOUR")).FirstChild("DATA"));
    }

    [Fact]
    public void AFamilysOwnCitation_IsSelectedAtRecordLevel()
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("1 CHIL @I00001@") + 1, ["1 SOUR @S00001@", "2 PAGE p. 12", "2 DATA", $"3 TEXT {Quoted}"]);
        WriteFile(lines);

        RunExpectSuccess(Strip("\"recordLevel\": true, \"page\": \"p. 12\"").Replace("@I00001@", "@F00001@"));

        Assert.Null(Assert.Single(ReadDoc().ByXref["@F00001@"].ChildrenByTag("SOUR")).FirstChild("DATA"));
    }

    [Fact]
    public void AnUndatedAttribute_IsSelectedByItsValue()
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("1 FAMS @F00002@"),
            ["1 OCCU Farmer", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", $"4 TEXT {Quoted}",
             "1 OCCU Miller", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", $"4 TEXT {Quoted}"]);
        WriteFile(lines);

        RunExpectSuccess(Strip("\"fact\": \"OCCU\", \"match\": { \"value\": \"Miller\" }, \"page\": \"p. 12\""));

        var occupations = ReadDoc().ByXref["@I00001@"].ChildrenByTag("OCCU").ToList();
        Assert.Equal([true, false], occupations.Select(o => o.FirstChild("SOUR")!.FirstChild("DATA") is not null));
    }

    [Fact]
    public void FactsTheSelectorCannotTellApart_AreSearchedForTheCitationsOwnText()
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("1 FAMS @F00002@"),
            ["1 OCCU Farmer", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", "4 TEXT Allen farmed in 1950",
             "1 OCCU Farmer", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", $"4 TEXT {Quoted}"]);
        WriteFile(lines);

        RunExpectSuccess(Strip("\"fact\": \"OCCU\", \"match\": { \"value\": \"Farmer\" }, \"page\": \"p. 12\""));

        var occupations = ReadDoc().ByXref["@I00001@"].ChildrenByTag("OCCU").ToList();
        Assert.Equal([true, false], occupations.Select(o => o.FirstChild("SOUR")!.FirstChild("DATA") is not null));
    }

    [Fact]
    public void FactsTheSelectorCannotTellApart_QuotingTheSameText_AreRefused()
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("1 FAMS @F00002@"),
            ["1 OCCU Farmer", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", $"4 TEXT {Quoted}",
             "1 OCCU Farmer", "2 SOUR @S00001@", "3 PAGE p. 12", "3 DATA", $"4 TEXT {Quoted}"]);
        WriteFile(lines);

        var result = Run(Strip("\"fact\": \"OCCU\", \"page\": \"p. 12\""));

        Assert.Contains("2 citations of @S00001@ on page \"p. 12\" with no QUAY across the 2 OCCU facts the selector matches quote that text",
            string.Join("; ", result.Errors));
    }

    [Fact]
    public void AStripOnlyRun_ReportsItsCitationsAndCharacters_AndWritesNoFact()
    {
        WriteFile(WithBirthCitation(QuotedCitation()));

        var result = Run(Strip(Birth), dryRun: true);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(new QuotationStrip(1, Quoted.Length), result.QuotationStrip);
        Assert.Empty(result.Changes.Facts);
    }

    [Fact]
    public void ARunWithAnyOtherOp_IsNotStripOnly()
    {
        WriteFile(WithBirthCitation(QuotedCitation()));
        string mixed = Strip(Birth).Replace("} ] } ] }",
            "}, { \"op\": \"deleteVital\", \"record\": \"@I00003@\", \"fact\": \"CENS\", \"match\": { \"date\": \"1930\" } } ] } ] }");

        var result = Run(mixed, dryRun: true);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Null(result.QuotationStrip);
    }
}
