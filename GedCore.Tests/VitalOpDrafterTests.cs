using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Policy;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>
/// VitalOpDrafter, driven through ChangesetDrafter: one op per distinct value of a repeatable fact, one reconciled op for a
/// single-valued fact. Findings that give different amounts of one fact are reconciled; ones that disagree are left open.
/// </summary>
public class VitalOpDrafterTests
{
    sealed class FakeLookup(Dictionary<string, ExistingFact[]>? facts = null) : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => facts?.GetValueOrDefault($"{record}|{tag}") ?? [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => null;
    }

    static DraftFinding Finding(string id, string? date, string? place, int quay = 2, string info = "primary", string tag = "BIRT") =>
        new(id, new DraftSource("Find a Grave", null, null, $"Memorial #{id}", null, "derivative", info), $"extract {id}",
            new DraftTarget("@I1@", "enrich", null),
            [new DraftFact("@I1@", tag, date, place, quay, null, null, null)]);

    static FakeLookup Holding(string date, string place, params ExistingCitation[] citations) =>
        new(new() { ["@I1@|BIRT"] = [new ExistingFact(date, place, citations)] });

    static JsonElement[] Ops(DraftResult result) =>
        [.. JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement
            .GetProperty("items").EnumerateArray().SelectMany(i => i.GetProperty("ops").EnumerateArray())];

    static IEnumerable<JsonElement> Vitals(DraftResult result) => Ops(result).Where(o => o.GetProperty("op").GetString() == "createOrUpdateVital");

    static int Citations(JsonElement op) =>
        op.TryGetProperty("citations", out var many) ? many.GetArrayLength() : op.TryGetProperty("citation", out _) ? 1 : 0;

    static DraftResult Draft(params DraftFinding[] findings) => new ChangesetDrafter(new FakeLookup()).Draft(findings);

    static DraftDecision Single(DraftResult result, string kind) => Assert.Single(result.Decisions, d => d.Kind == kind);

    // ---- findings that refine one another ----

    [Fact]
    public void FindingsThatRefineOneAnother_AreDraftedOnceWithEveryCitation()
    {
        var result = Draft(
            Finding("F-1", "14 APR 1877", "Maine", 1, "secondary"),
            Finding("F-2", "14 APR 1877", "Oakland, Maine"),
            Finding("F-3", "14 APR 1877", "Oakland, Kennebec, Maine"),
            Finding("F-4", "1877", null));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("14 APR 1877", vital.GetProperty("date").GetString());
        Assert.Equal("Oakland, Kennebec, Maine", vital.GetProperty("place").GetString());
        Assert.Equal(4, Citations(vital));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open" && d.Detail.Contains("different values"));
        var resolved = Single(result, "resolved");
        Assert.Contains("BIRT on @I1@", resolved.Detail);
        Assert.Contains("F-2 for the date", resolved.Detail);
        Assert.Contains("F-3 for the place", resolved.Detail);
        Assert.Equal(["F-1", "F-2", "F-3", "F-4"], resolved.Findings.Order());
    }

    [Fact]
    public void TheDateCanComeFromOneFindingAndThePlaceFromAnother()
    {
        var result = Draft(
            Finding("F-1", "14 APR 1877", "Maine"),
            Finding("F-2", "1877", "Oakland, Maine"));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("14 APR 1877", vital.GetProperty("date").GetString());
        Assert.Equal("Oakland, Maine", vital.GetProperty("place").GetString());
        Assert.Equal(2, Citations(vital));
        var detail = Single(result, "resolved").Detail;
        Assert.Contains("F-1 for the date (QUAY 2)", detail);
        Assert.Contains("F-2 for the place (QUAY 2)", detail);
    }

    [Theory]
    [InlineData("1877", "ABT 1877")]
    [InlineData("1877", "BEF 1880")]
    [InlineData("MAR 1877", "AFT 1870")]
    [InlineData("14 APR 1877", "BET 1875 AND 1880")]
    [InlineData("14 APR 1877", "EST 1877")]
    public void AnApproximateDate_IsAlwaysSupersededByASpecificOne(string specific, string approximate)
    {
        var result = Draft(Finding("F-1", approximate, null), Finding("F-2", specific, null));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal(specific, vital.GetProperty("date").GetString());
        Assert.Equal(2, Citations(vital));
    }

