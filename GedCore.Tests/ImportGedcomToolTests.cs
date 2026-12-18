using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GedCore.Ged70;
using GedCore.Matching;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public sealed class ImportGedcomToolTests : IDisposable
{
    // John is the seed person of a new master; Hannah and Walter are new to it.
    const string Family = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @P1@ INDI
        1 NAME John /Ashby/
        1 SEX M
        1 BIRT
        2 DATE 12 MAR 1850
        2 PLAC Millbrook, Essex, Vermont
        2 SOUR @S1@
        3 PAGE p. 4
        1 FAMS @F1@
        1 OBJE @O1@
        0 @P2@ INDI
        1 NAME Hannah /Pell/
        1 SEX F
        1 BIRT
        2 DATE 1852
        1 FAMS @F1@
        0 @P3@ INDI
        1 NAME Walter /Ashby/
        1 SEX M
        1 BIRT
        2 DATE 1875
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @P1@
        1 WIFE @P2@
        1 CHIL @P3@
        1 MARR
        2 DATE 1873
        0 @S1@ SOUR
        1 TITL Millbrook Town Records
        0 @O1@ OBJE
        1 FILE photos/john.jpg
        2 FORM image/jpeg
        1 TITL John Ashby portrait
        0 TRLR
        """;

    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-import-tests-").FullName;
    readonly string _master;
    readonly string _sources;

    public ImportGedcomToolTests()
    {
        _master = Path.Combine(_dir, "project", "master.ged");
        _sources = Path.Combine(_dir, "project", "downloads");
        Directory.CreateDirectory(Path.GetDirectoryName(_master)!);
        Directory.CreateDirectory(_sources);
        Ged70Formatter.WriteFile(Ged70DocumentFactory.CreateSeeded("John /Ashby/", "@I00001@", "M"), _master);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    string MediaFolder => Path.Combine(Path.GetDirectoryName(_master)!, "media");

    string WriteGedzip(string ged, params (string Path, string Content)[] media)
    {
        string path = Path.Combine(_sources, "tree.gdz");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in media.Prepend(("gedcom.ged", ged.ReplaceLineEndings("\n") + "\n")))
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(content);
        }
        return path;
    }

    void WriteMaster(string ged) => File.WriteAllText(_master, ged.ReplaceLineEndings("\n") + "\n");

    async Task<JsonElement> Call(string source, bool dryRun = false, bool readOnly = false, bool expectError = false)
    {
        var tool = new ImportGedcomTool(_master, Path.GetDirectoryName(_master)!, new ToolGate(), readOnly, NicknameDirectory.LoadEmbedded());
        var result = await tool.HandleAsync(new ImportGedcomArguments(
            JsonSerializer.SerializeToElement(source), dryRun ? JsonSerializer.SerializeToElement(true) : default), CancellationToken.None);
        Assert.Equal(expectError, result.IsError == true);
        return expectError ? JsonSerializer.SerializeToElement(((TextContentBlock)result.Content[0]).Text) : result.StructuredContent!.Value;
    }

    static int Count(JsonElement result, string name) => result.GetProperty("counts").GetProperty(name).GetInt32();

    static string Sha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task AGedzipIntoASeededMaster_MatchesTheSeed_AddsTheOthers_AndCopiesThePhotoIntoMedia()
    {
        var result = await Call(WriteGedzip(Family, ("photos/john.jpg", "jpeg-bytes")));

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.True(result.GetProperty("written").GetBoolean());
        Assert.Equal((1, 2, 1), (Count(result, "matchedPeople"), Count(result, "newPeople"), Count(result, "filesCopied")));
        Assert.Equal("@I00001@", result.GetProperty("report").GetProperty("matchedPeople")[0].GetProperty("master").GetString());
        Assert.Equal("jpeg-bytes", File.ReadAllText(Path.Combine(MediaFolder, "john-ashby-portrait.jpg")));

        var master = GedReader.ReadFile(_master);
        var obje = master.Records.Single(r => r.Tag == "OBJE");
        Assert.Equal("media/john-ashby-portrait.jpg", obje.FirstChild("FILE")!.Value);
        var john = master.ByXref["@I00001@"];
        Assert.Equal("12 MAR 1850", john.FirstChild("BIRT")!.FirstChild("DATE")!.Value);
        Assert.Contains(john.ChildrenByTag("OBJE"), o => o.Value == obje.Xref);
        var family = master.Records.Single(r => r.Tag == "FAM");
        Assert.Equal("@I00001@", family.FirstChild("HUSB")!.Value);
        Assert.Contains(john.ChildrenByTag("FAMS"), f => f.Value == family.Xref);
        Assert.Equal(3, master.Records.Count(r => r.Tag == "INDI"));
    }

    [Fact]
    public async Task TheSameImportAgain_MatchesEveryone_AndLeavesTheMasterByteIdentical()
    {
        string source = WriteGedzip(Family, ("photos/john.jpg", "jpeg-bytes"));
        await Call(source);
        string before = Sha256(_master);

        var again = await Call(source);

        Assert.True(again.GetProperty("success").GetBoolean(), again.ToString());
        Assert.False(again.GetProperty("written").GetBoolean());
        Assert.Equal((3, 0, 0), (Count(again, "matchedPeople"), Count(again, "newPeople"), Count(again, "ambiguousPeople")));
        Assert.Equal((1, 0), (Count(again, "matchedFamilies"), Count(again, "filesCopied")));
        Assert.Equal(before, Sha256(_master));
        Assert.Single(Directory.GetFiles(MediaFolder));
    }

    [Fact]
    public async Task APersonTwoMasterPeopleFit_IsAmbiguous_AndOnlyWhatHangsOnThemIsLeftOut()
    {
        WriteMaster("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John /Ashby/
            1 SEX M
            0 @I2@ INDI
            1 NAME Hannah /Pell/
            1 SEX F
            1 BIRT
            2 DATE 1852
            0 @I3@ INDI
            1 NAME Hannah /Pell/
            1 SEX F
            1 BIRT
            2 DATE 1852
            0 TRLR
            """);

        var result = await Call(WriteGedzip(Family, ("photos/john.jpg", "jpeg-bytes")));

        Assert.True(result.GetProperty("written").GetBoolean(), result.ToString());
        Assert.Equal((1, 1, 1), (Count(result, "ambiguousPeople"), Count(result, "heldPeople"), Count(result, "matchedPeople")));
        var ambiguous = result.GetProperty("report").GetProperty("ambiguousPeople")[0];
        Assert.Equal("@P2@", ambiguous.GetProperty("source").GetString());
        Assert.Equal(2, ambiguous.GetProperty("candidates").GetArrayLength());

        var master = GedReader.ReadFile(_master);
        Assert.NotNull(master.ByXref["@I1@"].FirstChild("BIRT"));
        Assert.DoesNotContain(master.Records, r => r.Tag == "FAM");
        Assert.Equal(3, master.Records.Count(r => r.Tag == "INDI"));
        Assert.Null(master.ByXref["@I2@"].FirstChild("FAMS"));
    }

    [Fact]
    public async Task ASourceBirthDateThatDiffers_LeavesTheMastersDate_AndReportsBoth()
    {
        WriteMaster("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John /Ashby/
            1 SEX M
            1 BIRT
            2 DATE 12 MAR 1851
            0 TRLR
            """);

        var result = await Call(WriteGedzip(Family, ("photos/john.jpg", "jpeg-bytes")));

        var conflict = result.GetProperty("report").GetProperty("conflicts")[0];
        Assert.Equal(("@I1@", "BIRT"), (conflict.GetProperty("record").GetString(), conflict.GetProperty("fact").GetString()));
        Assert.Equal("12 MAR 1851", conflict.GetProperty("master").GetProperty("value").GetString());
        Assert.Equal("12 MAR 1850, Millbrook, Essex, Vermont", conflict.GetProperty("source").GetProperty("value").GetString());
        Assert.Equal("Millbrook Town Records (p. 4)", conflict.GetProperty("source").GetProperty("citations")[0].GetString());
        Assert.Equal(1, Count(result, "conflictingPeople"));
        var birth = Assert.Single(GedReader.ReadFile(_master).ByXref["@I1@"].ChildrenByTag("BIRT"));
        Assert.Equal("12 MAR 1851", birth.FirstChild("DATE")!.Value);
    }

    [Fact]
    public async Task UnderReadOnly_ARealRunIsRefused_AndADryRunReportsTheCountsARealRunHas()
    {
        string source = WriteGedzip(Family, ("photos/john.jpg", "jpeg-bytes"));
        string before = Sha256(_master);

        string refusal = (await Call(source, readOnly: true, expectError: true)).GetString()!;
        var preview = await Call(source, dryRun: true, readOnly: true);

        Assert.Contains("--read-only", refusal);
        Assert.False(preview.GetProperty("written").GetBoolean());
        Assert.Equal(before, Sha256(_master));
        Assert.False(Directory.Exists(MediaFolder));
        var real = await Call(source);
        Assert.Equal(real.GetProperty("counts").ToString(), preview.GetProperty("counts").ToString());
    }

    [Fact]
    public async Task APlainGedcom_ReadsItsMediaFromItsOwnFolder_AndLeavesThatFolderAsItWas()
    {
        string folder = Path.Combine(_sources, "export");
        Directory.CreateDirectory(Path.Combine(folder, "photos"));
        File.WriteAllText(Path.Combine(folder, "photos", "john.jpg"), "jpeg-bytes");
        string source = Path.Combine(folder, "tree.ged");
        File.WriteAllText(source, Family.ReplaceLineEndings("\n") + "\n");
        var held = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order().ToList();

        var result = await Call(source);

        Assert.Equal(1, Count(result, "filesCopied"));
        Assert.Equal(held, Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order().ToList());
    }

    [Fact]
    public async Task ADifferentFileHoldingTheName_GetsTheNextName()
    {
        Directory.CreateDirectory(MediaFolder);
        File.WriteAllText(Path.Combine(MediaFolder, "john-ashby-portrait.jpg"), "other-bytes");

        await Call(WriteGedzip(Family, ("photos/john.jpg", "jpeg-bytes")));

        Assert.Equal("other-bytes", File.ReadAllText(Path.Combine(MediaFolder, "john-ashby-portrait.jpg")));
        Assert.Equal("jpeg-bytes", File.ReadAllText(Path.Combine(MediaFolder, "john-ashby-portrait-2.jpg")));
    }

    [Fact]
    public async Task ASourceWithAConformanceError_FailsAtOnce_AndTouchesNothing()
    {
        string before = Sha256(_master);

        var result = await Call(WriteGedzip(Family.Replace("1 FAMC @F1@", "1 FAMC @F9@"), ("photos/john.jpg", "jpeg-bytes")));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("counts").ValueKind);
        Assert.Contains(result.GetProperty("sourceDiagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "GED004");
        Assert.Contains("GED004", result.GetProperty("errors")[0].GetString());
        Assert.Equal(before, Sha256(_master));
        Assert.False(Directory.Exists(MediaFolder));
    }

    [Fact]
    public async Task ASourceWithOnlyWarnings_Imports_AndListsThem()
    {
        var result = await Call(WriteGedzip(Family.Replace("1 SEX F", "1 SEX F\n1 _COLOR blue"), ("photos/john.jpg", "jpeg-bytes")));

        Assert.True(result.GetProperty("written").GetBoolean(), result.ToString());
        Assert.Contains(result.GetProperty("sourceDiagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "GED010");
    }

    [Fact]
    public async Task ASourceOutsideTheGedcomsFolder_IsRefused_SayingToCopyItThere()
    {
        string outside = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "elsewhere")).FullName, "tree.ged");
        File.WriteAllText(outside, Family);

        string refusal = (await Call(outside, expectError: true)).GetString()!;

        Assert.StartsWith("sourcePath", refusal);
        Assert.Contains("is outside", refusal);
        Assert.Contains("Copy the file to import into", refusal);
    }
}
