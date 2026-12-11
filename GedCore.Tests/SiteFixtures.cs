using System.Text.RegularExpressions;
using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Synthetic GEDCOM documents shared by the tests of the static-site writers.</summary>
internal static class SiteFixtures
{
    // John has only a burial; Mary has both; Tom (childless) has only a burial; Ann has both.
    // Sue's husband Bob (childless, so shown inline) has only a burial.
    public const string BurialGed = """
        0 @I1@ INDI
        1 NAME John /Smith/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1810
        1 BURI
        2 DATE 8 FEB 1880
        2 PLAC Salem, Massachusetts
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Jones/
        1 SEX F
        1 BIRT
        2 DATE 2 FEB 1815
        1 DEAT
        2 DATE 5 MAR 1890
        1 BURI
        2 DATE 7 MAR 1890
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Tom /Smith/
        1 SEX M
        1 BIRT
        2 DATE 3 MAR 1840
        1 BURI
        2 DATE 9 APR 1911
        1 FAMC @F1@
        0 @I4@ INDI
        1 NAME Ann /Smith/
        1 SEX F
        1 BIRT
        2 DATE 4 APR 1842
        1 DEAT
        2 DATE 1 MAY 1930
        1 BURI
        2 DATE 3 MAY 1930
        1 FAMC @F1@
        0 @I5@ INDI
        1 NAME Sue /Smith/
        1 SEX F
        1 BIRT
        2 DATE 5 MAY 1845
        1 FAMC @F1@
        1 FAMS @F2@
        0 @I6@ INDI
        1 NAME Bob /Brown/
        1 SEX M
        1 BIRT
        2 DATE 6 JUN 1840
        1 BURI
        2 DATE 12 DEC 1900
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        1 CHIL @I4@
        1 CHIL @I5@
        0 @F2@ FAM
        1 HUSB @I6@
        1 WIFE @I5@
        """;

    // Henry+Alice and Henry+Betty (two child-producing marriages for Henry), with a daughter Clara by the second.
    public const string MultiMarriageGed = """
        0 @I1@ INDI
        1 NAME Henry /Brown/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1800
        1 DEAT
        2 DATE 1 JAN 1875
        1 FAMS @F1@
        1 FAMS @F2@
        0 @I2@ INDI
        1 NAME Alice /Green/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Betty /White/
        1 SEX F
        1 FAMS @F2@
        0 @I4@ INDI
        1 NAME ChildA /Brown/
        1 SEX M
        1 FAMC @F1@
        0 @I5@ INDI
        1 NAME Clara /Brown/
        1 SEX F
        1 FAMC @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I4@
        0 @F2@ FAM
        1 HUSB @I1@
        1 WIFE @I3@
        1 CHIL @I5@
        """;

    // Abraham and Sarah's son Thomas has his own page, as father of Robert by Mary.
    public const string ThreeGenerationGed = """
        0 @I1@ INDI
        1 NAME Abraham /Parent/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Sarah /Mother/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Thomas /Parent/
        1 SEX M
        1 FAMC @F1@
        1 FAMS @F2@
        0 @I4@ INDI
        1 NAME Mary /Jones/
        1 SEX F
        1 FAMS @F2@
        0 @I5@ INDI
        1 NAME Robert /Parent/
        1 SEX M
        1 FAMC @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        0 @F2@ FAM
        1 HUSB @I3@
        1 WIFE @I4@
        1 CHIL @I5@
        """;

    // One fact citing the same source on two pages.
    public const string RegisterGed = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @S1@ SOUR
        1 AUTH Parish Clerk
        1 TITL Parish Register
        0 @I1@ INDI
        1 NAME Cornelius /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1741
        2 SOUR @S1@
        3 PAGE p. 40
        2 SOUR @S1@
        3 PAGE p. 41
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Beatrice /Fenwick/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 MARR
        2 DATE 1770
        1 CHIL @I3@
        0 @I3@ INDI
        1 NAME Levi /Ashworth/
        1 SEX M
        1 FAMC @F1@
        """;

    // Citations carrying commentary: on a fact, on a fact citing no source, and on the family itself.
    public const string CommentaryGed = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @S1@ SOUR
        1 AUTH Parish Clerk
        1 TITL Parish Register
        0 @I1@ INDI
        1 NAME Cornelius /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1741
        2 SOUR @S1@
        3 PAGE p. 40
        3 NOTE The clerk wrote the year only.
        1 DEAT
        2 DATE 1809
        2 SOUR @VOID@
        3 NOTE His sons disagreed about the month.
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Beatrice /Fenwick/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        1 SOUR @S1@
        2 PAGE p. 52
        2 NOTE The banns name him Watkin.
        0 @I3@ INDI
        1 NAME Levi /Ashworth/
        1 SEX M
        1 FAMC @F1@
        0 TRLR
        """;

