namespace GedCore.Tests;

/// <summary>
/// Dedicated coverage for the new-person duplicate detector: the shared
/// PersonMatchCore engine wired against structured GedRecord data, the
/// strict "single" + score&gt;=90 duplicate rule, evidence gathered from
/// operations after the creating PersonRef, provisional candidates for
/// sibling placeholders, and the family/source/media exemption.
/// </summary>
public class PersonDuplicateDetectionTests : ApplyTestBase
{
    // Frederick Morrill, born 12 MAR 1841 Gorham Maine, married to Sarah
    // Blake -- a rich enough real record that a near-identical inline
    // creation clears the 90-point single-match floor.
    static readonly string[] RichFixtureLines =
    [
        "0 HEAD",
        "1 GEDC",
        "2 VERS 7.0",
        "0 @I00001@ INDI",
        "1 NAME Frederick /Morrill/",
        "1 SEX M",
        "1 BIRT",
        "2 DATE 12 MAR 1841",
        "2 PLAC Gorham, Maine",
        "1 FAMS @F00001@",
        "0 @I00002@ INDI",
        "1 NAME Sarah /Blake/",
        "1 SEX F",
        "1 FAMS @F00001@",
        "0 @F00001@ FAM",
        "1 HUSB @I00001@",
        "1 WIFE @I00002@",
        "0 @S00001@ SOUR",
        "1 TITL Existing source",
        "0 TRLR",
    ];

    byte[] WriteRichFixture()
    {
        var document = Ged70.Ged70Parser.Parse(string.Join("\r\n", RichFixtureLines) + "\r\n");
        var output = new MemoryStream();
        Ged70.Ged70Formatter.Write(document, output);
        return output.ToArray();
    }

    Apply.ApplyResult RunAgainstRichFixture(string changesetJson)
    {
        var changeset = Apply.Changeset.Parse(changesetJson);
        return Apply.ChangesetApplier.Run(WriteRichFixture(), changeset, [1], dryRun: true);
    }

    // -------------------------------------------------------------------
    // The core rule: matchType "single" at score >= 90 rejects; anything
    // weaker does not.
    // -------------------------------------------------------------------

