using GedCore.Ged70;

namespace GedCore.Tests;

/// <summary>
/// GEDCOM 7's reserved @VOID@ pointer means "no record exists in this
/// document". It must never resolve
/// to a real record, and tooling must not create a record named @VOID@.
/// Covers Apply-layer validation and raw round-trip stability of a file
/// containing @VOID@ pointers.
/// </summary>
public class VoidPointerTests : ApplyTestBase
{
    // -------------------------------------------------------------------
    // Apply validation
    // -------------------------------------------------------------------

    [Fact]
    public void CreateOrUpdateVital_TargetingVoid_FailsValidation_DocumentUnmodified()
    {
        WriteBaseFile();
        byte[] before = ReadBytes();

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateVital", "record": "@VOID@", "fact": "DEAT",
                "date": "9 APR 2009",
                "citations": [ { "source": "@S00001@" } ] } ] } ] }
            """, dryRun: true);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@VOID@ is not an addressable record"));
        Assert.Equal(before, ReadBytes());
        Assert.Null(result.OutputBytes);
    }

    [Fact]
    public void CreateOrUpdateSpouse_SpouseIsVoid_FailsValidation()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I00001@",
                "spouse": "@VOID@", "family": "@F00099@" } ] } ] }
            """, dryRun: true);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@VOID@ is not an addressable record"));
    }

    [Fact]
    public void CreateOrUpdateCitation_VoidSourceWithoutCommentary_FailsValidation()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateCitation", "record": "@I00001@", "fact": "BIRT",
                "citations": [ { "source": "@VOID@" } ] } ] } ] }
            """, dryRun: true);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@VOID@ citation cites no source, so it needs \"commentary\""));
    }

    [Fact]
    public void CreateOrUpdateSource_XrefIsVoid_FailsValidation()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateSource", "xref": "@VOID@", "title": "Bogus" } ] } ] }
            """, dryRun: true);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@VOID@ is not an addressable record"));
    }

    // -------------------------------------------------------------------
    // Round-trip stability
    // -------------------------------------------------------------------

    [Fact]
    public void FileContainingVoidPointers_ReformatsByteIdentically()
    {
        string text = string.Join("\r\n",
        [
            "0 HEAD",
            "1 GEDC",
            "2 VERS 7.0",
            "0 @F1@ FAM",
            "1 HUSB @VOID@",
            "1 CHIL @VOID@",
            "1 CHIL @I1@",
            "0 @I1@ INDI",
            "1 NAME Kid /Test/",
            "1 SNOTE @VOID@",
            "0 TRLR",
        ]) + "\r\n";

        var doc = Ged70Parser.Parse(text);

        var first = new MemoryStream();
        Ged70Formatter.Write(doc, first);

        var reparsed = Ged70Parser.Read(new MemoryStream(first.ToArray()));
        var second = new MemoryStream();
        Ged70Formatter.Write(reparsed, second);

        Assert.Equal(first.ToArray(), second.ToArray());
    }
}