    // Nothing a source or citation says is markup: it is shown as written, never run.
    public const string MarkupGed = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @S1@ SOUR
        1 AUTH Clerk <img src=x onerror=alert(1)>
        1 TITL Register of <illegible> & Sons
        0 @I1@ INDI
        1 NAME Cornelius /Ashworth/
        2 NOTE Known as <script>alert(3)</script> the elder
        1 SEX M
        1 BIRT
        2 DATE 1741
        2 SOUR @S1@
        3 PAGE p. <40>
        3 DATA
        4 TEXT born <script>alert(2)</script> at home
        3 NOTE The clerk wrote <b>the year</b> only.
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Beatrice /Fenwick/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        0 @I3@ INDI
        1 NAME Levi /Ashworth/
        1 SEX M
        1 FAMC @F1@
        0 TRLR
        """;

    // A husband with a portrait (@M1@, marked MEDI _PORTRAIT) and a non-image OBJE (@M2@, which prints with his
    // biography); a wife with no media; one child so the family page actually gets written.
    public const string MediaGed = """
        0 @M1@ OBJE
        1 TITL Wedding & family portrait
        1 FILE husband.jpg
        2 FORM image/jpeg
        3 MEDI _PORTRAIT
        0 @M2@ OBJE
        1 TITL Last will
        1 FILE will.pdf
        2 FORM application/pdf
        0 @I1@ INDI
        1 NAME John /Smith/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1850
        1 OBJE @M1@
        1 OBJE @M2@
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Jane /Doe/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Mary /Smith/
        1 SEX F
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        """;

    /// <summary>The media document with extra lines after the husband's name, and a source record they may cite.</summary>
    public static string MediaGedWithHusbandLines(string lines) => MediaGedWithLinesAfter("1 NAME John /Smith/", lines);

    /// <summary>The media document with extra lines after the childless daughter's name, and a source record they may cite.</summary>
    public static string MediaGedWithChildLines(string lines) => MediaGedWithLinesAfter("1 NAME Mary /Smith/", lines);

    static string MediaGedWithLinesAfter(string nameLine, string lines) =>
        MediaGed.Replace(nameLine, nameLine + "\n" + lines)
        + "\n0 @S1@ SOUR\n1 TITL Family papers";

    // Ezra and Ruth have two children. Amos is childless, so has no page of his own; his wife Bea has her own card
    // on her father's page. Lydia's childless husband Silas appears only on her card, with his own childless second
    // marriage, to Kate. Ezra's second marriage, to Joan, is childless; Ruth's other marriage, to Hugh, has a child.
    public const string FactsGed = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @S1@ SOUR
        1 AUTH Town Clerk
        1 TITL Town Records
        1 NOTE Town Records, online at https://example.org.
        0 @I1@ INDI
        1 NAME Ezra /Vale/
        1 SEX M
        1 BIRT
        2 DATE 1801
        1 OCCU Miller
        2 DATE 1850
        2 PLAC Salem, Massachusetts
        2 SOUR @S1@
        3 PAGE p. 4
        3 DATA
        4 TEXT Ezra Vale, miller
        3 NOTE The clerk spelled it Vail.
        1 CENS
        2 DATE 1860
        1 RESI Mill Street
        2 DATE 1845
        1 DEAT
        2 DATE 1870
        2 PLAC Salem, Massachusetts
        2 CAUS Pneumonia
        2 AGE 68y
        1 FAMS @F1@
        1 FAMS @F2@
        0 @I2@ INDI
        1 NAME Ruth /Hale/
        1 SEX F
        1 WILL
        2 DATE 1879
        1 PROB
        2 DATE 1880
        1 FAMS @F1@
        1 FAMS @F4@
        0 @I3@ INDI
        1 NAME Amos /Vale/
        1 SEX M
        1 OCCU Millwright
        1 PROB
        2 DATE 1890
        1 FAMC @F1@
        1 FAMS @F6@
        0 @I4@ INDI
        1 NAME Lydia /Vale/
        1 SEX F
        1 FAMC @F1@
        1 FAMS @F3@
        0 @I5@ INDI
        1 NAME Silas /Penn/
        1 SEX M
        1 OCCU Peddler
        1 NOTE Silas sold tinware.
        1 DEAT
        2 DATE 1890
        2 CAUS Fever
        1 FAMS @F3@
        1 FAMS @F5@
        0 @I6@ INDI
        1 NAME Joan /Reed/
        1 SEX F
        1 BIRT
        2 DATE 1815
        1 NOTE Joan kept a shop.
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 ENGA
        2 DATE 1827
        1 MARR
        2 DATE 1828
        2 AGNC First Parish
        1 FACT Held the tavern licence
        2 TYPE Licence
        1 NOTE The couple kept the mill house.
        1 NOTE The family's pew was No. 12.
        2 SOUR @S1@
        3 PAGE p. 7
        1 CHIL @I3@
        1 CHIL @I4@
        0 @F2@ FAM
        1 HUSB @I1@
        1 WIFE @I6@
        1 ENGA
        2 DATE 1839
        1 MARR
        2 DATE 1840
        1 DIV
        2 DATE 1842
        1 NOTE They parted quickly.
        1 SOUR @S1@
        2 PAGE p. 9
        2 NOTE The clerk noted the separation.
        0 @F3@ FAM
        1 HUSB @I5@
        1 WIFE @I4@
        1 ENGA
        2 DATE 1854
        1 DIV
        2 DATE 1862
        1 NOTE They lived apart.
        0 @I7@ INDI
        1 NAME Hugh /Moss/
        1 SEX M
        1 FAMS @F4@
        0 @I8@ INDI
        1 NAME Pip /Moss/
        1 SEX M
        1 FAMC @F4@
        0 @I9@ INDI
        1 NAME Kate /Lowe/
        1 SEX F
        1 FAMS @F5@
        0 @I10@ INDI
        1 NAME Bea /Ward/
        1 SEX F
        1 BIRT
        2 DATE 1830
        1 OCCU Weaver
        1 FAMC @F7@
        1 FAMS @F6@
        0 @I11@ INDI
        1 NAME Old /Ward/
        1 SEX M
        1 FAMS @F7@
        0 @F4@ FAM
        1 HUSB @I7@
        1 WIFE @I2@
        1 CHIL @I8@
        0 @F5@ FAM
        1 HUSB @I5@
        1 WIFE @I9@
        1 MARR
        2 DATE 1865
        1 DIV
        2 DATE 1866
        1 NOTE Silas and Kate parted.
        0 @F6@ FAM
        1 HUSB @I3@
        1 WIFE @I10@
        1 MARR
        2 DATE 1860
        0 @F7@ FAM
        1 HUSB @I11@
        1 CHIL @I10@
        0 TRLR
        """;