    [Fact]
    public void ExactNameAndBirthMatch_AgainstRealPerson_IsRejectedAsADuplicate()
    {
        // No husb/wife seed here -- @I00001@ (the real Frederick this new
        // child should collide with) must not be the new family's own linked
        // parent, or PersonDuplicateDetector's own-parent exclusion would
        // suppress the very match this test exists to verify.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "12 MAR 1841",
                                        "place": "Gorham, Maine" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@",
                "child": "@New1@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e =>
            e.Contains("@New1@") && e.Contains("@I00001@") && e.Contains("high-confidence match"));
    }

    [Fact]
    public void WhollyUnrelatedName_NeverClearsTheRecallGate_Succeeds()
    {
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Zzqxvw /Bbdfgh/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@", "husb": "@I00001@", "wife": "@I00002@",
                "child": "@New1@" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void SameNameButDistinguishingBirthYear_IsNotAMatch_Succeeds()
    {
        // Same name, but a birth year 60 years off is real, distinguishing
        // evidence -- not the same Frederick Morrill.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "1901" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@", "husb": "@I00001@", "wife": "@I00002@",
                "child": "@New1@" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void UnresolvedCandidates_NeverRejectsSolelyAsADuplicate()
    {
        // Two real Fredericks in the fixture, tied, so the query resolves
        // to "candidates" rather than a decisive "single" -- apply never
        // chooses among competitors, so creation proceeds.
        var lines = RichFixtureLines.ToList();
        int insertAt = lines.FindIndex(l => l.StartsWith("0 @F00001@"));
        lines.InsertRange(insertAt, new[]
        {
            "0 @I00003@ INDI",
            "1 NAME Frederick /Morrill/",
            "1 SEX M",
        });
        var document = Ged70.Ged70Parser.Parse(string.Join("\r\n", lines) + "\r\n");
        var output = new MemoryStream();
        Ged70.Ged70Formatter.Write(document, output);

        var changeset = Apply.Changeset.Parse("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@", "husb": "@I00001@", "wife": "@I00002@",
                "child": "@New1@" } ] } ] }
            """);
        var result = Apply.ChangesetApplier.Run(output.ToArray(), changeset, [1], dryRun: true);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    // -------------------------------------------------------------------
    // Evidence gathered from later operations, not just the creating PersonRef
    // -------------------------------------------------------------------

    [Fact]
    public void SparseCreatingOp_ButLaterVitalOpSuppliesDistinguishingBirth_Succeeds()
    {
        // The creating op alone (bare name, no facts) would look like a
        // plausible match; a later createOrUpdateVital in the same item
        // gives a birth year 60 years off the real Frederick's -- gathered
        // before any verdict, this must not create a false duplicate.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@", "husb": "@I00001@", "wife": "@I00002@",
                "child": "@New1@" },
              { "op": "createOrUpdateVital", "record": "@New1@", "fact": "BIRT",
                "date": "1901" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void SparseCreatingOp_ButLaterVitalOpConfirmsTheMatch_IsRejected()
    {
        // No husb/wife seed here -- see the note in
        // ExactNameAndBirthMatch_AgainstRealPerson_IsRejectedAsADuplicate.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@",
                "child": "@New1@" },
              { "op": "createOrUpdateVital", "record": "@New1@", "fact": "BIRT",
                "date": "12 MAR 1841", "place": "Gorham, Maine" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@New1@") && e.Contains("high-confidence match"));
    }

    // -------------------------------------------------------------------
    // Relational hints: an existing spouse/parent that resolves in the
    // pre-apply document narrows or confirms a match.
    // -------------------------------------------------------------------

    [Fact]
    public void SpouseRelationshipToAnExistingResolvedPerson_ConfirmsTheMatch_IsRejected()
    {
        // Only the name matches on its own (no birth data given here), but
        // marrying the SAME Sarah Blake the real Frederick already married
        // is exactly the kind of relational evidence that confirms identity.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I00002@",
                "spouse": "@New1@",
                "family": "@New2@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@New1@") && e.Contains("high-confidence match"));
    }

      [Theory]
      [InlineData(false)]
      [InlineData(true)]
      public void UnknownSurnameDuplicate_WithAgreeingSpouse_IsRejectedWithOrWithoutBirth(bool includeBirth)
      {
        var document = string.Join("\r\n", RichFixtureLines)
          .Replace("Frederick /Morrill/", "Frederick /____/");
        var birth = includeBirth
          ? """, "facts": [{ "fact": "BIRT", "date": "12 MAR 1841", "place": "Gorham, Maine" }]"""
          : "";
        var changeset = Apply.Changeset.Parse($$"""
          { "items": [{ "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M"{{birth}} } ], "ops": [
            { "op": "createOrUpdateSpouse", "person": "@I00002@",
            "spouse": "@New1@",
            "family": "@New2@" } ] }] }
          """);

        var result = Apply.ChangesetApplier.Run(
          System.Text.Encoding.UTF8.GetBytes(document), changeset, [1], dryRun: true);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, error => error.Contains("high-confidence match"));
      }

      [Fact]
      public void FatherEvidence_DoesNotMatchCandidatesMother_Succeeds()
      {
        var result = RunAgainstParentRoleFixture("husb");

        Assert.True(result.Success, string.Join("; ", result.Errors));
      }

      [Fact]
      public void MotherEvidence_MatchesCandidatesMother_IsRejected()
      {
        var result = RunAgainstParentRoleFixture("wife");

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@New1@") && e.Contains("high-confidence match"));
      }

      static Apply.ApplyResult RunAgainstParentRoleFixture(string assertedRole)
      {
        const string ged = """
          0 HEAD
          1 GEDC
          2 VERS 7.0
          0 @I1@ INDI
          1 NAME Frederick /Morrill/
          1 FAMC @F1@
          0 @I2@ INDI
          1 NAME Alex /Smith/
          1 SEX F
          1 FAMS @F1@
          0 @I3@ INDI
          1 NAME Alex /Smith/
          1 SEX M
          0 @I4@ INDI
          1 NAME Carl /Jones/
          1 SEX M
          1 FAMS @F1@
          0 @F1@ FAM
          1 HUSB @I4@
          1 WIFE @I2@
          1 CHIL @I1@
          0 TRLR
          """;
        var document = Ged70.Ged70Parser.Parse(ged.Replace("\n", "\r\n"));
        var output = new MemoryStream();
        Ged70.Ged70Formatter.Write(document, output);
        string roleProperties = assertedRole == "husb"
          ? "\"husb\": \"@I3@\""
          : "\"wife\": \"@I2@\"";
        var changeset = Apply.Changeset.Parse($$"""
          { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/" } ], "ops": [
            { "op": "createOrUpdateChild", "family": "@New2@", {{roleProperties}},
            "child": "@New1@" } ] } ] }
          """);

        return Apply.ChangesetApplier.Run(output.ToArray(), changeset, [1], dryRun: true);
      }

    // -------------------------------------------------------------------
    // Conflicting scalar evidence across occurrences is a validation error,
    // not an arbitrary choice.
    // -------------------------------------------------------------------

    [Fact]
    public void ConflictingBirthYearAcrossOccurrences_FailsValidation()
    {
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Someone /Else/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "1900" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@", "husb": "@I00001@", "wife": "@I00002@",
                "child": "@New1@" },
              { "op": "createOrUpdateVital", "record": "@New1@", "fact": "BIRT",
                "date": "1905" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@New1@") && e.Contains("conflicting birth year"));
    }

    // -------------------------------------------------------------------
    // Family/source/media placeholders are exempt entirely.
    // -------------------------------------------------------------------

    [Fact]
    public void FamilyPlaceholder_NeverParticipatesInPersonDuplicateDetection()
    {
        // A brand-new family sharing both real partners' names as its only
        // "identity" evidence would be nonsensical to score as a person; the
        // detector must simply never look at Family/Source/Media placeholders.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I00001@", "spouse": "@I00002@",
                "family": "@New1@",
                "marriage": { "date": "1 JAN 1900",
                              "citations": [{ "source": "@S00001@", "page": "a", "dataText": "x", "quay": 1 }] } } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void SourceCreation_NeverParticipatesInPersonDuplicateDetection()
    {
        var result = RunAgainstRichFixture("""
            { "newSources": [ { "xref": "@New1@", "ops": [
                { "op": "createOrUpdateSource", "xref": "@New1@", "title": "Frederick Morrill" } ] } ],
              "items": [ { "item": 1, "ops": [
                { "op": "createOrUpdateNote", "record": "@I00001@", "text": "unrelated" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    // -------------------------------------------------------------------
    // Provisional candidates: two placeholders in the same changeset are
    // scored against each other, but a placeholder never matches itself.
    // -------------------------------------------------------------------

    [Fact]
    public void TwoNewPlaceholders_WithMatchingIdentityEvidence_SecondIsRejectedAsADuplicateOfTheFirst()
    {
        // Two new people in one changeset, same name, same birth -- the
        // second op's placeholder resolves to a "single" match against the
        // FIRST op's placeholder (a provisional candidate), not itself.
        const string op1 = """
            { "op": "createOrUpdateChild", "family": "@New2@", "husb": "@I00001@", "wife": "@I00002@",
              "child": "@New1@",
              "familyCitations": [{ "source": "@S00001@", "page": "a", "dataText": "x", "quay": 1 }]
            }
            """;
        const string op2 = """
            { "op": "createOrUpdateChild", "family": "@New4@", "husb": "@I00001@", "wife": "@I00002@",
              "child": "@New3@",
              "familyCitations": [{ "source": "@S00001@", "page": "b", "dataText": "y", "quay": 1 }]
            }
            """;
        const string people = """
            { "xref": "@New1@", "name": "Wholly /Newperson/", "sex": "M",
              "facts": [ { "fact": "BIRT", "date": "1955",
                           "citations": [{ "source": "@S00001@", "page": "a", "dataText": "x", "quay": 1 }] } ] },
            { "xref": "@New3@", "name": "Wholly /Newperson/", "sex": "M",
              "facts": [ { "fact": "BIRT", "date": "1955",
                           "citations": [{ "source": "@S00001@", "page": "b", "dataText": "y", "quay": 1 }] } ] }
            """;
        var result = RunAgainstRichFixture($$"""
            { "items": [ { "item": 1, "people": [ {{people}} ], "ops": [ {{op1}}, {{op2}} ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("high-confidence match"));
    }

    // -------------------------------------------------------------------
    // False-positive guards: sex mismatch, near-zero comparable data, and a
    // candidate that is the new person's own already-linked parent must
    // never reach blocking confidence on name similarity alone.
    // -------------------------------------------------------------------

    [Fact]
    public void SexMismatch_AtHighNameSimilarity_NeverBlocksAsADuplicate()
    {
        // Same name and birth data as the real Frederick Morrill, but this
        // new person is asserted female -- a sex mismatch is strong evidence
        // against being the same person, regardless of how well the name and
        // birth data otherwise line up.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "F",
                           "facts": [ { "fact": "BIRT", "date": "12 MAR 1841",
                                        "place": "Gorham, Maine" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@",
                "child": "@New1@" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void DataSparseCandidate_WithNoVitalsOnEitherSide_NeverBlocksAsADuplicate()
    {
        // Both the new mint and the real candidate carry only a name -- no
        // birth or death data on either side to agree or disagree with.
        // Name similarity alone (here, an exact match) must never be enough
        // to call this a probable duplicate.
        const string ged = """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Charley /Wilson/
            1 SEX M
            0 TRLR
            """;
        var document = Ged70.Ged70Parser.Parse(ged.Replace("\n", "\r\n"));
        var output = new MemoryStream();
        Ged70.Ged70Formatter.Write(document, output);

        var changeset = Apply.Changeset.Parse("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Charley /Wilson/", "sex": "M" } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@",
                "child": "@New1@" } ] } ] }
            """);
        var result = Apply.ChangesetApplier.Run(output.ToArray(), changeset, [1], dryRun: true);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void CandidateIsTheChildsOwnLinkedParent_NeverBlocksAsADuplicate()
    {
        // The new child shares Frederick's own name and birth data, but is
        // being added as a CHIL of Frederick's own family -- Frederick can
        // never be his own child's duplicate, so he must never be
        // considered a candidate for this token at all, regardless of score.
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "12 MAR 1841",
                                        "place": "Gorham, Maine" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@F00001@",
                "child": "@New1@" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    // -------------------------------------------------------------------
    // notDuplicateOf: an explicit, xref-specific override for the residual
    // case where the mint really is a high-confidence match the caller has
    // already confirmed is a different person.
    // -------------------------------------------------------------------

    [Fact]
    public void NotDuplicateOf_AcknowledgingTheMatchedXref_AllowsTheCreation()
    {
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M",
                           "facts": [ { "fact": "BIRT", "date": "12 MAR 1841",
                                        "place": "Gorham, Maine" } ] } ], "ops": [
              { "op": "createOrUpdateChild", "family": "@New2@", "notDuplicateOf": ["@I00001@"],
                "child": "@New1@" } ] } ] }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Contains(result.Log, l => l.Contains("@New1@") && l.Contains("@I00001@")
                                          && l.Contains("notDuplicateOf"));
    }

    [Fact]
    public void ASpouseReplacingOneOfTheSameName_IsNotADuplicateOfTheOneUnlinked()
    {
        const string replace = """
            { "op": "createOrUpdateSpouse", "person": "@I00002@", "spouse": "@New1@", "family": "@F00001@" }
            """;
        string Changeset(string ops) => $$"""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Frederick /Morrill/", "sex": "M" } ], "ops": [ {{ops}} ] } ] }
            """;

        var unlinked = RunAgainstRichFixture(Changeset($$"""
            { "op": "deleteSpouse", "person": "@I00002@", "spouse": "@I00001@", "family": "@F00001@" }, {{replace}}
            """));
        var held = RunAgainstRichFixture(Changeset(replace));

        Assert.True(unlinked.Success, string.Join("; ", unlinked.Errors));
        Assert.False(held.Success);
    }

    [Fact]
    public void NotDuplicateOf_NamingAnUnknownXref_FailsValidation()
    {
        var result = RunAgainstRichFixture("""
            { "items": [ { "item": 1, "people": [ { "xref": "@New1@", "name": "Nobody /Real/", "sex": "F" } ], "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I00001@", "notDuplicateOf": ["@I99999@"],
                "spouse": "@New1@",
                "family": "@New2@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("notDuplicateOf") && e.Contains("@I99999@"));
    }
}
