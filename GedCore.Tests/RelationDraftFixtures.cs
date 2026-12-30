using System.Text;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;
using GedFire.Gen;
using GedFire.Mcp;

namespace GedCore.Tests;

/// <summary>Findings, relations and documents shared by the tests of the relationship ops a draft compiles.</summary>
internal static class RelationDraftFixtures
{
    // ---- new people and the families they join ----

    public static readonly DraftSource CensusSource = new("1850 Census", null, null, "p. 4, line 9", null, "original", "primary");

    public static DraftPerson Person(string xref, string name, string? sex = null) => new(xref, name, sex);

    public static DraftRelation Spouse(string person, string spouse, string family, int quay = 2) =>
        new(DraftRelation.Spouse, person, spouse, family, null, null, null, quay);

    public static DraftRelation Child(string family, string child, string? husb = null, string? wife = null, int quay = 2) =>
        new(DraftRelation.Child, "", child, family, null, husb, wife, quay);

    public static DraftRelation Parent(string person, string role, string parent, string? family = null, int quay = 2) =>
        new(DraftRelation.Parent, person, parent, family, role, null, null, quay);

    public static DraftFact RecordFact(string record, string tag, string? date, string? place, int quay = 2) =>
        new(record, tag, date, place, quay, null, null, null);

    public static DraftFinding PeopleFinding(
        IReadOnlyList<DraftPerson> people, IReadOnlyList<DraftRelation> relations, IReadOnlyList<DraftFact>? facts = null,
        string id = "F-1") =>
        new(id, CensusSource, "Hiram Test 40, Mary 35, Ann 8", new DraftTarget("@I1@", "new-spouse", null), facts ?? [])
        { People = people, Relations = relations };

    // ---- moving and unlinking a child ----

    /// <summary>The families @I4@ is a child of, as a document would list them.</summary>
    public sealed class FamilyLookup : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => null;

        public IReadOnlyList<string> FamiliesAsChild(string person) => person == "@I4@" ? ["@F1@"] : [];
        public Relative? Partner(string family, string tag) => (family, tag) switch
        {
            ("@F1@", "HUSB") => new Relative("@I1@", "George /Test/"),
            ("@F1@", "WIFE") => new Relative("@I2@", "Josephine /Other/"),
            _ => null,
        };

        public bool? IsChildOf(string child, string family) => (child, family) switch
        {
            ("@I4@", "@F1@") => true,
            ("@I4@", "@F2@") => false,
            _ => null,
        };
    }

    // George (@I1@) with Josephine (@I2@) in @F1@, which lists his son (@I4@); Helen (@I3@) is the son's real mother.
    public const string MoveDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME George /Test/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Josephine /Other/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Helen /Isham/
        1 SEX F
        0 @I4@ INDI
        1 NAME George /Test/
        1 SEX M
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I4@
        0 TRLR
        """;

    static readonly DraftSource MarriageRecord = new("Marriage record", null, null, "p. 2", null, "original", "primary");

    public static DraftFinding MoveFinding(params DraftRelation[] relations) =>
        new("F-1", MarriageRecord, "Son of George and Helen", new DraftTarget("@I4@", null, null), [])
        {
            Relations = relations,
            People = [],
        };

    public static DraftRelation Move(string to, string from, string? husb = "@I1@", string? wife = "@I3@") =>
        new(DraftRelation.Child, "", "@I4@", to, null, husb, wife, 2) { From = from };

    public static DraftRelation UnlinkChild(string family) =>
        new(DraftRelation.UnlinkChild, "", "@I4@", family, null, null, null, 0);

    public static DraftRelation UnlinkParent(string role, string? family = null) =>
        new(DraftRelation.UnlinkParent, "@I4@", "", family, role, null, null, 0);

    public static ApplyResult ApplyMove(DraftResult result) =>
        ChangesetApplier.Run(Encoding.UTF8.GetBytes(MoveDocument), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);

    public static string Applied(ApplyResult result) => Encoding.UTF8.GetString(result.OutputBytes!);

    // The lines of one level-0 record of a GEDCOM text.
    public static string Record(string ged, string xref) =>
        ged.Replace("\r\n", "\n").Split("\n0 ").Single(r => r.StartsWith(xref + " ") || r.StartsWith("0 " + xref + " "));

    // ---- a family the tree holds, drafted against through the document model ----

    public const string PryceDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Walter /Pryce/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Edith /Pryce/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Owen /Pryce/
        1 SEX M
        1 FAMC @F1@
        0 @I4@ INDI
        1 NAME Ruth /Pryce/
        1 SEX F
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        0 TRLR
        """;

    public static readonly DraftSource PryceCensus = new("1950 Census", null, null, "ED 12-4, sheet 7", null, "original", "primary");

    public static ChangesetDrafter PryceDrafter() => new(new ModelDraftLookup(ModelBuilder.Build(Ged70Parser.Parse(PryceDocument))));

    public static DraftFinding PryceFinding(string id, DraftRelation relation, DraftSource? source = null) =>
        new(id, source ?? PryceCensus, "Walter Pryce 52, Edith 30, Owen 12", new DraftTarget("@I1@", "family", null), [])
        { Relations = [relation] };

    public static DraftRelation PryceSpouse(int quay = 2) => new(DraftRelation.Spouse, "@I1@", "@I2@", "@F1@", null, null, null, quay);

    public static DraftRelation PryceChild(string child = "@I3@", int quay = 2) => new(DraftRelation.Child, "", child, "@F1@", null, null, null, quay);

    public static GedRecord AppliedPryceFamily(DraftResult result)
    {
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(PryceDocument), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@F1@"];
    }

    // ---- a new relative the tree person may already have ----

    /// <summary>Abel (@I1@) is a child of @F1@, whose husband is Nathaniel (@I2@).</summary>
    public sealed class RelativeLookup : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => xref switch { "@I1@" => "Abel /Morrill/", "@I2@" => "Nathaniel /Morrill/", _ => null };
        public Relative? Person(string xref) => PersonName(xref) is { } name ? new Relative(xref, name) : null;
        public IReadOnlyList<string> FamiliesAsChild(string person) => person == "@I1@" ? ["@F1@"] : [];
        public Relative? Partner(string family, string tag) => family == "@F1@" && tag == "HUSB" ? Person("@I2@") : null;
    }

    public static DraftFinding NewFatherFinding(string fatherName, params string[] notDuplicateOf) =>
        new("F-1", new DraftSource("County Register", null, null, "Entry 41", null, "original", "primary"), "son of Seth",
            new DraftTarget("@I1@", "new-parent", null), [])
        {
            People = [new DraftPerson("@NewI1@", fatherName, "M")],
            Relations = [new DraftRelation(DraftRelation.Parent, "@I1@", "@NewI1@", null, "father", null, null, 2) { NotDuplicateOf = notDuplicateOf }],
        };
}
