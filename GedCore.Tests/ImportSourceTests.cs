using System.Text;
using GedCore.Import;
using GedCore.Validate;

namespace GedCore.Tests;

public class ImportSourceTests
{
    [Fact]
    public void AGedcom55Tree_IsUpgraded_AndEachEmbeddedObjectBecomesARecordWithAMimeTypeAndMedium()
    {
        const string ged55 = """
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            2 FORM LINEAGE-LINKED
            1 CHAR UTF-8
            0 @P1@ INDI
            1 NAME Ezra /Quill/
            1 OBJE
            2 FILE photos/ezra.jpg
            3 FORM jpg
            4 MEDI photo
            2 TITL Ezra at the mill
            0 @P2@ INDI
            1 NAME Ruth /Quill/
            1 OBJE
            2 FORM pdf
            2 FILE letters/ruth.pdf
            0 TRLR
            """;

        using var source = ImportSource.Read(new MemoryStream(Encoding.UTF8.GetBytes(ged55)), new NoImportMedia());

        var document = source.Document;
        Assert.Equal("7.0", document.Version);
        var ezra = document.ByXref[document.ByXref["@P1@"].FirstChild("OBJE")!.Value];
        var form = ezra.FirstChild("FILE")!.FirstChild("FORM")!;
        Assert.Equal(("image/jpeg", "PHOTO"), (form.Value, form.FirstChild("MEDI")!.Value));
        Assert.Equal("Ezra at the mill", ezra.FirstChild("TITL")!.Value);
        var ruth = document.ByXref[document.ByXref["@P2@"].FirstChild("OBJE")!.Value];
        Assert.Equal("application/pdf", ruth.FirstChild("FILE")!.FirstChild("FORM")!.Value);
        Assert.Null(ruth.FirstChild("FORM"));
        Assert.DoesNotContain(ConformanceChecker.Check(document), d => d.Severity == GedDiagnosticSeverity.Error);
    }
}
