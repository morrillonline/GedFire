namespace GedCore.Tests;

public class FtmCitationTextTests
{
    [Fact]
    public void ParsePropertyList_NoPipes_ReturnsTextUnchanged()
    {
        string result = FtmCitationText.ParsePropertyList("some text",
            out bool inl, out bool noCit, out string sc);
        Assert.Equal("some text", result);
        Assert.False(inl);
        Assert.False(noCit);
        Assert.Equal("", sc);
    }

    [Fact]
    public void ParsePropertyList_Empty_ReturnsEmpty()
        => Assert.Equal("", FtmCitationText.ParsePropertyList("", out _, out _, out _));

    [Fact]
    public void ParsePropertyList_InlineTrue_SetsFlag()
    {
        string result = FtmCitationText.ParsePropertyList("INLINE:TRUE|note text",
            out bool inl, out _, out _);
        Assert.True(inl);
        Assert.Equal("note text", result);
    }

    [Fact]
    public void ParsePropertyList_NoCitationTrue_SetsFlag()
    {
        string result = FtmCitationText.ParsePropertyList("NOCITATION:TRUE|note",
            out _, out bool noCit, out _);
        Assert.True(noCit);
        Assert.Equal("note", result);
    }

    [Fact]
    public void ParsePropertyList_ShortCitation_Extracted()
    {
        string result = FtmCitationText.ParsePropertyList("SHORTCITATION:Short Cite|note",
            out _, out _, out string sc);
        Assert.Equal("Short Cite", sc);
        Assert.Equal("note", result);
    }

    [Fact]
    public void ParsePropertyList_MultipleProperties_AllExtracted()
    {
        string result = FtmCitationText.ParsePropertyList(
            "INLINE:TRUE|SHORTCITATION:Short|NOCITATION:TRUE|final text",
            out bool inl, out bool noCit, out string sc);
        Assert.True(inl);
        Assert.True(noCit);
        Assert.Equal("Short", sc);
        Assert.Equal("final text", result);
    }

    [Fact]
    public void ParsePropertyList_UnrecognizedLeadingSegment_StopsParsing_AndPreservesText()
    {
        string result = FtmCitationText.ParsePropertyList("NOCOLON|note",
            out bool inl, out _, out _);
        Assert.Equal("NOCOLON|note", result);
        Assert.False(inl);
    }

    [Fact]
    public void ParsePropertyList_MidTextMarkers_AreInert_AndTextIsPreserved()
    {
        // FTM source NOTE shape: citation text first, marker line after.
        // The citation text must survive — the 2010 regression was greedy
        // stripping that reduced these notes to "." fragments.
        string text = "Smith, A Book (Boston: Press, 1900), Source Medium: Book\n" +
                      "SHORTCITATION: Smith|\n.";
        string result = FtmCitationText.ParsePropertyList(text,
            out bool inl, out bool noCit, out string sc);
        Assert.Equal(text, result);
        Assert.False(inl);
        Assert.False(noCit);
        Assert.Equal("", sc);
    }

    [Fact]
    public void ParsePropertyList_KeysAreCaseInsensitive()
    {
        FtmCitationText.ParsePropertyList("inline:true|note", out bool inl, out _, out _);
        Assert.True(inl);
    }

    [Fact]
    public void ParseSourceNote_CitationLine_WithShortCitationDirective_KeepsCitation()
    {
        string result = FtmCitationText.ParseSourceNote(
            "[Anonymous], Vital Records of Roxbury (Salem: Essex Institute, 1925), Source Medium: Book\n" +
            "SHORTCITATION: Roxbury VR (published)|\n.",
            out bool noCit, out string sc);
        Assert.Equal(
            "[Anonymous], Vital Records of Roxbury (Salem: Essex Institute, 1925), Source Medium: Book",
            result);
        Assert.False(noCit);
        Assert.Equal("Roxbury VR (published)", sc);
    }

    [Fact]
    public void ParseSourceNote_NoCitationDirective_IsHonored_ButInlineIsInert()
    {
        // The "Personal note" pseudo-source @S00257@ — its INLINE marker must
        // stay inert so its 2,261 citations keep rendering as footnotes.
        string result = FtmCitationText.ParseSourceNote(
            "Personal note, Source Medium: Book\nINLINE: true | NOCITATION: true|\n.",
            out bool noCit, out string sc);
        Assert.Equal("Personal note, Source Medium: Book", result);
        Assert.True(noCit);
        Assert.Equal("", sc);
    }

    [Fact]
    public void ParseSourceNote_TerminatorLine_IsDropped()
    {
        string result = FtmCitationText.ParseSourceNote(
            "A citation, Source Medium: Newspaper\n.",
            out _, out _);
        Assert.Equal("A citation, Source Medium: Newspaper", result);
    }

    [Fact]
    public void ParseSourceNote_ProseLine_EndingWithPipe_IsNotADirective()
    {
        // @S00163@ shape: a comment line that happens to end with "|".
        string result = FtmCitationText.ParseSourceNote(
            "Merrill, History of Amesbury (1880), Source Medium: Book\n" +
            "Contains numerous references to Abraham Example.|\n.",
            out bool noCit, out _);
        Assert.Equal(
            "Merrill, History of Amesbury (1880), Source Medium: Book\n" +
            "Contains numerous references to Abraham Example.|",
            result);
        Assert.False(noCit);
    }

    [Fact]
    public void ParseSourceNote_LeadingMarkers_AreStripped_FromFirstLine()
    {
        string result = FtmCitationText.ParseSourceNote(
            "NOCITATION:TRUE|actual note text",
            out bool noCit, out _);
        Assert.Equal("actual note text", result);
        Assert.True(noCit);
    }
}
