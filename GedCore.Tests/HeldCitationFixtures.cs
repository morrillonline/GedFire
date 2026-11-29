using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;

namespace GedCore.Tests;

/// <summary>A document whose facts hold citations of same-titled sources, some without a page, for drafting citation ops against.</summary>
internal static class HeldCitationFixtures
{
    const string Title = "Town Vital Records";

    // Two sources share a title; the birth cites the second without a page, the death cites the first on a page.
    public const string HeldCitationDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Hiram /Test/
        1 SEX M
        1 BIRT
        2 DATE 1 JUN 1800
        2 SOUR @S2@
        3 DATA
        4 TEXT Hiram born 1 June 1800.
        1 DEAT
        2 DATE 1873
        2 SOUR @S1@
        3 PAGE p. 9
        0 @S1@ SOUR
        1 TITL Town Vital Records
        0 @S2@ SOUR
        1 TITL Town Vital Records
        0 TRLR
        """;

    sealed class DocumentLookup : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => (record, tag) switch
        {
            ("@I1@", "BIRT") => [new ExistingFact("1 JUN 1800", null, [new ExistingCitation("@S2@", null, "Hiram born 1 June 1800.", null)])],
            ("@I1@", "DEAT") => [new ExistingFact("1873", null, [new ExistingCitation("@S1@", "p. 9", null, null)])],
            _ => [],
        };

        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => SourceTitles.SameCollection(title, Title) ? "@S1@" : null;
        public ExistingSource? SourceRecord(string xref) => xref is "@S1@" or "@S2@" ? new ExistingSource(Title, null) : null;
        public string? PersonName(string xref) => xref == "@I1@" ? "Hiram /Test/" : null;
        public bool? HasRecord(string xref) => xref is "@I1@" or "@S1@" or "@S2@";
    }

    public static DraftFinding HeldCitationFinding(string? sourceRef, string? locator, params DraftFact[] facts) =>
        new("F-1", new DraftSource(Title, null, null, locator, null, "original", "primary") { Ref = sourceRef },
            "Hiram born 1 June 1800.", new DraftTarget("@I1@", "enrich", null), facts, []);

    public static DraftFact CiteOnlyFact(string tag, string date, string? commentary = null) =>
        new("@I1@", tag, date, null, 2, null, null, null) { CiteOnly = true, Commentary = commentary };

    public static DraftResult DraftAgainstHeldCitations(DraftFinding finding) =>
        new ChangesetDrafter(new DocumentLookup()).Draft([finding]);

    public static JsonElement SingleOp(DraftResult result) =>
        JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement
            .GetProperty("items").EnumerateArray().SelectMany(i => i.GetProperty("ops").EnumerateArray()).Single();

    public static GedRecord AppliedFact(DraftResult result, string tag)
    {
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(HeldCitationDocument), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].FirstChild(tag)!;
    }
}
