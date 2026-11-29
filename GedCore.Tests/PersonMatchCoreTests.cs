using System.Text;
using GedCore.Matching;

namespace GedCore.Tests;

// ---------------------------------------------------------------------------
// Direct coverage of GedCore.Matching.PersonMatchCore -- the neutral engine
// PersonMatcherTests already exercises exhaustively through the
// GedFire.Match.PersonMatcher adapter. GedCore.Apply's duplicate detector
// calls this engine directly, with no GedIndividual/MatchIndex in the
// picture; these tests prove the engine itself works from the bare neutral
// PersonMatchCandidate shape a non-GedFire caller would build.
// ---------------------------------------------------------------------------

public class PersonMatchCoreTests
{
    static NicknameDirectory Nicknames() =>
        new(new MemoryStream(Encoding.UTF8.GetBytes("""{ "male": {}, "female": {} }""")));

    static PersonMatchCandidate Candidate(
        string id, string surname, string given, int? birthYear = null, bool? isMale = null, string? father = null) =>
        new(id, $"{given} {surname}", PersonNameNormalizer.Normalize(surname), PersonNameNormalizer.Normalize(given), isMale,
            birthYear is null ? null : new PersonMatchEvent(birthYear, null), null,
            father is null ? null : new PersonMatchParents(PersonNameNormalizer.Normalize(father), null), []);

    static PersonMatchCandidate MarriedTo(string id, string surname, string given, string spouse) =>
        Candidate(id, surname, given, isMale: false) with
        {
            Marriages = [new PersonMatchMarriage(PersonNameNormalizer.Normalize(spouse), null, null)],
        };

    static IReadOnlyList<string> Ids(PersonMatchOutcome outcome) => [.. outcome.Matches.Select(m => m.Id)];

    static PersonMatchOutcome DuplicateCheckWithSpouse(string candidateSpouse, string hintSpouse) =>
        new PersonMatchCore().Match([MarriedTo("@I1@", "Clapp", "Mary", candidateSpouse)], "Mary Unknown",
            new MatchHints(Spouse: new SpouseHint(hintSpouse)), Nicknames(), forDuplicateDetection: true);