    /// <summary>Every page of the site generated once from <see cref="FactsGed"/>.</summary>
    public static readonly Lazy<Dictionary<string, string>> FactsSite = new(() =>
        SiteTestSupport.Generate(SiteTestSupport.Build70(FactsGed)));

    /// <summary>Ezra Vale's family page.</summary>
    public static string FactsPage => FactsSite.Value["ValeEzra-1801-1870.html"];

    /// <summary>The facts page with its footnote markers removed, so assertions read as the text does.</summary>
    public static string FactsPageText => Regex.Replace(FactsPage, "<sup>.*?</sup>", "");

    public const string ExampleFamilyFile = "deAllenLtCmndrJosephJohn-2000-2022.html";

    /// <summary>The site generated once from the embedded GEDCOM 5.5 example: file name to content.</summary>
    public static readonly Lazy<Dictionary<string, string>> ExampleSite = new(() =>
    {
        const string template =
            "<html><head><title><insert title></title></head><body>" +
            "<div class=\"ad\">Advertisement</div><insert body><div class=\"ad\">Advertisement</div>" +
            "</body></html>";
        var doc = Ged55Parser.Read(new MemoryStream(ReadResource("Example-5.5.ged")));
        return SiteTestSupport.Generate(ModelBuilder.Build(doc), template);
    });

    static byte[] ReadResource(string fileName)
    {
        using var stream = typeof(SiteFixtures).Assembly
            .GetManifestResourceStream($"GedCore.Tests.TestData.{fileName}")
            ?? throw new InvalidOperationException(
                $"Embedded resource GedCore.Tests.TestData.{fileName} not found.");
        using var buf = new MemoryStream();
        stream.CopyTo(buf);
        return buf.ToArray();
    }
}
