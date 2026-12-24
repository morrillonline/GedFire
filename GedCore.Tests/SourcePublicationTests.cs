namespace GedCore.Tests;

/// <summary>A source's PUBL, written, changed and removed by createOrUpdateSource.</summary>
public class SourcePublicationTests : ApplyTestBase
{
    string Create(string fields)
    {
        WriteBaseFile();
        var result = RunExpectSuccess($$"""
            { "newSources": [ { "xref": "@NewS1@", "ops": [
                { "op": "createOrUpdateSource", "xref": "@NewS1@", "title": "History", {{fields}} } ] } ],
              "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateCitation", "record": "@I00001@", "fact": "BIRT",
                "citations": [ { "source": "@NewS1@", "page": "4", "quay": 1 } ] } ] } ] }
            """);
        return result.MintedXrefs["@NewS1@"];
    }

    void Update(string xref, string publ) => RunExpectSuccess($$"""
        { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateSource", "xref": "{{xref}}", "publ": "{{publ}}" } ] } ] }
        """);

    (string? Publ, string? Note) Held(string xref)
    {
        var source = ReadDoc().ByXref[xref];
        return (source.FirstChild("PUBL")?.Value, source.FirstChild("NOTE")?.Value);
    }

    [Fact]
    public void ANewSource_HoldsItsPublication_InPublAndItsNote()
    {
        string xref = Create("""
            "publ": "Boston: Ames, 1890", "url": "https://example.org/h"
            """);

        Assert.Equal(("Boston: Ames, 1890", "History (Boston: Ames, 1890), online at https://example.org/h."), Held(xref));
    }

    [Fact]
    public void APublication_CanBeChangedAndRemoved()
    {
        string xref = Create("""
            "publ": "Boston: Ames, 1890"
            """);

        Update(xref, "Salem: Ames, 1891");
        Assert.Equal(("Salem: Ames, 1891", "History (Salem: Ames, 1891)."), Held(xref));

        Update(xref, "");
        Assert.Equal((null, "History."), Held(xref));
    }

    [Fact]
    public void AnAbbreviation_CanBeWrittenChangedAndRemoved()
    {
        string xref = Create("""
            "abbr": "Ames, History"
            """);
        string? Abbr() => ReadDoc().ByXref[xref].FirstChild("ABBR")?.Value;
        void Set(string abbr) => RunExpectSuccess($$"""
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateSource", "xref": "{{xref}}", "abbr": "{{abbr}}" } ] } ] }
            """);
        Assert.Equal("Ames, History", Abbr());

        Set("Ames, Annals");
        Assert.Equal("Ames, Annals", Abbr());

        Set("");
        Assert.Null(Abbr());
    }

    [Fact]
    public void APublicationAlone_LeavesANoteWordedElsewhere()
    {
        WriteFile([.. BaseLines[..^1], "0 @S00002@ SOUR", "1 TITL Annals", "1 NOTE Ames, Annals of the town, 2nd ed.", "0 TRLR"]);

        Update("@S00002@", "Boston: Ames, 1890");

        Assert.Equal(("Boston: Ames, 1890", "Ames, Annals of the town, 2nd ed."), Held("@S00002@"));
    }
}