    [Fact]
    public void AnApproximateDateThatDoesNotFitTheChosenOne_IsSupersededButItsCitationIsNotAttached()
    {
        var result = Draft(Finding("F-1", "ABT 1860", null), Finding("F-2", "1 DEC 1855", null));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("1 DEC 1855", vital.GetProperty("date").GetString());
        Assert.Equal(1, Citations(vital));
        var open = Single(result, "open");
        Assert.Contains("F-1's ABT 1860", open.Detail);
        Assert.Equal(["F-1"], open.Findings);
    }

    [Fact]
    public void AFactNotAttached_DoesNotForceAVerificationNote()
    {
        var result = Draft(Finding("F-1", "ABT 1860", null, 1, "secondary"), Finding("F-2", "1 DEC 1855", null));

        Assert.DoesNotContain(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateNote");
    }

    [Fact]
    public void TheSameApproximateDateTwice_IsOneFact()
    {
        var result = Draft(Finding("F-1", "ABT 1855", null), Finding("F-2", "ABT 1855", null));

        Assert.Equal(2, Citations(Assert.Single(Vitals(result))));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    [Fact]
    public void PaddingAndCaseDoNotMakeDatesDiffer()
    {
        var result = Draft(Finding("F-1", "05 Apr 1877", null), Finding("F-2", "5 APR 1877", null));

        Assert.Equal(2, Citations(Assert.Single(Vitals(result))));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    // ---- findings that disagree ----

    [Fact]
    public void InconsistentDates_AreLeftOpenNamingTheRecommendedWinnerAndEveryValue()
    {
        var result = Draft(
            Finding("F-1", "15 OCT 1987", null, 1, "secondary"),
            Finding("F-2", "24 OCT 1987", null, 2),
            Finding("F-3", "31 OCT 1987", null, 1, "secondary"));

        Assert.Empty(Vitals(result));
        var open = Single(result, "open");
        Assert.Contains("3 different values", open.Detail);
        Assert.Contains("15 OCT 1987 (F-1; QUAY 1)", open.Detail);
        Assert.Contains("24 OCT 1987 (F-2; QUAY 2)", open.Detail);
        Assert.Contains("31 OCT 1987 (F-3; QUAY 1)", open.Detail);
        Assert.Contains("recommended F-2 (24 OCT 1987, QUAY 2)", open.Detail);
    }

    [Fact]
    public void TheRecommendationBreaksAQuayTieByTheBetterSource()
    {
        var derivative = Finding("F-1", "15 OCT 1987", null, 1);
        var original = Finding("F-2", "24 OCT 1987", null, 1) with
        {
            Source = new DraftSource("Register", null, null, "p. 4", null, "original", "primary"),
        };

        var result = Draft(derivative, original);

        Assert.Contains("recommended F-2", Single(result, "open").Detail);
    }

    [Fact]
    public void InconsistentPlaces_AreLeftOpenEvenWhenTheDatesAgree()
    {
        var result = Draft(Finding("F-1", "14 APR 1877", "Salem, Essex"), Finding("F-2", "14 APR 1877", "Lynn, Essex"));

        Assert.Empty(Vitals(result));
        Assert.Contains("different values", Single(result, "open").Detail);
    }

    [Fact]
    public void TwoDifferentApproximateDates_AreLeftOpen()
    {
        var result = Draft(Finding("F-1", "ABT 1855", null), Finding("F-2", "BEF 1860", null));

        Assert.Empty(Vitals(result));
        Single(result, "open");
    }

    [Fact]
    public void ANameWithAnExtraGivenName_IsNotReconciledBySpecificity()
    {
        var first = Finding("F-1", null, null, tag: "NAME") with { Facts = [new DraftFact("@I1@", "NAME", null, null, 2, null, null, null, "Barbara /Morrill/")] };
        var second = Finding("F-2", null, null, tag: "NAME") with { Facts = [new DraftFact("@I1@", "NAME", null, null, 2, null, null, null, "Barbara N. /Morrill/")] };

        var result = Draft(first, second);

        Assert.Empty(Vitals(result));
        Assert.Contains("2 different values", Single(result, "open").Detail);
    }

    [Fact]
    public void RepeatableFactsAreNotReconciled()
    {
        var result = Draft(Finding("F-1", "1900", "Salem", tag: "CENS"), Finding("F-2", "1910", "Salem", tag: "CENS"));

        Assert.Equal(2, Vitals(result).Count());
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "resolved");
    }

    // ---- the value the tree already holds ----

    [Fact]
    public void ATreeValueThatSaysMore_IsKeptAndOnlyTheCitationIsAdded()
    {
        var lookup = Holding("14 APR 1877", "Oakland, Kennebec, Maine");

        var result = new ChangesetDrafter(lookup).Draft([Finding("F-1", "1877", "Maine")]);

        Assert.Empty(Vitals(result));
        var citation = Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateCitation");
        Assert.Equal("14 APR 1877", citation.GetProperty("match").GetProperty("date").GetString());
        Assert.Equal("Oakland, Kennebec, Maine", citation.GetProperty("match").GetProperty("place").GetString());
        Assert.Contains("no improvement", Single(result, "resolved").Detail);
    }

    [Fact]
    public void ATreeValueThatSaysLess_IsReplacedByTheMoreSpecificFinding()
    {
        var result = new ChangesetDrafter(Holding("1877", "Maine")).Draft([Finding("F-1", "14 APR 1877", "Oakland, Maine")]);

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("14 APR 1877", vital.GetProperty("date").GetString());
        Assert.Equal("Oakland, Maine", vital.GetProperty("place").GetString());
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "resolved");
    }

    [Fact]
    public void ATreeDateThatSaysMore_IsKeptWhileTheFindingsBetterPlaceIsWritten()
    {
        var result = new ChangesetDrafter(Holding("14 APR 1877", "Maine")).Draft([Finding("F-1", "1877", "Oakland, Maine")]);

        var vital = Assert.Single(Vitals(result));
        Assert.False(vital.TryGetProperty("date", out _));
        Assert.Equal("Oakland, Maine", vital.GetProperty("place").GetString());
        Assert.Contains("a more specific date", Single(result, "resolved").Detail);
    }

    [Fact]
    public void AFindingThatContradictsTheTree_StillWritesItsValue()
    {
        var result = new ChangesetDrafter(Holding("15 APR 1877", "Maine")).Draft([Finding("F-1", "14 APR 1877", "Maine")]);

        Assert.Equal("14 APR 1877", Assert.Single(Vitals(result)).GetProperty("date").GetString());
    }

    [Fact]
    public void AnApproximateFindingNeverReplacesASpecificTreeDate()
    {
        var result = new ChangesetDrafter(Holding("14 APR 1877", "Maine")).Draft([Finding("F-1", "ABT 1877", null)]);

        Assert.Empty(Vitals(result));
        Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateCitation");
    }

    [Fact]
    public void ASpecificFindingReplacesAnApproximateTreeDate()
    {
        var result = new ChangesetDrafter(Holding("ABT 1877", "Maine")).Draft([Finding("F-1", "1877", null)]);

        Assert.Equal("1877", Assert.Single(Vitals(result)).GetProperty("date").GetString());
    }

    [Fact]
    public void AFindingEqualToTheTree_IsStillAnOrdinaryUpdate()
    {
        var result = new ChangesetDrafter(Holding("14 APR 1877", "Maine")).Draft([Finding("F-1", "14 APR 1877", "Maine")]);

        Assert.Single(Vitals(result));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "resolved");
    }