    [Fact]
    public void ExactUniqueMatch_ReturnsSingle()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("id-1", "Morrill", "Frederick") };
        var outcome = new PersonMatchCore().Match(candidates, "Frederick Morrill", null, Nicknames());

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.Equal("id-1", outcome.Matches[0].Id);
        Assert.Equal(1, outcome.TotalMatches);
    }

    [Theory]
    [InlineData(1880, 100.0, PersonMatchType.Single)]
    [InlineData(1881, 93.333333333333, PersonMatchType.Single)]
    [InlineData(1882, 86.666666666667, PersonMatchType.Candidates)]
    [InlineData(1883, 80.0, PersonMatchType.Candidates)]
    public void LoneCandidate_RequiresTheSingleMatchScoreFloor(
        int birthYear, double expectedScore, PersonMatchType expectedType)
    {
        var candidate = Candidate("synthetic", "Ashcombe", "Frederick", birthYear: 1880);

        var outcome = new PersonMatchCore().Match(
            [candidate], "Frederick Ashcombe", new MatchHints(Birth: new EventHint(birthYear)), Nicknames());

        Assert.Equal(expectedType, outcome.PersonMatchType);
        Assert.Equal(expectedScore, Assert.Single(outcome.Matches).FinalScore, 6);
        Assert.Equal("synthetic", outcome.Matches[0].Id);
        Assert.Equal(1, outcome.TotalMatches);
        Assert.False(outcome.Truncated);
        Assert.Empty(outcome.Suggestions);
    }

    [Fact]
    public void LoneCandidate_ExactlyAtTheScoreFloor_ReturnsSingle()
    {
        var candidate = Candidate("synthetic", "Ashcombe", "Frederick") with
        {
            Marriages = [new PersonMatchMarriage("CLARA BELLWICK", 1900, "MAPLEFORD")],
        };
        var hints = new MatchHints(Spouse: new SpouseHint("Clara Bellwick", new EventHint(1903, "Mapleford")));

        var outcome = new PersonMatchCore().Match([candidate], "Frederick Ashcombe", hints, Nicknames());

        Assert.Equal(90.0, Assert.Single(outcome.Matches).FinalScore);
        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
    }

    [Fact]
    public void CappingTwoTiedCandidatesToOne_DoesNotProduceASingleMatch()
    {
        var candidate = Candidate("synthetic", "Ashcombe", "Frederick");

        var outcome = new PersonMatchCore().Match(
            [candidate, candidate with { Id = "other" }], "Frederick Ashcombe", null, Nicknames(), maxResults: 1);

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.Single(outcome.Matches);
        Assert.Equal(2, outcome.TotalMatches);
        Assert.True(outcome.Truncated);
    }

    [Fact]
    public void ExactTie_ReturnsCandidates()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            Candidate("id-1", "Morrill", "Frederick"),
            Candidate("id-2", "Morrill", "Frederick"),
        };
        var outcome = new PersonMatchCore().Match(candidates, "Frederick Morrill", null, Nicknames());

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.Equal(2, outcome.Matches.Count);
        Assert.Equal(2, outcome.TotalMatches);
        // Id is the final tiebreak once display name also ties.
        Assert.Equal(["id-1", "id-2"], outcome.Matches.Select(m => m.Id));
    }

    [Fact]
    public void WhollyUnrelatedQuery_ReturnsNone()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("id-1", "Morrill", "Frederick") };
        var outcome = new PersonMatchCore().Match(candidates, "Zzqxvw Bbdfgh", null, Nicknames());

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
        Assert.Equal(0, outcome.TotalMatches);
        Assert.Empty(outcome.Matches);
    }

    [Fact]
    public void SexHint_AloneIsNotComparableEvidenceForDuplicateDetection()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("same-sex", "Smith", "Xvqz", isMale: true) };
        var outcome = new PersonMatchCore().Match(
            candidates, "Xvqz Smith", new MatchHints(IsMale: true), Nicknames(), forDuplicateDetection: true);

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
    }

    [Fact]
    public void SexHint_ScoresTheSameForDuplicateDetection()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            Candidate("b-unrecorded", "Smith", "Xvqz", birthYear: 1800, isMale: null),
            Candidate("c-matches", "Smith", "Xvqz", birthYear: 1800, isMale: true),
        };
        var hints = new MatchHints(Birth: new EventHint(Year: 1800), IsMale: true);

        var search = new PersonMatchCore().Match(candidates, "Xvqz Smith", hints, Nicknames());
        var duplicates = new PersonMatchCore().Match(candidates, "Xvqz Smith", hints, Nicknames(), forDuplicateDetection: true);

        Assert.Equal(search.Matches.Select(m => (m.Id, m.FinalScore)), duplicates.Matches.Select(m => (m.Id, m.FinalScore)));
    }

    [Fact]
    public void MaxResults_CapsListWithoutChangingTotalOrClassification()
    {
        var candidates = Enumerable.Range(1, 10)
            .Select(i => Candidate($"id-{i:D2}", "Doe", "Jane"))
            .ToList();
        var outcome = new PersonMatchCore().Match(candidates, "Jane Doe", null, Nicknames(), maxResults: 3);

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.Equal(3, outcome.Matches.Count);
        Assert.Equal(10, outcome.TotalMatches);
        Assert.True(outcome.Truncated);
    }

    [Fact]
    public void MaxResults_Null_ReturnsWholeRecallSet()
    {
        var candidates = Enumerable.Range(1, 10)
            .Select(i => Candidate($"id-{i:D2}", "Doe", "Jane"))
            .ToList();
        var outcome = new PersonMatchCore().Match(candidates, "Jane Doe", null, Nicknames(), maxResults: null);

        Assert.Equal(10, outcome.Matches.Count);
        Assert.False(outcome.Truncated);
    }

    [Fact]
    public void SuggestionBand_OffersCloseSpellingReason()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("id-1", "Smith", "John") };
        var outcome = new PersonMatchCore().Match(candidates, "Xvqz Smith", null, Nicknames());

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
        var suggestion = Assert.Single(outcome.Suggestions);
        Assert.Equal("id-1", suggestion.Id);
        Assert.Equal(SuggestionReason.CloseSpelling, suggestion.Reason);
        Assert.InRange(suggestion.Score, 55.0, 69.0);
    }

    [Fact]
    public void Candidate_UnknownSurname_RanksBelowAnExactNameEvenWithBetterHints()
    {
        var people = new[] { Candidate("@I1@", "Unknown", "Mary", birthYear: 1850), Candidate("@I2@", "Smith", "Mary", birthYear: 1900) };
        var hints = new MatchHints(Birth: new EventHint(1850, null));

        var outcome = new PersonMatchCore().Match(people, "Mary Smith", hints, Nicknames());

        Assert.Equal(["@I2@", "@I1@"], Ids(outcome));
    }

    [Fact]
    public void Candidate_UnknownSurname_HintsDecideAmongWildcardCandidates()
    {
        var people = new[] { Candidate("@I1@", "Unknown", "Mary", birthYear: 1900), Candidate("@I2@", "Unknown", "Mary", birthYear: 1850) };

        var outcome = new PersonMatchCore().Match(
            people, "Mary Smith", new MatchHints(Birth: new EventHint(1850, null)), Nicknames());

        Assert.Equal(["@I2@", "@I1@"], Ids(outcome));
    }

    [Fact]
    public void DuplicateDetection_UnknownPartWithoutAgreeingRelative_IsNotAMatch()
    {
        var people = new[] { Candidate("@I1@", "Smith", "Mary", 1850, father: "John Smith") };
        var hints = new MatchHints(Birth: new EventHint(1850, null), Parents: new ParentsHint("John Brown", null));

        var outcome = new PersonMatchCore().Match(people, "Mary Unknown", hints, Nicknames(), forDuplicateDetection: true);

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
    }

    [Fact]
    public void DuplicateDetection_UnknownPartWithAgreeingRelative_IsAWildcardMatch()
    {
        var people = new[] { Candidate("@I1@", "Smith", "Mary", 1850, father: "John Smith") };
        var hints = new MatchHints(Birth: new EventHint(1850, null), Parents: new ParentsHint("John Smith", null));

        var outcome = new PersonMatchCore().Match(people, "Mary Unknown", hints, Nicknames(), forDuplicateDetection: true);

        Assert.Equal(["@I1@"], Ids(outcome));
        Assert.True(outcome.Matches[0].Wildcard);
    }

    [Fact]
    public void DuplicateDetection_UnknownSurnameWithAnAgreeingSpouse_IsAMatch()
    {
        Assert.Equal(["@I1@"], Ids(DuplicateCheckWithSpouse("James Morrill", "James Morrill")));
    }

    [Theory]
    [InlineData("Unknown", "McDonald", "John Smith", true)]
    [InlineData("McDonald", "Unknown", "John Smith", true)]
    [InlineData("Unknown", "Jones", "Ben Simmons", false)]
    [InlineData("Jones", "Unknown", "Ben Simmons", false)]
    public void DuplicateDetection_UnknownSurname_RequiresAgreeingSpouse(
        string querySurname, string candidateSurname, string candidateSpouse, bool shouldMatch)
    {
        var candidate = MarriedTo("@I1@", candidateSurname, "Mary", candidateSpouse);
        var hints = new MatchHints(Spouse: new SpouseHint("John Smith"), IsMale: false);

        var outcome = new PersonMatchCore().Match(
            [candidate], $"Mary {querySurname}", hints, Nicknames(), forDuplicateDetection: true);

        Assert.Equal(shouldMatch ? PersonMatchType.Single : PersonMatchType.None, outcome.PersonMatchType);
        Assert.Equal(shouldMatch ? ["@I1@"] : Array.Empty<string>(), Ids(outcome));
    }

    [Fact]
    public void SplitQuery_TwoOrMoreTokens_TakesTheLastTokenAsSurname()
    {
        Assert.Equal(("SMITH", "MARY ANN", false), PersonMatchCore.SplitQuery("Mary Ann Smith"));
    }

    [Theory]
    [InlineData("Frederick", "FREDERICK")]
    [InlineData("  frederick ", "FREDERICK")]
    public void SplitQuery_OneToken_UsesItAsBothSurnameAndGiven(string query, string expected)
    {
        Assert.Equal((expected, expected, true), PersonMatchCore.SplitQuery(query));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void SplitQuery_BlankQuery_IsAnEmptyOneTokenQuery(string? query)
    {
        Assert.Equal(("", "", true), PersonMatchCore.SplitQuery(query));
    }

    [Fact]
    public void ZeroOrNegativeMaxResults_Throws()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("id-1", "Doe", "Jane") };
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new PersonMatchCore().Match(candidates, "Jane Doe", null, Nicknames(), maxResults: 0));
    }
}
