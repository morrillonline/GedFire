using GedCore.Apply;

namespace GedCore.Tests;

/// <summary>deleteCitation's "text" selector: it names one citation of a source by the DATA.TEXT it holds.</summary>
public class DeleteCitationOpTests : ApplyTestBase
{
    static List<string> WithNameCitations(params string[] texts)
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("1 NAME Allen /Test/") + 1, texts.SelectMany(t => new[] { "2 SOUR @S00001@", "3 DATA", $"4 TEXT {t}" }));
        return lines;
    }

    static string Delete(string text, string extra = "") =>
        $$"""
        { "items": [ { "item": 1, "ops": [
          { "op": "deleteCitation", "record": "@I00001@", "fact": "NAME", "source": "@S00001@", "text": "{{text}}"{{extra}} } ] } ] }
        """;

    string[] NameTexts() =>
        [.. ReadDoc().ByXref["@I00001@"].FirstChild("NAME")!.ChildrenByTag("SOUR").Select(s => s.FirstChild("DATA")!.FirstChild("TEXT")!.FullValue())];

    [Fact]
    public void TheCitationHoldingTheText_IsRemoved_AndTheSourcesOtherCitationsStay()
    {
        WriteFile(WithNameCitations("He came from Kent.", "He was a weaver."));

        var result = RunExpectSuccess(Delete("He was a weaver."));

        Assert.Equal(["He came from Kent."], NameTexts());
        Assert.Contains(result.Log, l => l == "deleteCitation NAME on @I00001@: removed citation @S00001@");
    }

    [Fact]
    public void ATextNoCitationHolds_IsANoOp()
    {
        WriteFile(WithNameCitations("He came from Kent."));

        var result = RunExpectSuccess(Delete("He was a weaver."));

        Assert.Equal(["He came from Kent."], NameTexts());
        Assert.Contains(result.Log, l => l.EndsWith("no-op (no citation of @S00001@ holds that text)"));
    }

    [Fact]
    public void ATextTwoCitationsHold_IsRefused_AndTheFileIsUntouched()
    {
        WriteFile(WithNameCitations("He came from Kent.", "He came from Kent."));
        byte[] before = ReadBytes();

        var result = Run(Delete("He came from Kent."));

        Assert.False(result.Success);
        Assert.Contains("2 citations of @S00001@ hold that text", string.Join("; ", result.Errors));
        Assert.Equal(before, ReadBytes());
    }

    [Fact]
    public void TheText_IsSoughtAcrossEveryFactTheSelectorMatches()
    {
        var lines = WithNameCitations("He came from Kent.");
        lines.InsertRange(lines.IndexOf("1 SEX M"), ["1 NAME Allan /Test/", "2 SOUR @S00001@", "3 DATA", "4 TEXT He was a weaver."]);
        WriteFile(lines);

        RunExpectSuccess(Delete("He was a weaver."));

        Assert.Empty(ReadDoc().ByXref["@I00001@"].ChildrenByTag("NAME").Last().ChildrenByTag("SOUR"));
    }

    [Fact]
    public void ACommentarySelectorWithText_IsRefused()
    {
        WriteFile(WithNameCitations("He came from Kent."));

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteCitation", "record": "@I00001@", "fact": "NAME", "source": "@VOID@", "commentary": "x", "text": "y" } ] } ] }
            """);

        Assert.Contains("a @VOID@ citation holds no text", string.Join("; ", result.Errors));
    }
}
