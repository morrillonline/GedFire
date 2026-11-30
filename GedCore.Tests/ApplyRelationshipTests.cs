using System.Text;
using GedCore.Apply;
using GedCore.Ged70;
using GedCore.Validate;

namespace GedCore.Tests;

/// <summary>
/// Per-op tests for the relationship nouns (Spouse, Child, Parent): family
/// resolution, inline-person materialization, partner replacement with
/// back-link cleanup, FAM-level provenance, and empty-family deletion.
/// </summary>
public class ApplyRelationshipTests : ApplyTestBase
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Spouse_UsesOnlyPrecedingSexCorrections(bool correctionFirst)
  {
    const string document = """
      0 HEAD
      1 GEDC
      2 VERS 7.0
      0 @I1@ INDI
      1 NAME Hiram /Test/
      1 SEX F
      0 @I2@ INDI
      1 NAME Mary /Test/
      1 SEX F
      0 TRLR
      """;
    const string correction = """
      { "op": "createOrUpdateVital", "record": "@I1@", "fact": "SEX", "value": "M" }
      """;
    const string spouse = """
      { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@I2@", "family": "@NewF1@" }
      """;
    var ops = correctionFirst ? $"{correction},{spouse}" : $"{spouse},{correction}";
    var changeset = Changeset.Parse($$"""
      { "items": [{ "item": 1, "ops": [{{ops}}] }] }
      """);

    var result = ChangesetApplier.Run(Encoding.UTF8.GetBytes(document), changeset, [1], dryRun: false);

    Assert.True(result.Success, string.Join("; ", result.Errors));

    var applied = Ged70Parser.Read(new MemoryStream(result.OutputBytes!));
    Assert.Equal("M", applied.ByXref["@I1@"].FirstChild("SEX")!.Value);
    var family = applied.ByXref[result.MintedXrefs["@NewF1@"]];
    Assert.Equal(correctionFirst ? "@I1@" : "@I2@", family.FirstChild("HUSB")!.Value);
    Assert.Equal(correctionFirst ? "@I2@" : "@I1@", family.FirstChild("WIFE")!.Value);
  }

    // -------------------------------------------------------------------------
    // Spouse
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("M", false, "2015")]
    [InlineData("F", false, "2015")]
    [InlineData("M", true, "2015")]
    [InlineData("F", true, "2015")]
    [InlineData("M", false, "1850")]
    [InlineData("F", false, "1850")]
    [InlineData("M", true, "1850")]
    [InlineData("F", true, "1850")]
    public void Spouse_SameSexPartners_PreserveSexAndReciprocalLinks(string sex, bool inlineSpouse, string year)
    {
      var document = $$"""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Alex /Test/
        1 SEX {{sex}}
        0 @I2@ INDI
        1 NAME Robin /Example/
        1 SEX {{sex}}
        0 @S1@ SOUR
        1 TITL Synthetic marriage register
        0 TRLR
        """;
      var people = inlineSpouse
        ? $$""", "people": [{ "xref": "@NewI1@", "name": "Casey /Synthetic/", "sex": "{{sex}}" }]"""
        : "";
      var spouse = inlineSpouse ? "\"@NewI1@\"" : "\"@I2@\"";
      var changeset = Changeset.Parse($$"""
        { "items": [{ "item": 1{{people}}, "ops": [
          { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": {{spouse}},
                "family": "@NewF1@", "marriage": { "date": "{{year}}",
                  "citations": [{ "source": "@S1@", "page": "entry 1" }] } }
        ] }] }
        """);

      byte[] original = Encoding.UTF8.GetBytes(document);
      var preview = ChangesetApplier.Run(original, changeset, [1], dryRun: true);
      Assert.True(preview.Success, string.Join("; ", preview.Errors));
      Assert.Contains(preview.NewDiagnostics, diag => diag.Code == "GEN403"
        && diag.Severity == GedDiagnosticSeverity.Warning);

      var result = ChangesetApplier.Run(original, changeset, [1], dryRun: false);

      Assert.True(result.Success, string.Join("; ", result.Errors));
      var warning = Assert.Single(result.NewDiagnostics, diag => diag.Code == "GEN403");
      Assert.Equal(GedDiagnosticSeverity.Warning, warning.Severity);
      Assert.Equal(year == "1850", warning.Message.Contains("predates the first national legalization"));
      var applied = Ged70Parser.Read(new MemoryStream(result.OutputBytes!));
      string spouseXref = inlineSpouse ? result.MintedXrefs["@NewI1@"] : "@I2@";
      string familyXref = result.MintedXrefs["@NewF1@"];
      var family = applied.ByXref[familyXref];
      var marriage = family.FirstChild("MARR")!;
      Assert.Equal(year, marriage.FirstChild("DATE")!.Value);
      Assert.Equal("@S1@", marriage.FirstChild("SOUR")!.Value);
      Assert.Equal(new[] { "@I1@", spouseXref }.Order(),
        family.Children.Where(child => child.Tag is "HUSB" or "WIFE").Select(child => child.Value).Order());
      foreach (string partnerXref in new[] { "@I1@", spouseXref })
      {
        var partner = applied.ByXref[partnerXref];
        Assert.Equal(sex, partner.FirstChild("SEX")!.Value);
        Assert.Equal(familyXref, partner.ChildrenByTag("FAMS").Single().Value);
      }
    }

    [Fact]
    public void Spouse_ExistingSharedFamily_AddsMarriageOnly()
    {
        WriteBaseFile();
        var changeset = ChangesetFixtures.Load("create-or-update-spouse");

        var result = RunExpectSuccess(changeset);

        Assert.Empty(result.Deltas);   // no records created — F00001 already links them
        var fam = ReadDoc().ByXref["@F00001@"];
        var marr = fam.FirstChild("MARR")!;
        Assert.Equal("12 JUN 1922", marr.FirstChild("DATE")!.Value);
        Assert.Equal("@S00001@", marr.FirstChild("SOUR")!.Value);

        var second = RunExpectSuccess(changeset);
        Assert.Contains(second.Log, l => l.Contains("no changes; file untouched"));
    }

    [Fact]
    public void Spouse_ReplacesDifferentSpouse_InNamedFamily_CleansOldFams()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I00002@", "spouse": "@I00004@",
                "family": "@F00001@" } ] } ] }
            """);

        var doc = ReadDoc();
        Assert.Equal("@I00004@", doc.ByXref["@F00001@"].FirstChild("WIFE")!.Value);
        // replaced wife loses her FAMS back-link; new wife gains one
        Assert.Empty(doc.ByXref["@I00003@"].ChildrenByTag("FAMS"));
        Assert.Contains("@F00001@", doc.ByXref["@I00004@"].ChildrenByTag("FAMS").Select(c => c.Value));
        Assert.Contains(result.Log, l => l.Contains("@I00003@ → @I00004@"));
    }

    [Fact]
    public void DeleteSpouse_RemovesLinkAndFamsBackLink_FamilySurvivesWithOthers()
    {
        WriteBaseFile();

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteSpouse", "person": "@I00002@", "spouse": "@I00003@" } ] } ] }
            """);

        var doc = ReadDoc();
        var fam = doc.ByXref["@F00001@"];                 // survives: HUSB + CHIL remain
        Assert.Null(fam.FirstChild("WIFE"));
        Assert.Equal("@I00002@", fam.FirstChild("HUSB")!.Value);
        Assert.Empty(doc.ByXref["@I00003@"].ChildrenByTag("FAMS"));
    }

    [Fact]
    public void DeleteSpouse_EmptiedFamily_IsDeleted_WithNegativeDelta()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteSpouse", "person": "@I00001@", "spouse": "@I00004@",
                "family": "@F00003@" },
              { "op": "deleteSpouse", "person": "@I00004@", "spouse": "@I00001@",
                "family": "@F00003@" } ] } ] }
            """);

        Assert.Equal(-1, result.Deltas["FAM"]);
        var doc = ReadDoc();
        Assert.False(doc.ByXref.ContainsKey("@F00003@"));
        // both ex-partners keep only their @F00002@ FAMS
        Assert.Equal(["@F00002@"], doc.ByXref["@I00001@"].ChildrenByTag("FAMS").Select(c => c.Value));
        Assert.Equal(["@F00002@"], doc.ByXref["@I00004@"].ChildrenByTag("FAMS").Select(c => c.Value));
    }

    // -------------------------------------------------------------------------
    // Child
    // -------------------------------------------------------------------------

    [Fact]
    public void Child_InlinePerson_AddedToExistingFamily_WithFamLevelCitation()
    {
        WriteBaseFile();
        const string json = """
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Junior /Test/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "1951",
                                        "citations": [{ "source": "@S00001@", "page": "p. 5",
                                                      "dataText": "son, born 1951", "quay": 3 }] } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@F00002@",
                "child": "@NewI1@",
                "familyCitations": [{ "source": "@S00001@", "page": "p. 5",
                              "dataText": "surviving children include Junior", "quay": 3 }] } ] } ] }
            """;

        var result = RunExpectSuccess(json);

        Assert.Equal(1, result.Deltas["INDI"]);
        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00002@"];
        Assert.Equal("@I00005@", fam.ChildrenByTag("CHIL").Single().Value);
        Assert.Equal("@S00001@", fam.FirstChild("SOUR")!.Value);   // FAM-level provenance
        var junior = doc.ByXref["@I00005@"];
        Assert.Equal("@F00002@", junior.ChildrenByTag("FAMC").Single().Value);
        Assert.Equal("1951", junior.FirstChild("BIRT")!.FirstChild("DATE")!.Value);
        Assert.NotNull(junior.FirstChild("UID"));

        // The inline BIRT fact and its citation are itemized in the log, the
        // same shape a standalone createOrUpdateVital would produce -- a
        // reviewer must be able to confirm the citation was parsed and
        // written from the log alone, not just the top-level "created
        // person" line.
        Assert.Contains(result.Log,
            l => l == "createOrUpdateVital BIRT on @I00005@: created; cited @S00001@");
    }

    [Fact]
    public void Child_InlinePerson_AllowsUncitedVital()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Junior /Test/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "1951" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@F00002@",
                "child": "@NewI1@",
                "familyCitations": [{ "source": "@S00001@", "page": "p. 5",
                              "dataText": "surviving children include Junior", "quay": 3 }] } ] } ] }
            """);

        // No citation on the inline fact itself -- the itemized line omits
        // "; cited ..." rather than claiming one that isn't there.
        Assert.Contains(result.Log, l => l == "createOrUpdateVital BIRT on @I00005@: created");

        var birth = ReadDoc().ByXref["@I00005@"].FirstChild("BIRT")!;
        Assert.Equal("1951", birth.FirstChild("DATE")!.Value);
        Assert.Null(birth.FirstChild("SOUR"));
    }

    [Fact]
    public void Child_NewFamilyXref_CreatesFamilyWithSeedPartners()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Kid /Test/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@NewF1@",
                "husb": "@I00002@", "wife": "@I00004@",
                "child": "@NewI1@" } ] } ] }
            """);

        Assert.Equal(1, result.Deltas["INDI"]);
        Assert.Equal(1, result.Deltas["FAM"]);
        Assert.Equal("@F00004@", result.MintedXrefs["@NewF1@"]);
        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00004@"];
        Assert.Equal("@I00002@", fam.FirstChild("HUSB")!.Value);
        Assert.Equal("@I00004@", fam.FirstChild("WIFE")!.Value);
        Assert.Equal("@I00005@", fam.ChildrenByTag("CHIL").Single().Value);
        Assert.NotNull(fam.FirstChild("UID"));
        Assert.Contains("@F00004@", doc.ByXref["@I00002@"].ChildrenByTag("FAMS").Select(c => c.Value));
        Assert.Contains("@F00004@", doc.ByXref["@I00004@"].ChildrenByTag("FAMS").Select(c => c.Value));
        Assert.Equal("@F00004@", doc.ByXref["@I00005@"].ChildrenByTag("FAMC").Single().Value);
    }

    [Fact]
    public void DeleteChild_RemovesChilAndFamcBackLink()
    {
        WriteBaseFile();

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteChild", "family": "@F00001@", "child": "@I00001@" } ] } ] }
            """);

        var doc = ReadDoc();
        Assert.Empty(doc.ByXref["@F00001@"].ChildrenByTag("CHIL"));
        Assert.Empty(doc.ByXref["@I00001@"].ChildrenByTag("FAMC"));
        Assert.True(doc.ByXref.ContainsKey("@F00001@"));   // partners remain
    }

    // -------------------------------------------------------------------------
    // Parent
    // -------------------------------------------------------------------------

    [Fact]
    public void Parent_SameParent_IsNoOp()
    {
        byte[] original = WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateParent", "person": "@I00001@", "role": "father",
                "parent": "@I00002@" } ] } ] }
            """);

        Assert.Contains(result.Log, l => l.Contains("no changes; file untouched"));
        Assert.Equal(original, ReadBytes());
    }

    [Fact]
    public void Parent_ReplacesDifferentFather_CleansOldFams()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Newman /Test/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00001@", "role": "father",
                "parent": "@NewI1@",
                "notDuplicateOf": ["@I00002@"],
                "familyCitations": [{ "source": "@S00001@", "page": "p. 7",
                              "dataText": "son of Newman Test", "quay": 2 }] } ] } ] }
            """);

        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00001@"];
        Assert.Equal("@I00005@", fam.FirstChild("HUSB")!.Value);
        Assert.Equal("@S00001@", fam.FirstChild("SOUR")!.Value);   // FAM-level provenance
        Assert.Empty(doc.ByXref["@I00002@"].ChildrenByTag("FAMS"));            // replaced father
        Assert.Contains("@F00001@", doc.ByXref["@I00005@"].ChildrenByTag("FAMS").Select(c => c.Value));
        Assert.Contains(result.Log, l => l.Contains("@I00002@ → @I00005@"));
    }

    [Fact]
    public void Parent_NewFatherForAPersonWhoHasOne_IsRefusedUnlessAcknowledged()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Newman /Test/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00001@", "role": "father",
                "parent": "@NewI1@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("already has the father Harvey Test (@I00002@)"));
    }

    [Fact]
    public void Parent_NoParentFamily_CreatesOne_WithPersonAsChild()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Grandma /Test/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "mother",
                "parent": "@NewI1@",
                "family": "@NewF1@" } ] } ] }
            """);

        Assert.Equal(1, result.Deltas["INDI"]);
        Assert.Equal(1, result.Deltas["FAM"]);
        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        Assert.Equal("@F00004@", result.MintedXrefs["@NewF1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00004@"];
        Assert.Equal("@I00005@", fam.FirstChild("WIFE")!.Value);
        Assert.Equal("@I00004@", fam.ChildrenByTag("CHIL").Single().Value);
        Assert.Equal("@F00004@", doc.ByXref["@I00004@"].ChildrenByTag("FAMC").Single().Value);
        Assert.Contains("@F00004@", doc.ByXref["@I00005@"].ChildrenByTag("FAMS").Select(c => c.Value));
    }

    /// <summary>
    /// Two new parents on one person, expressed the ordinary way: two
    /// createOrUpdateParent ops naming the same brand-new family. The first
    /// op creates the family and eagerly writes its CHIL pointer back to the
    /// person; the second op's ownership check must recognize that CHIL
    /// pointer even though the person's own reciprocal FAMC pointer is still
    /// only queued (it isn't written until end-of-run back-link batching).
    /// </summary>
    [Fact]
    public void Parent_TwoParentOpsOnFreshlyCreatedFamily_BothSucceed()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Cornelius /Ashworth/", "sex": "M" }, { "xref": "@NewI2@", "name": "Beatrice /Fenwick/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "father",
                "parent": "@NewI1@",
                "family": "@NewF1@" },
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "mother",
                "parent": "@NewI2@",
                "family": "@NewF1@" } ] } ] }
            """);

        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        Assert.Equal("@I00006@", result.MintedXrefs["@NewI2@"]);
        Assert.Equal("@F00004@", result.MintedXrefs["@NewF1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00004@"];
        Assert.Equal("@I00005@", fam.FirstChild("HUSB")!.Value);
        Assert.Equal("@I00006@", fam.FirstChild("WIFE")!.Value);
        Assert.Equal("@I00004@", fam.ChildrenByTag("CHIL").Single().Value);
        // exactly one FAMC, not two — the end-of-run back-link dedup still
        // holds when both ops queue the same pending link
        Assert.Equal("@F00004@", doc.ByXref["@I00004@"].ChildrenByTag("FAMC").Single().Value);
        Assert.Equal(2, result.Deltas["INDI"]);
        Assert.Equal(1, result.Deltas["FAM"]);
    }

    /// <summary>
    /// Validation (and --dry-run) already passed this shape before the fix,
    /// via ResolutionContext.Planned tracking the same-run mint — confirm the
    /// apply-time fix didn't change that.
    /// </summary>
    [Fact]
    public void Parent_TwoParentOpsOnFreshlyCreatedFamily_DryRun_Succeeds()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Cornelius /Ashworth/", "sex": "M" }, { "xref": "@NewI2@", "name": "Beatrice /Fenwick/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "father",
                "parent": "@NewI1@",
                "family": "@NewF1@" },
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "mother",
                "parent": "@NewI2@",
                "family": "@NewF1@" } ] } ] }
            """, dryRun: true);

        Assert.True(result.Success);
        Assert.Empty(result.Errors);
    }

    /// <summary>
    /// Same shape as <see cref="Parent_TwoParentOpsOnFreshlyCreatedFamily_BothSucceed"/>
    /// but the two ops live in separate items, exercising ChangesetApplier's
    /// per-item state.BeginItem() boundary — the family's CHIL pointer (on
    /// state.Doc) must still be visible to the second item's op.
    /// </summary>
    [Fact]
    public void Parent_TwoParentOpsOnFreshlyCreatedFamily_AcrossItems_BothSucceed()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [
              { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Cornelius /Ashworth/", "sex": "M" } ], "ops": [
                { "op": "createOrUpdateParent", "person": "@I00004@", "role": "father",
                  "parent": "@NewI1@",
                  "family": "@NewF1@" } ] },
              { "item": 2, "people": [ { "xref": "@NewI2@", "name": "Beatrice /Fenwick/", "sex": "F" } ], "ops": [
                { "op": "createOrUpdateParent", "person": "@I00004@", "role": "mother",
                  "parent": "@NewI2@",
                  "family": "@NewF1@" } ] } ] }
            """);

        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        Assert.Equal("@I00006@", result.MintedXrefs["@NewI2@"]);
        Assert.Equal("@F00004@", result.MintedXrefs["@NewF1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00004@"];
        Assert.Equal("@I00005@", fam.FirstChild("HUSB")!.Value);
        Assert.Equal("@I00006@", fam.FirstChild("WIFE")!.Value);
        Assert.Equal("@I00004@", fam.ChildrenByTag("CHIL").Single().Value);
        Assert.Equal("@F00004@", doc.ByXref["@I00004@"].ChildrenByTag("FAMC").Single().Value);
        Assert.Equal(2, result.Deltas["INDI"]);
        Assert.Equal(1, result.Deltas["FAM"]);
    }

    /// <summary>
    /// The pre-existing protection this fix must not weaken: naming a real,
    /// already-existing family the person has no CHIL/FAMC relationship to
    /// at all must still fail. @F00001@ is Allen's parent family (CHIL
    /// @I00001@); Edna (@I00004@) has no FAMC and is not its CHIL, so it is
    /// unrelated to her on both sides.
    /// </summary>
    [Fact]
    public void Parent_NamedFamily_PersonNotActuallyAChild_FailsCleanly()
    {
        byte[] original = WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Cornelius /Ashworth/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "father",
                "parent": "@NewI1@",
                "family": "@F00001@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("exists but is not a FAMC of @I00004@"));
        Assert.Equal(original, ReadBytes());   // untouched, not a partial write
    }

    [Fact]
    public void Parent_SecondParentOnFreshlyCreatedFamily_ViaCreateOrUpdateSpouse_Works()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Cornelius /Ashworth/", "sex": "M" }, { "xref": "@NewI2@", "name": "Beatrice /Fenwick/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "father",
                "parent": "@NewI1@",
                "family": "@NewF1@" },
              { "op": "createOrUpdateSpouse", "person": "@NewI1@",
                "spouse": "@NewI2@",
                "family": "@NewF1@" } ] } ] }
            """);

        Assert.Equal("@I00005@", result.MintedXrefs["@NewI1@"]);
        Assert.Equal("@I00006@", result.MintedXrefs["@NewI2@"]);
        Assert.Equal("@F00004@", result.MintedXrefs["@NewF1@"]);
        var doc = ReadDoc();
        var fam = doc.ByXref["@F00004@"];
        Assert.Equal("@I00005@", fam.FirstChild("HUSB")!.Value);
        Assert.Equal("@I00006@", fam.FirstChild("WIFE")!.Value);
        Assert.Equal("@I00004@", fam.ChildrenByTag("CHIL").Single().Value);
        Assert.Equal(2, result.Deltas["INDI"]);
        Assert.Equal(1, result.Deltas["FAM"]);
    }

    /// <summary>
    /// Both parents added citing the same "Parents" source on the shared FAM,
    /// but with father-only vs mother-only extracts. The two ops upsert the
    /// same SOUR node on the family; the second must not silently overwrite the
    /// first's DATA.TEXT — the run fails cleanly so the composer combines the
    /// two extracts into one citation instead of losing one.
    /// </summary>
    [Fact]
    public void Parent_TwoParentsConflictingProvenanceOnFamily_FailsCleanly()
    {
        byte[] original = WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Cornelius /Ashworth/", "sex": "M" }, { "xref": "@NewI2@", "name": "Beatrice /Fenwick/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateParent", "person": "@I00004@", "role": "father",
                "parent": "@NewI1@",
                "family": "@NewF1@",
                "familyCitations": [{ "source": "@S00001@", "page": "p. 4",
                              "dataText": "father: Cornelius", "quay": 2 }] },
              { "op": "createOrUpdateSpouse", "person": "@NewI1@",
                "spouse": "@NewI2@",
                "family": "@NewF1@",
                "familyCitations": [{ "source": "@S00001@", "page": "p. 4",
                              "dataText": "mother: Beatrice", "quay": 2 }] } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e =>
            e.Contains("apply-time invariant violated") && e.Contains("DATA.TEXT"));
        Assert.Equal(original, ReadBytes());
    }

    [Fact]
    public void DeleteParent_RemovesRoleLinkAndFams()
    {
        WriteBaseFile();

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteParent", "person": "@I00001@", "role": "mother" } ] } ] }
            """);

        var doc = ReadDoc();
        Assert.Null(doc.ByXref["@F00001@"].FirstChild("WIFE"));
        Assert.Empty(doc.ByXref["@I00003@"].ChildrenByTag("FAMS"));
        Assert.True(doc.ByXref.ContainsKey("@F00001@"));   // father + child remain
    }

    [Fact]
    public void DeleteParent_NamingADifferentParent_IsNoOp()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteParent", "person": "@I00001@", "role": "mother", "parent": "@I00002@" } ] } ] }
            """);

        Assert.Contains(result.Log, l => l.Contains("no-op (no such parent link)"));
        Assert.NotNull(ReadDoc().ByXref["@F00001@"].FirstChild("WIFE"));
    }

    [Fact]
    public void Spouse_FamilyCitationsCiteTheFamily_AndMarriageCitationsCiteTheMarriage()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I00002@", "spouse": "@I00003@", "family": "@F00001@",
                "marriage": { "date": "1922", "citations": [ { "source": "@S00001@", "page": "marriage", "quay": 2 } ] },
                "familyCitations": [ { "source": "@S00001@", "page": "household", "quay": 2 } ] } ] } ] }
            """);

        var family = ReadDoc().ByXref["@F00001@"];
        Assert.Equal(["household"], family.ChildrenByTag("SOUR").Select(s => s.FirstChild("PAGE")!.Value));
        Assert.Equal(["marriage"], family.FirstChild("MARR")!.ChildrenByTag("SOUR").Select(s => s.FirstChild("PAGE")!.Value));
    }

    [Fact]
    public void ANewPersonDeclaredInPeople_IsCreatedOnceAndLinkedWhereverAnOpNamesThem()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1,
              "people": [ { "xref": "@NewI1@", "name": "Ada /Quill/", "sex": "F",
                            "facts": [ { "fact": "BIRT", "date": "1930", "citations": [ { "source": "@S00001@", "page": "p. 3", "quay": 2 } ] } ] } ],
              "ops": [
                { "op": "createOrUpdateSpouse", "person": "@I00001@", "spouse": "@NewI1@", "family": "@NewF1@" },
                { "op": "createOrUpdateParent", "person": "@I00004@", "role": "mother", "parent": "@NewI1@", "family": "@NewF2@" } ] } ] }
            """);

        var doc = ReadDoc();
        var ada = doc.ByXref[result.MintedXrefs["@NewI1@"]];
        Assert.Equal("Ada /Quill/", ada.FirstChild("NAME")!.Value);
        Assert.Equal("1930", ada.FirstChild("BIRT")!.FirstChild("DATE")!.Value);
        Assert.Equal(2, ada.ChildrenByTag("FAMS").Count());
        Assert.Single(doc.Records, r => r.FirstChild("NAME")?.Value == "Ada /Quill/");
    }
}
