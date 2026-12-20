using System.Text.Json;
using GedCore.Drafting;

namespace GedCore.Tests;

public class DraftFindingReaderTests
{
    const string Valid = """
        { "id": "F-1", "extract": "text",
          "source": { "name": "Find a Grave", "locator": "Memorial #1", "class": "derivative", "information": "primary" },
          "target": { "xref": "@I1@", "card": "enrich-death", "name": "Ann Test" },
          "facts": [ { "record": "@I1@", "fact": "deat", "date": "1 Jan 1900", "quay": 2 } ] }
        """;

    static (IReadOnlyList<DraftFinding> Findings, IReadOnlyList<string> Errors) Read(string findingsJson) =>
        DraftFindingReader.Read(JsonDocument.Parse(findingsJson).RootElement);

    [Fact]
    public void AValidFinding_IsReadWithTheTagUppercased()
    {
        var (findings, errors) = Read($"[{Valid}]");

        Assert.Empty(errors);
        var finding = Assert.Single(findings);
        Assert.Equal("F-1", finding.Id);
        var fact = Assert.Single(finding.Facts);
        Assert.Equal("DEAT", fact.Tag);
        Assert.Equal("1 Jan 1900", fact.Date);
    }

    [Fact]
    public void APurpose_IsReadAndOnlyBiographyIsAccepted()
    {
        var (findings, _) = Read($"[{Valid.Replace("\"id\": \"F-1\",", "\"id\": \"F-1\", \"purpose\": \"biography\",")}]");
        var (_, errors) = Read($"[{Valid.Replace("\"id\": \"F-1\",", "\"id\": \"F-1\", \"purpose\": \"obituary\",")}]");

        Assert.True(Assert.Single(findings).IsForBiography);
        Assert.StartsWith("findings[0].purpose", Assert.Single(errors));
    }

    [Fact]
    public void AFindingHoldingNotes_IsRefusedPointingToTheNotesEntries()
    {
        var (findings, errors) = Read($"[{Valid.Replace("\"quay\": 2 } ]", "\"quay\": 2 } ], \"notes\": []")}]");

        Assert.Empty(findings);
        Assert.Equal("findings[0].notes is no longer part of a finding: give each note as a draft_changeset notes entry that cites the findings supporting it.",
            Assert.Single(errors));
    }

    static string DeadEnd(Func<string, string>? change = null)
    {
        using var file = JsonDocument.Parse(DeadEndFixture.File());
        return (change ?? (s => s))(file.RootElement.GetProperty("draft").GetRawText());
    }

    [Fact]
    public void ADeadEnd_IsReadWithItsSearch_AndAssertsNothing()
    {
        var (findings, errors) = Read($"[{DeadEnd()}]");

        Assert.Empty(errors);
        var deadEnd = Assert.Single(findings);
        Assert.True(deadEnd.IsDeadEnd);
        Assert.False(deadEnd.HasClaims);
        Assert.Equal(new DraftCoverage("Larkspur, Fictional County", 1840, 1850), deadEnd.Search!.Coverage);
        Assert.Equal(["Quillfeather", "Quilfeather"], deadEnd.Search.Spellings);
    }

    [Theory]
    [InlineData("facts")]
    [InlineData("relations")]
    [InlineData("people")]
    [InlineData("existingPeople")]
    public void ADeadEnd_RefusesAClaimList_EvenEmpty(string list)
    {
        var (findings, errors) = Read($"[{DeadEnd(s => s.Replace("\"purpose\"", $"\"{list}\": [], \"purpose\""))}]");

        Assert.Empty(findings);
        Assert.Equal($"findings[0].{list} does not belong in a dead end: a search that found nothing asserts nothing, not even an empty {list}.", Assert.Single(errors));
    }

    [Theory]
    [InlineData("\"from\": 1840, \"to\": 1850", "\"from\": 1851, \"to\": 1850", "findings[0].search.coverage.from 1851 is after to 1850.")]
    [InlineData("\"spellings\": [\"Quillfeather\", \"Quilfeather\"]", "\"spellings\": []", "findings[0].search.spellings must list every spelling of the name searched, at least one.")]
    [InlineData("\"hits\": 0", "\"hits\": -1", "findings[0].search.hits is required: an integer, the results the search returned, 0 or more.")]
    [InlineData("\"filters\": [\"place:Larkspur, Fictional County\", \"years:1840-1850\"],", "", "findings[0].search.filters is required: each filter as set, or an empty array when none was.")]
    [InlineData(", \"accessed\": \"15 Dec 2026\"", "", "findings[0].source.accessed is required.")]
    [InlineData("\"card\": \"enrich-birth\"", "\"card\": \"enrich-birth\", \"name\": \"Ezra\"", "findings[0].target.name is not a recognized field; accepted fields: xref, card.")]
    public void ADeadEndsSearch_IsReadStrictly(string from, string to, string error)
    {
        var (findings, errors) = Read($"[{DeadEnd(s => s.Replace(from, to))}]");

        Assert.Empty(findings);
        Assert.Equal(error, Assert.Single(errors));
    }

    [Fact]
    public void AFindingsSearch_IsReadBesideItsClaims_AndKeptExactlyAsWritten()
    {
        string search = SearchFixture.Search.Replace("\"Hannah Vale\"", "\" Hannah  Vale \"");

        var (findings, errors) = Read($"[{SearchFixture.On(Valid, search)}]");

        Assert.Empty(errors);
        var finding = Assert.Single(findings);
        Assert.Equal(41, finding.Search!.Hits);
        Assert.Equal(new DraftCoverage("Massachusetts", 1785, 1795), finding.Search.Coverage);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(search), finding.SearchJson));
        Assert.Single(finding.Facts);
    }

    [Theory]
    [InlineData("\"hits\": 41", "\"hits\": 0", "findings[0].search.hits is required: an integer, the results the search returned, at least 1, since it found this finding's record.")]
    [InlineData(", \"coverage\": { \"place\": \"Massachusetts\", \"from\": 1785, \"to\": 1795 }", "", "findings[0].search.coverage is required.")]
    public void AFindingsSearch_IsReadAsStrictlyAsADeadEnds_AndFoundAtLeastOneResult(string from, string to, string error)
    {
        var (findings, errors) = Read($"[{SearchFixture.On(Valid, SearchFixture.Search.Replace(from, to))}]");

        Assert.Empty(findings);
        Assert.Equal(error, Assert.Single(errors));
    }

    [Theory]
    [InlineData("1840-06-01")]
    [InlineData("sometime in June")]
    [InlineData("1 JUN 1840 Salem")]
    public void AFactDateThatIsNotAGedcomDate_IsRefusedByField(string date)
    {
        var (_, errors) = Read($"[{Valid.Replace("\"1 Jan 1900\"", $"\"{date}\"")}]");

        Assert.StartsWith($"findings[0].facts[0].date \"{date}\" is not a GEDCOM date", Assert.Single(errors));
    }

    [Fact]
    public void AFactTagTheDialectCannotWrite_IsRefusedByField()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"deat\"", "\"xyzq\"")}]");

        Assert.StartsWith("findings[0].facts[0].fact \"XYZQ\" is not a GEDCOM tag the changeset dialect writes", Assert.Single(errors));
    }

    [Fact]
    public void ExistingPeopleAndExplicitSurnamePermission_AreRead()
    {
        string input = Valid.Replace("\"facts\":", "\"existingPeople\": [\"@I2@\"], \"facts\":")
            .Replace("\"fact\": \"deat\", \"date\": \"1 Jan 1900\"", "\"fact\": \"NAME\", \"value\": \"Ann /Other/\", \"allowSurnameChange\": true");
        var (findings, errors) = Read($"[{input}]");
        Assert.Empty(errors);
        var finding = Assert.Single(findings);
        Assert.Equal(["@I2@"], finding.ExistingPeople);
        Assert.True(Assert.Single(finding.Facts).AllowSurnameChange);
    }

    [Theory]
    [InlineData("\"existingPeople\": \"@I2@\",", "existingPeople must be an array")]
    [InlineData("\"existingPeople\": [false],", "existingPeople[0]")]
    public void InvalidExistingBindings_AreRejectedByPath(string property, string expected)
    {
        var (_, errors) = Read($"[{Valid.Replace("\"facts\":", property + " \"facts\":")}]");
        Assert.Contains(errors, e => e.Contains(expected));
    }

    [Fact]
    public void SurnamePermissionOnAnEvent_IsRejectedByPath()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"quay\": 2", "\"quay\": 2, \"allowSurnameChange\": true")}]");
        Assert.Contains(errors, e => e.Contains("facts[0].allowSurnameChange applies only to a NAME"));
    }

    [Fact]
    public void AnArgument_IsCarriedOnTheFindingAsGiven()
    {
        var (findings, errors) = Read($$"""[{{Valid.Replace("\"id\": \"F-1\",", "\"id\": \"F-1\", \"argument\": { \"anchors\": [\"Born in Salem.\"], \"identity\": \"One match.\", \"difficulty\": \"low\" },")}}]""");

        Assert.Empty(errors);
        Assert.Equal("""{"anchors":["Born in Salem."],"identity":"One match.","difficulty":"low"}""", Assert.Single(findings).Argument!.ToJsonString());
    }

    [Fact]
    public void AFindingWithoutAnArgument_HasNone() =>
        Assert.Null(Assert.Single(Read($"[{Valid}]").Findings).Argument);

    [Fact]
    public void AnInvalidArgument_IsRejectedByItsPath()
    {
        var (findings, errors) = Read($$"""[{{Valid.Replace("\"id\": \"F-1\",", "\"id\": \"F-1\", \"argument\": { \"anchors\": [\"Born in Salem.\"], \"identity\": \"One match.\", \"difficulty\": \"easy\" },")}}]""");

        Assert.Empty(findings);
        Assert.Contains("findings[0].argument.difficulty must be one of low, medium, high.", Assert.Single(errors));
    }

    [Fact]
    public void ANonArray_IsRejected() =>
        Assert.Contains("non-empty array", Assert.Single(Read("{}").Errors));

    [Fact]
    public void AnEmptyArray_IsRejected() =>
        Assert.Contains("non-empty array", Assert.Single(Read("[]").Errors));

    [Fact]
    public void AMissingQuay_NamesTheFieldByPath()
    {
        var (findings, errors) = Read($"[{Valid.Replace(", \"quay\": 2", "")}]");

        Assert.Empty(findings);
        Assert.Contains("findings[0].facts[0].quay is required", Assert.Single(errors));
    }

    [Fact]
    public void AnUnrecognizedField_IsRejectedByPath()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"id\": \"F-1\",", "\"id\": \"F-1\", \"wave\": \"W7\",")}]");

        Assert.Contains("findings[0].wave is not a recognized field", Assert.Single(errors));
    }

    [Fact]
    public void ABadSourceClass_ListsTheAcceptedValues()
    {
        var (_, errors) = Read($"[{Valid.Replace("derivative", "hearsay")}]");

        Assert.Contains("findings[0].source.class must be one of original, image copy, derivative, authored, user-contributed", Assert.Single(errors));
    }

    [Fact]
    public void AFactWithNeitherDateNorPlace_IsRejected()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"date\": \"1 Jan 1900\", ", "")}]");

        Assert.Contains("findings[0].facts[0] needs a date or a place, or value \"Y\"", Assert.Single(errors));
    }

    [Theory]
    [InlineData("\"value\": \"Y\"", null)]
    [InlineData("\"value\": \"Y\", \"date\": \"1 Jan 1900\"", "DEAT is an event")]
    [InlineData("\"value\": \"at home\"", "DEAT is an event")]
    public void AnEventTakesValueYOnlyAlone(string payload, string? expected)
    {
        var (findings, errors) = Read($"[{Valid.Replace("\"date\": \"1 Jan 1900\"", payload)}]");

        if (expected is null) Assert.Equal("Y", Assert.Single(findings).Facts[0].Value);
        else Assert.Contains(expected, Assert.Single(errors));
    }

    [Fact]
    public void AFindingWithNothingToAssert_IsReadAndLeftToTheDraftChecks()
    {
        const string nothing = """
            { "id": "F-1", "extract": "text",
              "source": { "name": "Find a Grave", "locator": "Memorial #1", "class": "derivative", "information": "primary" },
              "target": { "xref": "@I1@" } }
            """;

        var (findings, errors) = Read($"[{nothing}]");

        Assert.Empty(errors);
        Assert.Empty(Assert.Single(findings).Facts);
    }

    [Fact]
    public void ABadTargetXref_IsRejected()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"xref\": \"@I1@\"", "\"xref\": \"I1\"")}]");

        Assert.Contains("findings[0].target.xref must be an xref", Assert.Single(errors));
    }

    [Fact]
    public void ErrorsAcrossFindings_AreAllReported()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"id\": \"F-1\",", "")}, {Valid.Replace("\"extract\": \"text\",", "")}]");

        Assert.Equal(2, errors.Count);
        Assert.Contains("findings[0].id is required.", errors);
        Assert.Contains("findings[1].extract is required.", errors);
    }

    const string WithRelations = """
        { "id": "F-2", "extract": "text",
          "source": { "name": "Census", "locator": "p. 1", "class": "original", "information": "primary" },
          "target": { "xref": "@I1@" },
          "people": [ { "xref": "@NewI1@", "name": "Mary /Test/", "sex": "f" } ],
          "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@", "quay": 2 } ] }
        """;

    [Fact]
    public void PeopleAndRelations_AreRead()
    {
        var (findings, errors) = Read($"[{WithRelations}]");

        Assert.Empty(errors);
        Assert.Equal(new DraftPerson("@NewI1@", "Mary /Test/", "F"), Assert.Single(findings[0].People));
        var relation = Assert.Single(findings[0].Relations);
        Assert.Equal(("spouse", "@I1@", "@NewI1@", "@NewF1@", 2), (relation.Kind, relation.Person, relation.Other, relation.Family, relation.Quay));
        Assert.Empty(relation.NotDuplicateOf);
    }

    [Fact]
    public void ARelationWithoutAQuay_NamesTheFieldByPath()
    {
        var (_, errors) = Read($"[{WithRelations.Replace(", \"quay\": 2", "")}]");

        Assert.Contains("findings[0].relations[0].quay is required", Assert.Single(errors));
    }

    [Fact]
    public void AFieldThatDoesNotApplyToTheKind_IsRejected()
    {
        var (_, errors) = Read($"[{WithRelations.Replace("\"family\": \"@NewF1@\"", "\"family\": \"@NewF1@\", \"husb\": \"@I1@\"")}]");

        Assert.Contains("findings[0].relations[0].husb does not apply to a spouse relation", Assert.Single(errors));
    }

    [Fact]
    public void AChildRelation_NeedsAFamilyAndNoPerson()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\"", "\"kind\": \"child\", \"child\": \"@NewI1@\"")}]");

        Assert.Empty(errors);
        Assert.Equal("child", findings[0].Relations[0].Kind);
    }

    [Fact]
    public void AChildRelationWithFrom_ReadsTheFamilyTheChildLeaves()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\"", "\"kind\": \"child\", \"child\": \"@I5@\", \"from\": \"@F1@\"")}]");

        Assert.Empty(errors);
        Assert.Equal("@F1@", findings[0].Relations[0].From);
    }

    [Fact]
    public void FromOnASpouseRelation_IsRejected()
    {
        var (_, errors) = Read($"[{WithRelations.Replace("\"family\": \"@NewF1@\"", "\"family\": \"@NewF1@\", \"from\": \"@F1@\"")}]");

        Assert.Contains("findings[0].relations[0].from does not apply to a spouse relation", Assert.Single(errors));
    }

    [Fact]
    public void AnUnlinkChild_NeedsNoQuayAndNamesTheFamily()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\", \"family\": \"@NewF1@\", \"quay\": 2", "\"kind\": \"Unlink-Child\", \"child\": \"@I5@\", \"family\": \"@F1@\"")}]");

        Assert.Empty(errors);
        var relation = Assert.Single(findings[0].Relations);
        Assert.Equal((DraftRelation.UnlinkChild, "@I5@", "@F1@"), (relation.Kind, relation.Other, relation.Family));
        Assert.True(relation.IsRemoval);
    }

    [Fact]
    public void AnUnlinkParent_NeedsAPersonAndARoleButNoFamily()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\", \"family\": \"@NewF1@\", \"quay\": 2", "\"kind\": \"unlink-parent\", \"person\": \"@I1@\", \"role\": \"mother\"")}]");

        Assert.Empty(errors);
        var relation = Assert.Single(findings[0].Relations);
        Assert.Equal((DraftRelation.UnlinkParent, "@I1@", "mother", null), (relation.Kind, relation.Person, relation.Role, relation.Family));
    }

    [Theory]
    [InlineData("quay")]
    [InlineData("excerpt")]
    [InlineData("commentary")]
    [InlineData("cites")]
    [InlineData("commentaryOnly")]
    public void ARemovalTakesNoCitationFields(string field)
    {
        string value = field switch { "quay" => "2", "cites" => "[]", "commentaryOnly" => "true", _ => "\"x\"" };
        var (_, errors) = Read($"[{WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\", \"family\": \"@NewF1@\", \"quay\": 2", $"\"kind\": \"unlink-child\", \"child\": \"@I5@\", \"family\": \"@F1@\", \"{field}\": {value}")}]");

        Assert.Contains($"findings[0].relations[0].{field} does not apply to a unlink-child relation; its fields are kind, child, family.", errors);
    }

    [Fact]
    public void ARelationsCommentary_AndItsCitesCommentary_AreRead()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"quay\": 2", "\"quay\": 2, \"commentary\": \"The index reads Watkin.\", \"cites\": [ { \"finding\": \"F-9\", \"quay\": 1, \"commentary\": \"Her stone names him.\" } ]")}]");

        Assert.Empty(errors);
        var relation = Assert.Single(findings[0].Relations);
        Assert.Equal("The index reads Watkin.", relation.Commentary);
        Assert.Equal(("F-9", 1, "Her stone names him."), (relation.Cites[0].Finding, relation.Cites[0].Quay, relation.Cites[0].Commentary));
        Assert.True(relation.CitesFinding);
    }

    [Fact]
    public void ACommentaryOnlyRelation_NeedsNoQuay_AndDoesNotCiteItsFinding()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"quay\": 2", "\"commentaryOnly\": true, \"commentary\": \"The census indexes her age as 30 for 50.\"")}]");

        Assert.Empty(errors);
        var relation = Assert.Single(findings[0].Relations);
        Assert.True(relation.CommentaryOnly);
        Assert.False(relation.CitesFinding);
    }

    [Theory]
    [InlineData("\"commentaryOnly\": true", "findings[0].relations[0].commentaryOnly needs commentary")]
    [InlineData("\"commentaryOnly\": true, \"commentary\": \"x\", \"quay\": 2", "findings[0].relations[0].commentaryOnly adds only a comment citing no source to a link the tree holds; quay do not apply.")]
    [InlineData("\"quay\": 2, \"commentary\": \"Married at @I2@'s house.\"", "findings[0].relations[0].commentary contains a record id")]
    [InlineData("\"quay\": 2, \"cites\": [ { \"quay\": 1 } ]", "findings[0].relations[0].cites[0].finding is required.")]
    public void ARelationsCommentaryOrCitesThatBreakTheirRules_AreRefusedByField(string fields, string error)
    {
        var (_, errors) = Read($"[{WithRelations.Replace("\"quay\": 2", fields)}]");

        Assert.Contains(errors, e => e.StartsWith(error, StringComparison.Ordinal));
    }

    [Fact]
    public void AParentRelation_NeedsARole()
    {
        var (_, errors) = Read($"[{WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\", \"family\": \"@NewF1@\"", "\"kind\": \"parent\", \"person\": \"@I1@\", \"parent\": \"@NewI1@\"")}]");

        Assert.Contains("findings[0].relations[0].role is required.", errors);
    }

    [Fact]
    public void ARelationOnlyFinding_NeedsNoFacts()
    {
        var (findings, errors) = Read($"[{WithRelations}]");

        Assert.Empty(errors);
        Assert.Empty(findings[0].Facts);
    }

    [Fact]
    public void ATextFactValue_IsReadAndCannotBeCombinedWithADate()
    {
        var valued = Valid.Replace("\"fact\": \"deat\", \"date\": \"1 Jan 1900\"", "\"fact\": \"name\", \"value\": \"Ralph /Morrill/\"");
        var (findings, errors) = Read($"[{valued}]");
        Assert.Empty(errors);
        Assert.Equal("Ralph /Morrill/", findings[0].Facts[0].Value);

        var (_, named) = Read($"[{Valid.Replace("\"fact\": \"deat\", \"date\": \"1 Jan 1900\"", "\"fact\": \"name\", \"date\": \"1900\", \"value\": \"x\"")}]");
        Assert.Contains("findings[0].facts[0].value is the payload of NAME, which takes no date or place", Assert.Single(named));
    }

    [Fact]
    public void AnOccupation_TakesAValueWithAYearAndPlace()
    {
        var (findings, errors) = Read($"[{Valid.Replace("\"fact\": \"deat\", \"date\": \"1 Jan 1900\"",
            "\"fact\": \"occu\", \"value\": \"husbandman\", \"date\": \"1783\", \"place\": \"Salisbury, Essex, Massachusetts\"")}]");

        Assert.Empty(errors);
        var fact = findings[0].Facts[0];
        Assert.Equal(("OCCU", "husbandman", "1783", "Salisbury, Essex, Massachusetts"), (fact.Tag, fact.Value, fact.Date, fact.Place));
    }

    [Theory]
    [InlineData("16 May 1783")]
    [InlineData("BET 16 MAY 1783 AND 1790")]
    public void AnOccupation_IsNotDatedToADay(string date)
    {
        var (_, errors) = Read($"[{Valid.Replace("\"fact\": \"deat\", \"date\": \"1 Jan 1900\"",
            $"\"fact\": \"occu\", \"value\": \"husbandman\", \"date\": \"{date}\"")}]");

        Assert.Contains($"findings[0].facts[0].date \"{date}\" names a day", Assert.Single(errors));
    }

    [Fact]
    public void NotDuplicateOf_IsReadOnASpouseAndOnAParent()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"quay\": 2 }", "\"quay\": 2, \"notDuplicateOf\": [\"@I5@\"] }")}]");
        Assert.Empty(errors);
        Assert.Equal(["@I5@"], findings[0].Relations[0].NotDuplicateOf);

        var parent = WithRelations.Replace("\"kind\": \"spouse\", \"person\": \"@I1@\", \"spouse\": \"@NewI1@\", \"family\": \"@NewF1@\"",
            "\"kind\": \"parent\", \"person\": \"@I1@\", \"parent\": \"@NewI1@\", \"role\": \"father\", \"notDuplicateOf\": [\"@I5@\"]");
        (findings, errors) = Read($"[{parent}]");
        Assert.Empty(errors);
        Assert.Equal(["@I5@"], findings[0].Relations[0].NotDuplicateOf);
    }

    [Fact]
    public void FactSubstructuresReplacedCitationsAndCiteOnly_AreRead()
    {
        var fact = Valid.Replace("\"date\": \"1 Jan 1900\", \"quay\": 2",
            "\"date\": \"1 Jan 1900\", \"quay\": 2, \"substructures\": [ { \"tag\": \"type\", \"value\": \"Pension\" } ], \"replacedCitations\": \"drop\"");
        var (findings, errors) = Read($"[{fact}]");
        Assert.Empty(errors);
        var read = findings[0].Facts[0];
        Assert.Equal(new DraftSubstructure("TYPE", "Pension"), Assert.Single(read.Substructures));
        Assert.Equal("drop", read.ReplacedCitations);

        var citeOnly = Valid.Replace("\"date\": \"1 Jan 1900\", \"quay\": 2", "\"quay\": 2, \"citeOnly\": true");
        var (cited, citeErrors) = Read($"[{citeOnly}]");
        Assert.Empty(citeErrors);
        Assert.True(cited[0].Facts[0].CiteOnly);
    }

    [Fact]
    public void CiteOnlyBesideAValue_IsRejected()
    {
        var (_, errors) = Read($"[{Valid.Replace("\"quay\": 2", "\"quay\": 2, \"citeOnly\": true, \"value\": \"x\"")}]");

        Assert.Contains("citeOnly adds a citation to an existing fact", Assert.Single(errors));
    }

    [Fact]
    public void ReplaceHeldAndWithdraw_AreReadWithTheirReasons()
    {
        var replace = Valid.Replace("\"quay\": 2", "\"quay\": 2, \"replaceHeld\": \" the son's death \"");
        var (replaced, replaceErrors) = Read($"[{replace}]");
        Assert.Empty(replaceErrors);
        Assert.Equal("the son's death", replaced[0].Facts[0].ReplaceHeld);

        var withdraw = Valid.Replace("\"date\": \"1 Jan 1900\", \"quay\": 2", "\"quay\": 2, \"withdraw\": \"mother of children born 1735\"");
        var (withdrawn, withdrawErrors) = Read($"[{withdraw}]");
        Assert.Empty(withdrawErrors);
        Assert.Equal("mother of children born 1735", withdrawn[0].Facts[0].Withdraw);
    }

    [Fact]
    public void AWithdrawal_NamesTheHeldInstanceByItsValue()
    {
        var (findings, errors) = Read($"[{Valid.Replace("\"fact\": \"deat\", \"date\": \"1 Jan 1900\", \"quay\": 2",
            "\"fact\": \"occu\", \"value\": \"husbandman\", \"quay\": 2, \"withdraw\": \"another man's deed\"")}]");

        Assert.Empty(errors);
        Assert.Equal(("husbandman", "another man's deed"), (findings[0].Facts[0].Value, findings[0].Facts[0].Withdraw));
    }

    [Theory]
    [InlineData("\"withdraw\": \"x\", \"replaceHeld\": \"y\"", "withdraw deletes the fact")]
    [InlineData("\"withdraw\": \"x\", \"citeOnly\": true", "withdraw deletes the fact")]
    [InlineData("\"citeOnly\": true, \"replaceHeld\": \"y\"", "citeOnly adds a citation")]
    [InlineData("\"replaceHeld\": \"  \"", "replaceHeld must be a non-blank string")]
    [InlineData("\"withdraw\": \"\"", "withdraw must be a non-blank string")]
    public void ReplaceHeldAndWithdraw_RejectWhatDoesNotApply(string fields, string error)
    {
        var (_, errors) = Read($"[{Valid.Replace("\"quay\": 2", "\"quay\": 2, " + fields)}]");

        Assert.Contains(errors, e => e.Contains(error));
    }

    [Fact]
    public void AFactsCites_AreRead()
    {
        var fact = Valid.Replace("\"quay\": 2 }", "\"quay\": 2, \"cites\": [ { \"finding\": \"F-9\", \"quay\": 1, \"excerpt\": \"x\" } ] }");
        var (findings, errors) = Read($"[{fact}]");

        Assert.Empty(errors);
        Assert.Equal([new DraftCite("F-9", 1, "x")], findings[0].Facts[0].Cites);
        Assert.Equal(["F-9"], findings[0].CitedIds);
    }

    [Theory]
    [InlineData("\"cites\": [ { \"quay\": 1 } ]", "findings[0].facts[0].cites[0].finding is required.")]
    [InlineData("\"cites\": [ { \"finding\": \"F-9\" } ]", "findings[0].facts[0].cites[0].quay is required: an integer 0-3, graded for this fact citation.")]
    [InlineData("\"cites\": [ { \"finding\": \"F-9\", \"quay\": 1, \"page\": \"p\" } ]", "findings[0].facts[0].cites[0].page is not a recognized field")]
    public void AFactCite_NeedsAFindingAndAGrade(string cites, string error)
    {
        var fact = Valid.Replace("\"quay\": 2 }", $"\"quay\": 2, {cites} }}");

        Assert.StartsWith(error, Assert.Single(Read($"[{fact}]").Errors));
    }

    [Fact]
    public void AWithdrawnFact_TakesNoCites()
    {
        var fact = Valid.Replace("\"date\": \"1 Jan 1900\", \"quay\": 2 }",
            "\"quay\": 0, \"withdraw\": \"wrong man\", \"cites\": [ { \"finding\": \"F-9\", \"quay\": 1 } ] }");

        Assert.StartsWith("findings[0].facts[0].withdraw deletes the fact the record holds;", Assert.Single(Read($"[{fact}]").Errors));
    }

    [Fact]
    public void AFactsCommentary_AndItsCitesCommentary_AreRead()
    {
        var fact = Valid.Replace("\"quay\": 2 }",
            "\"quay\": 2, \"commentary\": \"The register gives the year only.\", \"cites\": [ { \"finding\": \"F-9\", \"quay\": 1, \"commentary\": \"His stone gives 1899.\" } ] }");

        var (findings, errors) = Read($"[{fact}]");

        Assert.Empty(errors);
        Assert.Equal("The register gives the year only.", findings[0].Facts[0].Commentary);
        Assert.Equal("His stone gives 1899.", Assert.Single(findings[0].Facts[0].Cites).Commentary);
    }

    [Theory]
    [InlineData("\"commentary\": \"Born at @I2@'s house.\"", "findings[0].facts[0].commentary contains a record id")]
    [InlineData("\"commentary\": \"Two\\nparagraphs.\"", "findings[0].facts[0].commentary must be one paragraph")]
    [InlineData("\"withdraw\": \"wrong man\", \"commentary\": \"x\"", "findings[0].facts[0].withdraw deletes the fact the record holds;")]
    public void AFactsCommentary_IsOneParagraphWithNoRecordIds_AndNotOnAWithdrawal(string field, string error)
    {
        var fact = Valid.Replace("\"quay\": 2 }", $"\"quay\": 2, {field} }}");

        Assert.Contains(Read($"[{fact}]").Errors, e => e.StartsWith(error));
    }

    [Fact]
    public void ASourceRef_IsRead_AndALocatorMayBeOmitted()
    {
        var finding = Valid.Replace("\"locator\": \"Memorial #1\"", "\"ref\": \"@S2@\"");

        var (findings, errors) = Read($"[{finding}]");

        Assert.Empty(errors);
        Assert.Equal("@S2@", findings[0].Source.Ref);
        Assert.Null(findings[0].Source.Locator);
    }

    [Theory]
    [InlineData("\"ref\": \"S2\"", "findings[0].source.ref must be the xref of a source the document holds")]
    [InlineData("\"ref\": \"@NewSource1@\"", "findings[0].source.ref must be the xref of a source the document holds")]
    [InlineData("\"ref\": \"@VOID@\"", "findings[0].source.ref must be the xref of a source the document holds")]
    [InlineData("\"locator\": \" \"", "findings[0].source.locator must be a non-blank string; omit it to cite a held citation that has no page.")]
    public void ASourceRefThatIsNotAnExistingXref_OrABlankLocator_IsRefused(string field, string error)
    {
        var finding = Valid.Replace("\"locator\": \"Memorial #1\"", field);

        Assert.StartsWith(error, Assert.Single(Read($"[{finding}]").Errors));
    }

    [Fact]
    public void ACommentaryOnlyFact_IsReadWithoutAQuay()
    {
        var fact = Valid.Replace("\"quay\": 2 }", "\"commentaryOnly\": true, \"commentary\": \"The stone gives the year only.\" }");

        var (findings, errors) = Read($"[{fact}]");

        Assert.Empty(errors);
        Assert.True(findings[0].Facts[0].CommentaryOnly);
        Assert.False(findings[0].Facts[0].CitesFinding);
    }

    [Theory]
    [InlineData("\"commentaryOnly\": true", "findings[0].facts[0].commentaryOnly needs commentary")]
    [InlineData("\"commentaryOnly\": true, \"commentary\": \"x\", \"quay\": 2, \"citeOnly\": true", "findings[0].facts[0].commentaryOnly adds only a comment citing no source to a fact the record holds; quay, citeOnly do not apply.")]
    public void ACommentaryOnlyFact_NeedsCommentary_AndTakesNoClaimFields(string fields, string error)
    {
        var fact = Valid.Replace("\"quay\": 2 }", $"{fields} }}");

        Assert.StartsWith(error, Assert.Single(Read($"[{fact}]").Errors));
    }

    [Fact]
    public void ARelationExcerpt_IsRead()
    {
        var (findings, errors) = Read($"[{WithRelations.Replace("\"quay\": 2 }", "\"quay\": 2, \"excerpt\": \"Mary 35\" }")}]");

        Assert.Empty(errors);
        Assert.Equal("Mary 35", findings[0].Relations[0].Excerpt);
    }

    [Fact]
    public void ANotDuplicateOfThatIsNotAnArrayOfStrings_IsRejectedByPath()
    {
        var (_, notArray) = Read($"[{WithRelations.Replace("\"quay\": 2 }", "\"quay\": 2, \"notDuplicateOf\": \"@I5@\" }")}]");
        var (_, badItem) = Read($"[{WithRelations.Replace("\"quay\": 2 }", "\"quay\": 2, \"notDuplicateOf\": [ 5 ] }")}]");

        Assert.Contains("findings[0].relations[0].notDuplicateOf must be an array of strings", Assert.Single(notArray));
        Assert.Contains("findings[0].relations[0].notDuplicateOf[0] must be a non-blank string", Assert.Single(badItem));
    }

    // ---- note entries ----

    static (IReadOnlyList<DraftNote> Notes, IReadOnlyList<string> Errors) ReadNotes(string notesJson) =>
        DraftFindingReader.ReadNotes(JsonDocument.Parse(notesJson).RootElement);

    [Fact]
    public void ANoteEntry_IsReadWithItsTextCitesAndPlacement()
    {
        var (notes, errors) = ReadNotes("""
            [ { "record": "@I1@", "text": "He kept the mill.\n\nHe served as selectman.", "replace": "Nathaniel kept",
                "after": "He married", "cites": [ { "finding": "F-1", "quay": 2, "excerpt": "x", "commentary": "The roll gives his rank." } ] } ]
            """);

        Assert.Empty(errors);
        var note = Assert.Single(notes);
        Assert.Equal("He kept the mill.\n\nHe served as selectman.", note.Text);
        Assert.Equal(("Nathaniel kept", "He married"), (note.Replace, note.After));
        Assert.Equal([new DraftCite("F-1", 2, "x", "The roll gives his rank.")], note.Cites);
        Assert.False(note.IsWithdrawal);
    }

    [Fact]
    public void AWithdrawalEntry_IsReadWithItsMatchAndReason()
    {
        var (notes, errors) = ReadNotes("""[ { "record": "@F1@", "match": "Old.", "withdraw": "a duplicate" } ]""");

        Assert.Empty(errors);
        var note = Assert.Single(notes);
        Assert.True(note.IsWithdrawal);
        Assert.Equal(("Old.", "a duplicate"), (note.Match, note.Withdraw));
    }

    [Theory]
    [InlineData("\"withdraw\": \"a duplicate\"", "notes[0].match is required")]
    [InlineData("\"match\": \"Old.\", \"withdraw\": \"a duplicate\", \"text\": \"New.\"", "notes[0].withdraw deletes the note match names")]
    [InlineData("\"match\": \"Old.\", \"withdraw\": \"a duplicate\", \"after\": \"He\"", "notes[0].withdraw deletes the note match names")]
    [InlineData("\"match\": \"Old.\", \"text\": \"New.\"", "notes[0].match names the note a withdrawal deletes")]
    [InlineData("\"replace\": \"Old.\"", "notes[0].text is required")]
    [InlineData("\"text\": \"New.\", \"cites\": [ { \"quay\": 2 } ]", "notes[0].cites[0].finding is required")]
    [InlineData("\"text\": \"New.\", \"purpose\": \"biography\"", "notes[0].purpose is not a recognized field")]
    public void AMalformedNoteEntry_IsRefusedByPath(string fields, string error)
    {
        var (_, errors) = ReadNotes($"[ {{ \"record\": \"@I1@\", {fields} }} ]");

        Assert.StartsWith(error, Assert.Single(errors));
    }

    [Fact]
    public void NoNotes_ReadsAsNone_AndANonArrayIsRefused()
    {
        Assert.Equal((0, 0), (DraftFindingReader.ReadNotes(default).Notes.Count, DraftFindingReader.ReadNotes(default).Errors.Count));
        Assert.Equal("notes must be an array of note entries.", Assert.Single(ReadNotes("{}").Errors));
    }

    // ---- media entries ----

    static (IReadOnlyList<DraftMedia> Media, IReadOnlyList<string> Errors) ReadMedia(string mediaJson) =>
        DraftFindingReader.ReadMedia(JsonDocument.Parse(mediaJson).RootElement);

    [Fact]
    public void AMediaEntry_IsReadWithItsFilesLinksAndPortraitMark()
    {
        var (media, errors) = ReadMedia("""
            [ { "xref": "@NewM1@", "title": "House lots", "portrait": false,
                "files": [ { "path": "maps/lots.jpg", "mediaType": "image/jpeg", "medium": "map" } ],
                "attachTo": [ { "family": "@F1@", "title": "Salisbury lots" } ] } ]
            """);

        Assert.Empty(errors);
        var entry = Assert.Single(media);
        Assert.Equal(("@NewM1@", "House lots", false), (entry.Xref, entry.Title, entry.Portrait));
        Assert.Equal([new DraftMediaFile("maps/lots.jpg", "image/jpeg", "map", null)], entry.Files);
        Assert.Equal([new DraftMediaLink(null, "@F1@", "Salisbury lots")], entry.AttachTo);
    }

    [Fact]
    public void AMediaEntryForAHeldObject_MayOmitItsFiles()
    {
        var (media, errors) = ReadMedia("""[ { "xref": "@M3@", "portrait": true } ]""");

        Assert.Empty(errors);
        Assert.Null(Assert.Single(media).Files);
    }

    [Theory]
    [InlineData("\"xref\": \"@NewM1@\"", "media[0].files is required for a new media object")]
    [InlineData("\"xref\": \"@M3@\"", "media[0] changes nothing")]
    [InlineData("\"xref\": \"@M3@\", \"files\": []", "media[0].files must hold at least one file")]
    [InlineData("\"xref\": \"@M3@\", \"attachTo\": [ { \"person\": \"@I1@\", \"family\": \"@F1@\" } ]", "media[0].attachTo[0] links exactly one of person and family")]
    [InlineData("\"files\": [ { \"path\": \"a.jpg\" } ]", "media[0].files[0].mediaType is required")]
    [InlineData("\"xref\": \"@M3@\", \"portrait\": \"yes\"", "media[0].portrait must be true or false")]
    public void AMalformedMediaEntry_IsRefusedByPath(string fields, string error)
    {
        var (_, errors) = ReadMedia($"[ {{ {fields} }} ]");

        Assert.StartsWith(error, Assert.Single(errors));
    }
}