    [Theory]
    [InlineData("14 APR 1877", "Edinburg, Christian, Illinois")]
    [InlineData(null, "Edinburg,  Christian Co., Illinois.")]
    [InlineData("1877", "edinburg, christian parish, illinois")]
    public void APlaceDifferingOnlyByCountyOrPunctuation_IsCitedNotWritten(string? date, string place)
    {
        var lookup = Holding("14 APR 1877", "Edinburg, Christian County, Illinois");

        var result = new ChangesetDrafter(lookup).Draft([Finding("F-1", date, place)]);

        Assert.Empty(Vitals(result));
        var citation = Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateCitation");
        Assert.Equal("Edinburg, Christian County, Illinois", citation.GetProperty("match").GetProperty("place").GetString());
        Assert.Contains("no improvement", Single(result, "resolved").Detail);
    }

    [Fact]
    public void PlacesDifferingOnlyByAHyphen_AreOneValueWithBothCitations()
    {
        var result = Draft(
            Finding("F-1", null, "Angelus Rosedale Cemetery, Los Angeles, California", tag: "BURI"),
            Finding("F-2", null, "Angelus-Rosedale Cemetery, Los Angeles, California", tag: "BURI"));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal(2, Citations(vital));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    [Fact]
    public void ADifferentTown_IsStillAConflict()
    {
        var result = Draft(
            Finding("F-1", null, "Edinburg, Christian County, Illinois"),
            Finding("F-2", null, "Taylorville, Christian County, Illinois"));

        Assert.Empty(Vitals(result));
        Assert.Contains("different values", Single(result, "open").Detail);
    }

    [Fact]
    public void TheCitationsTheTreeAlreadyHolds_AreRestatedOnACitationOnlyOp()
    {
        var lookup = Holding("14 APR 1877", "Maine", new ExistingCitation("@S1@", "Memorial #0", null, 2));

        var result = new ChangesetDrafter(lookup).Draft([Finding("F-1", "1877", null)]);

        var citation = Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateCitation");
        Assert.Equal(1, citation.TryGetProperty("citations", out var many) ? many.GetArrayLength() : 1);
    }

    // ---- an event no record dates or places ----

    const string FamilyDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Hiram /Test/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Test/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        0 TRLR
        """;

    static DraftFinding Married(string id, string? date = null) =>
        Finding(id, date, null) with { Facts = [new DraftFact("@F1@", "MARR", date, null, 2, null, null, null, date is null ? "Y" : null)] };

    static FakeLookup HoldingMarriage(string? date) =>
        new(new() { ["@F1@|MARR"] = [new ExistingFact(date, null, [], "")] });

    [Fact]
    public void AMarriageNoRecordDatesOrPlaces_IsWrittenAsMarrY_WithItsCitation()
    {
        var result = Draft(Married("F-1"));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("Y", vital.GetProperty("value").GetString());
        Assert.False(vital.TryGetProperty("date", out _));
        Assert.Equal(1, Citations(vital));
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(FamilyDocument), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var marriage = Assert.Single(GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@F1@"].ChildrenByTag("MARR"));
        Assert.Equal("Y", marriage.Value);
        Assert.Single(marriage.ChildrenByTag("SOUR"));
    }

    [Fact]
    public void AMarriageTheTreeAlreadyDates_OnlyGainsTheCitation()
    {
        var result = new ChangesetDrafter(HoldingMarriage("1825")).Draft([Married("F-1")]);

        Assert.Empty(Vitals(result));
        var op = Assert.Single(Ops(result));
        Assert.Equal("createOrUpdateCitation", op.GetProperty("op").GetString());
        Assert.Equal("1825", op.GetProperty("match").GetProperty("date").GetString());
    }

    [Fact]
    public void AHeldMarriageWithNeitherDateNorPlace_IsMarkedY()
    {
        var result = new ChangesetDrafter(HoldingMarriage(null)).Draft([Married("F-1")]);

        Assert.Equal("Y", Assert.Single(Vitals(result)).GetProperty("value").GetString());
    }

    [Fact]
    public void AnUndatedMarriageBesideADatedOne_IsOneDatedMarriageWithBothCitations()
    {
        var result = Draft(Married("F-1"), Married("F-2", "1825"));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("1825", vital.GetProperty("date").GetString());
        Assert.False(vital.TryGetProperty("value", out _));
        Assert.Equal(2, Citations(vital));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    // ---- names ----

    static DraftFinding Named(string id, string name, int quay = 2) =>
        Finding(id, null, null, quay, "primary", "NAME") with
        {
            Facts = [new DraftFact("@I1@", "NAME", null, null, quay, null, null, null, name)],
        };

    [Theory]
    [InlineData("William /Morrill/", "Bill /Morrill/", "William /Morrill/")]
    [InlineData("Bill /Morrill/", "William /Morrill/", "William /Morrill/")]
    [InlineData("William H. /Morrill/", "Bill H. /Morrill/", "William H. /Morrill/")]
    [InlineData("Bill /MORRILL/", "william /Morrill/", "william /Morrill/")]
    public void AFormalName_ReplacesItsKnownNickname(string first, string second, string expected)
    {
        var result = Draft(Named("F-1", first), Named("F-2", second));

        var vital = Assert.Single(Vitals(result));
        Assert.Equal(expected, vital.GetProperty("value").GetString());
        Assert.Equal(2, Citations(vital));
        Assert.Contains("for the name", Single(result, "resolved").Detail);
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    [Theory]
    [InlineData("William /Morrill/", "Bob /Morrill/")]
    [InlineData("William /Morrill/", "Bill /Smith/")]
    [InlineData("William H. /Morrill/", "Bill /Morrill/")]
    [InlineData("William /Morrill/ Jr", "Bill /Morrill/ Sr")]
    [InlineData("William /Morrill/", "Wilbur /Morrill/")]
    [InlineData("Barbara /Morrill/", "Barbara N. /Morrill/")]
    public void NamesThatAreNotANicknamePair_AreLeftOpen(string first, string second)
    {
        var result = Draft(Named("F-1", first), Named("F-2", second));

        Assert.Empty(Vitals(result));
        Assert.Contains("2 different values", Single(result, "open").Detail);
    }

    [Fact]
    public void TheSameNameFromTwoFindings_IsOneFactWithBothCitations()
    {
        var result = Draft(Named("F-1", "Barbara N. /Morrill/"), Named("F-2", "Barbara N /Morrill/"));

        Assert.Equal(2, Citations(Assert.Single(Vitals(result))));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    [Fact]
    public void ANicknameConflictRecommendsTheBetterGradedName()
    {
        var result = Draft(Named("F-1", "William /Morrill/", 1), Named("F-2", "Bob /Morrill/", 2));

        Assert.Contains("recommended F-2 (Bob /Morrill/, QUAY 2)", Single(result, "open").Detail);
    }

    [Fact]
    public void ANameWithoutASlashedSurname_IsOnlyEverTheSameOrDifferent()
    {
        var result = Draft(Named("F-1", "William Morrill"), Named("F-2", "Bill Morrill"));

        Assert.Empty(Vitals(result));
        Single(result, "open");
    }

    [Fact]
    public void AReconciledNameDraft_IsAcceptedByTheApplier()
    {
        var result = Draft(Named("F-1", "William /Test/"), Named("F-2", "Bill /Test/"));

        var applied = DryRun(result);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    // ---- accepted by the applier ----

    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Hiram /Test/
        1 SEX M
        1 BIRT
        2 DATE 14 APR 1877
        2 PLAC Oakland, Kennebec, Maine
        0 TRLR
        """;

    static ApplyResult DryRun(DraftResult result) =>
        ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: true);

    [Fact]
    public void AnOccupationOnTheYearOfAnother_IsAddedBesideIt()
    {
        const string yeoman = "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Hiram /Test/\n1 OCCU yeoman\n2 DATE 1783\n0 TRLR\n";
        var finding = Finding("F-1", "1783", null, tag: "OCCU");
        finding = finding with { Facts = [finding.Facts[0] with { Value = "husbandman" }] };
        var lookup = new FakeLookup(new() { ["@I1@|OCCU"] = [new ExistingFact("1783", null, [], "yeoman")] });

        var result = new ChangesetDrafter(lookup).Draft([finding]);
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(yeoman), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var occupations = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("OCCU");
        Assert.Equal(["yeoman", "husbandman"], occupations.Select(o => o.Value));
    }

    [Fact]
    public void AnOccupationWithAYearAndPlace_IsAppliedAsOneDatedOccupation()
    {
        var finding = Finding("F-1", "1783", "Salisbury, Essex, Massachusetts", tag: "OCCU");
        finding = finding with { Facts = [finding.Facts[0] with { Value = "husbandman" }] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var occupation = Assert.Single(GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("OCCU"));
        Assert.Equal(("husbandman", "1783", "Salisbury, Essex, Massachusetts"),
            (occupation.Value, occupation.FirstChild("DATE")?.Value, occupation.FirstChild("PLAC")?.Value));
    }

    static DraftFinding Occupation(string id, string value, string date, string? place = null)
    {
        var finding = Finding(id, date, place, tag: "OCCU");
        return finding with { Facts = [finding.Facts[0] with { Value = value }] };
    }

    static GedRecord[] OccupationsAfter(string document, DraftResult result)
    {
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return [.. GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("OCCU")];
    }

    [Fact]
    public void DatingTwoUndatedOccupations_UpdatesEachInPlace()
    {
        const string undated = "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Hiram /Test/\n1 OCCU yeoman\n1 OCCU husbandman\n0 TRLR\n";
        var lookup = new FakeLookup(new() { ["@I1@|OCCU"] = [new ExistingFact(null, null, [], "yeoman"), new ExistingFact(null, null, [], "husbandman")] });

        var result = new ChangesetDrafter(lookup).Draft([Occupation("F-1", "yeoman", "1779"), Occupation("F-2", "husbandman", "1790")]);

        var vitals = Vitals(result).ToList();
        Assert.Equal(["yeoman", "husbandman"], vitals.Select(v => v.GetProperty("match").GetProperty("value").GetString()));
        Assert.All(vitals, v => Assert.False(v.TryGetProperty("mode", out _)));
        Assert.Equal([("yeoman", "1779"), ("husbandman", "1790")],
            OccupationsAfter(undated, result).Select(o => (o.Value, o.FirstChild("DATE")?.Value)));
    }

    [Fact]
    public void DatingAnUndatedOccupation_KeepsTheMoreDetailedPlaceItHolds()
    {
        const string undated = "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Hiram /Test/\n1 OCCU yeoman\n2 PLAC Salisbury, Essex, Massachusetts\n0 TRLR\n";
        var lookup = new FakeLookup(new() { ["@I1@|OCCU"] = [new ExistingFact(null, "Salisbury, Essex, Massachusetts", [], "yeoman")] });

        var result = new ChangesetDrafter(lookup).Draft([Occupation("F-1", "yeoman", "1779", "Massachusetts")]);

        var occupation = Assert.Single(OccupationsAfter(undated, result));
        Assert.Equal(("1779", "Salisbury, Essex, Massachusetts"), (occupation.FirstChild("DATE")?.Value, occupation.FirstChild("PLAC")?.Value));
    }

    [Theory]
    [InlineData("1790", null)]
    [InlineData(null, "Amesbury, Essex, Massachusetts")]
    public void AnUndatedOccupationThatValueCannotNameAlone_IsNotDated(string? otherDate, string? heldPlace)
    {
        ExistingFact[] held = otherDate is null
            ? [new ExistingFact(null, heldPlace, [], "yeoman")]
            : [new ExistingFact(null, null, [], "yeoman"), new ExistingFact(otherDate, null, [], "yeoman")];

        var result = new ChangesetDrafter(new FakeLookup(new() { ["@I1@|OCCU"] = held }))
            .Draft([Occupation("F-1", "yeoman", "1779", "Salisbury, Essex, Massachusetts")]);

        var vital = Assert.Single(Vitals(result));
        Assert.Equal("add", vital.GetProperty("mode").GetString());
    }

    [Fact]
    public void ACitationOnlyResolution_IsAcceptedByTheApplier()
    {
        var result = new ChangesetDrafter(Holding("14 APR 1877", "Oakland, Kennebec, Maine")).Draft([Finding("F-1", "1877", "Maine")]);

        var applied = DryRun(result);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Fact]
    public void AReconciledSetOfFindings_IsAcceptedByTheApplier()
    {
        var result = new ChangesetDrafter(Holding("14 APR 1877", "Oakland, Kennebec, Maine")).Draft([
            Finding("F-1", "1877", "Maine"), Finding("F-2", "ABT 1877", null), Finding("F-3", "14 APR 1877", "Oakland, Kennebec, Maine")]);

        var applied = DryRun(result);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    // ---- facts drafted from one finding ----

    static DraftFinding SourcedFinding(string id, DraftSource source, string extract, IReadOnlyList<DraftFact> facts) =>
        DraftTestSupport.Finding(id, source, extract, facts);

    [Fact]
    public void DatesAreWrittenInUppercaseGedcomForm()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", Memorial(), "x", [Fact("DEAT", "26 Mar 2013", null, 2)])]);

        Assert.Equal("26 MAR 2013", Ops(result)[0].GetProperty("date").GetString());
    }

    [Fact]
    public void TheSameFactFromTwoFindings_BecomesOneOpWithBothCitations()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            SourcedFinding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1 JAN 1900", "Salem", 2)]),
            SourcedFinding("F-2", new DraftSource("County Register", null, null, "p. 4", null, "original", "primary"), "y",
                [Fact("DEAT", "1 JAN 1900", "Salem", 3)])]);

        var vital = Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateVital");
        Assert.Equal(2, vital.GetProperty("citations").GetArrayLength());
    }

    [Fact]
    public void ConflictingValuesForOneFact_AreLeftOpenNotGuessed()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            SourcedFinding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1 JAN 1900", null, 2)]),
            SourcedFinding("F-2", Memorial("Memorial #2"), "y", [Fact("DEAT", "2 JAN 1900", null, 2)])]);

        Assert.DoesNotContain(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateVital");
        Assert.Single(result.Decisions, d => d.Kind == "open" && d.Detail.Contains("2 different values"));
    }

    [Fact]
    public void TwoDifferentDeathFacts_AreStillLeftOpen()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2), Fact("DEAT", "1901", null, 2)])]);

        Assert.Empty(Ops(result));
        Assert.Single(result.Decisions, d => d.Kind == "open");
    }

    [Fact]
    public void ANameChange_IsCompiledAsATextValue()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", Memorial(), "x", [Text("NAME", "Ralph /Morrill/", 2)])]);

        var op = Ops(result)[0];
        Assert.Equal("NAME", op.GetProperty("fact").GetString());
        Assert.Equal("Ralph /Morrill/", op.GetProperty("value").GetString());
    }

    [Fact]
    public void TwoDifferentNames_AreLeftOpen()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", Memorial(), "x", [Text("NAME", "Ralph /Morrill/", 2), Text("NAME", "Rafe /Morrill/", 2)])]);

        Assert.Empty(Ops(result));
        Assert.Single(result.Decisions, d => d.Kind == "open" && d.Detail.Contains("NAME on @I1@"));
    }

    [Fact]
    public void AFactWithSubstructures_IsAddedWithThem()
    {
        var pension = Fact("EVEN", "24 JUL 1890", "Wisconsin") with { Substructures = [new DraftSubstructure("TYPE", "Pension Application")] };
        var service = Fact("EVEN", "BET 1861 AND 1865", "Wisconsin") with { Substructures = [new DraftSubstructure("TYPE", "Military Service")] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", new DraftSource("Pensions", null, null, "file 1", null, "original", "primary"), "x", [pension, service])]);

        var ops = Ops(result);
        Assert.All(ops, o => Assert.Equal("add", o.GetProperty("mode").GetString()));
        Assert.Equal(["Pension Application", "Military Service"],
            ops.Select(o => o.GetProperty("substructures")[0].GetProperty("value").GetString()));
        AssertAppliesToDeathDocument(result);
    }

    [Fact]
    public void ReplacedCitations_IsPassedToTheOp()
    {
        var replacing = Fact("DEAT", "1874", null) with { ReplacedCitations = "drop" };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", new DraftSource("Register", null, null, "p. 2", null, "original", "primary"), "x", [replacing])]);

        Assert.Equal("drop", Ops(result)[0].GetProperty("replacedCitations").GetString());
        AssertAppliesToDeathDocument(result);
    }

    [Fact]
    public void KeepIsTheDefaultDisposition_AndIsNotWritten()
    {
        var keeping = Fact("DEAT", "1874", null) with { ReplacedCitations = "keep" };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", new DraftSource("Register", null, null, "p. 2", null, "original", "primary"), "x", [keeping])]);

        Assert.False(Ops(result)[0].TryGetProperty("replacedCitations", out _));
    }

    const string DeathDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Hiram /Test/
        1 SEX M
        1 DEAT
        2 DATE 1873
        2 SOUR @S1@
        3 PAGE old page
        1 NOTE Old note text.
        0 @S1@ SOUR
        1 TITL Memorial Index
        0 TRLR
        """;

    static void AssertAppliesToDeathDocument(DraftResult result)
    {
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(DeathDocument), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: true);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    // ---- repeatable facts ----

    [Fact]
    public void SeveralCensusFactsOnOnePerson_AreEachAddedAsAnInstance()
    {
        var facts = new[] { Fact("CENS", "1900", "Salem", 2), Fact("CENS", "1910", "Salem", 2), Fact("CENS", "1920", "Lynn", 2) };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([SourcedFinding("F-1", Memorial(), "x", facts)]);

        var ops = Ops(result);
        Assert.Equal(["1900", "1910", "1920"], ops.Select(o => o.GetProperty("date").GetString()));
        Assert.All(ops, o => Assert.Equal("add", o.GetProperty("mode").GetString()));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "open");
    }

    [Fact]
    public void ARepeatableFactNobodyHolds_IsAdded_SoItSurvivesAnotherChangesetAddingThatTag()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [SourcedFinding("F-1", Memorial(), "x", [Fact("CENS", "1900", "Maine", 1)])]);

        Assert.Equal("add", Ops(result)[0].GetProperty("mode").GetString());
        Assert.False(Ops(result)[0].TryGetProperty("match", out _));
    }

    [Fact]
    public void ARepeatableFactGivenAsAYear_UpdatesTheOneHeldInstanceInThatYear_KeepingItsFullDate()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|CENS"] = [Held("01 JUN 1900"), Held("1910")] });

        var result = new ChangesetDrafter(lookup).Draft([SourcedFinding("F-1", Memorial(), "x", [Fact("CENS", "1900", "Maine", 1)])]);

        var op = Ops(result)[0];
        Assert.Equal("01 JUN 1900", op.GetProperty("match").GetProperty("date").GetString());
        Assert.Equal("01 JUN 1900", op.GetProperty("date").GetString());
        Assert.False(op.TryGetProperty("mode", out _));
    }

    [Fact]
    public void ARepeatableFactBesideAnotherDate_IsAdded()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|CENS"] = [Held("1900", "Salem")] });

        var result = new ChangesetDrafter(lookup).Draft([SourcedFinding("F-1", Memorial(), "x", [Fact("CENS", "1910", "Salem", 2)])]);

        Assert.Equal("add", Ops(result)[0].GetProperty("mode").GetString());
    }

    [Fact]
    public void ARepeatableFactOnADateTheRecordHolds_UpdatesThatInstanceByMatch()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|CENS"] = [Held("1900"), Held("1910")] });

        var result = new ChangesetDrafter(lookup).Draft([SourcedFinding("F-1", Memorial(), "x", [Fact("CENS", "1910", "Salem", 2)])]);

        var op = Ops(result)[0];
        Assert.Equal("1910", op.GetProperty("match").GetProperty("date").GetString());
        Assert.False(op.TryGetProperty("mode", out _));
    }

    [Fact]
    public void RepeatedCensusFacts_PassTheAppliersOverwriteGuard()
    {
        const string document = """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Hiram /Test/
            1 SEX M
            1 CENS
            2 DATE 1900
            2 PLAC Salem
            0 TRLR
            """;
        var lookup = new FakeLookup(facts: new() { ["@I1@|CENS"] = [Held("1900", "Salem")] });
        var facts = new[] { Fact("CENS", "1900", "Salem, Essex", 2), Fact("CENS", "1910", "Salem", 2), Fact("CENS", "1920", "Lynn", 2) };

        var drafted = new ChangesetDrafter(lookup).Draft([SourcedFinding("F-1", Memorial(), "x", facts)]);
        var applied = ChangesetApplier.Run(
            Encoding.UTF8.GetBytes(document), Changeset.Parse(drafted.Changeset!.ToJsonString()), [1], dryRun: true);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    // ---- citations the record already holds ----

    [Fact]
    public void ANewPageForASourceTheFactAlreadyCites_StatesTheOldCitationAgain()
    {
        var lookup = new DraftTestSupport.FakeLookup(
            sources: new() { ["Find a Grave"] = "@S1@" },
            facts: new() { ["@I1@|DEAT"] = [new ExistingFact(null, null, [new ExistingCitation("@S1@", "Memorial #0", "old text", 2)])] });

        var result = new ChangesetDrafter(lookup).Draft(
            [SourcedFinding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1 JAN 1900", null, 2)])]);

        var citations = Ops(result)[0].GetProperty("citations");
        Assert.Equal(["Memorial #1", "Memorial #0"], citations.EnumerateArray().Select(c => c.GetProperty("page").GetString()));
        Assert.False(citations[1].TryGetProperty("dataText", out _));
        Assert.Single(result.Decisions, d => d.Kind == "kept-citation");
    }

    [Fact]
    public void TheSamePageAsTheExistingCitation_IsLeftToUpdateIt()
    {
        var lookup = new DraftTestSupport.FakeLookup(
            sources: new() { ["Find a Grave"] = "@S1@" },
            facts: new() { ["@I1@|DEAT"] = [new ExistingFact(null, null, [new ExistingCitation("@S1@", "Memorial #1", null, 2)])] });

        var result = new ChangesetDrafter(lookup).Draft(
            [SourcedFinding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1 JAN 1900", null, 2)])]);

        Assert.True(Ops(result)[0].TryGetProperty("citations", out _));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == "kept-citation");
    }
}
