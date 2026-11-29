using System.Text;
using GedCore.Matching;

namespace GedCore.Tests;

/// <summary>
/// Covers the internal <c>NameOnlyScorer</c> (the name-only recall gate) through <see cref="PersonMatchCore.Match"/>.
/// </summary>
public class NameOnlyScorerTests
{
    const string SyntheticNicknamesJson = """
        {
          "male": { "william": ["william", "bill", "billy"] },
          "female": {}
        }
        """;

    static readonly PersonMatchCore Core = new();

    static NicknameDirectory Nicknames(string json = """{ "male": {}, "female": {} }""") =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    static PersonMatchCandidate Candidate(string id, string surname, string given) =>
        new(id, $"{given} {surname}", PersonNameNormalizer.Normalize(surname), PersonNameNormalizer.Normalize(given),
            null, null, null, null, []);

    static IReadOnlyList<string> Ids(PersonMatchOutcome outcome) => [.. outcome.Matches.Select(m => m.Id)];

    [Fact]
    public void LoneUndocumentedNickname_RemainsAvailableAsACandidate()
    {
        var candidate = Candidate("synthetic", "Ashcombe", "William");

        var outcome = Core.Match([candidate], "Bill Ashcombe", null, Nicknames());

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.Equal("synthetic", Assert.Single(outcome.Matches).Id);
        Assert.True(outcome.Matches[0].FinalScore < PersonMatchCore.SingleMatchMinScore);
    }

    [Fact]
    public void DocumentedNickname_MatchesWhenSimilarityAloneIsWeak()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("id-1", "Morrill", "William") };
        var outcome = Core.Match(candidates, "Bill Morrill", null, Nicknames(SyntheticNicknamesJson));

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.Equal("id-1", outcome.Matches[0].Id);
    }

    [Fact]
    public void CommonSurname_UnrelatedGivenName_DoesNotRideAlongOnSurnameStrength()
    {
        // Regression test: SurnameWeight (35) is 58% of the 60-point
        // two-token pool, so an exact surname match alone used to clear
        // RecallThreshold (70) against any given name whose similarity was
        // as low as 0.28 -- a bar unrelated given names routinely clear.
        // "Ezekiel"/"Charles" (0.36) is one such coincidental case: on a
        // large tree it recalled every same-surname person regardless of
        // given name.
        var candidates = new List<PersonMatchCandidate>
        {
            Candidate("id-1", "Morrill", "Ezekiel"),
            Candidate("id-2", "Morrill", "Charles"),
        };
        var outcome = Core.Match(candidates, "Ezekiel Morrill", null, Nicknames());

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.Equal("id-1", outcome.Matches[0].Id);
        Assert.Equal(1, outcome.TotalMatches);
    }

    [Theory]
    [InlineData("Pike")]
    [InlineData("Mary")]
    public void OneTokenQuery_ScoresTheBetterMatchingFieldAlone(string query)
    {
        var outcome = Core.Match([Candidate("@I1@", "Pike", "Mary")], query, null, Nicknames());

        Assert.Equal(100.0, Assert.Single(outcome.Matches).NameOnlyScore, 6);
        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
    }

    [Fact]
    public void Query_UnknownGiven_MatchesEveryoneWithThatSurname()
    {
        var people = new[] { Candidate("@I1@", "Pike", "Mary"), Candidate("@I2@", "Pike", "John"), Candidate("@I3@", "Bell", "Mary") };

        var outcome = Core.Match(people, "Unknown Pike", null, Nicknames());

        Assert.Equal(["@I1@", "@I2@"], Ids(outcome).Order());
    }

    [Fact]
    public void Query_UnknownSurname_MatchesEveryoneWithThatGivenName()
    {
        var people = new[] { Candidate("@I1@", "Pike", "Mary"), Candidate("@I2@", "Pike", "John"), Candidate("@I3@", "Bell", "Mary") };

        var outcome = Core.Match(people, "Mary /Unknown/", null, Nicknames());

        Assert.Equal(["@I1@", "@I3@"], Ids(outcome).Order());
    }

    [Fact]
    public void Query_UnknownInBothParts_HasNoNameEvidenceAndMatchesNobody()
    {
        var outcome = Core.Match([Candidate("@I1@", "Pike", "Mary")], "Unknown Unknown", null, Nicknames());

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
    }

    [Fact]
    public void Candidate_UnknownSurname_IsRecalledForAKnownSurnameQuery()
    {
        var outcome = Core.Match([Candidate("@I1@", "Unknown", "Mary")], "Mary Smith", null, Nicknames());

        Assert.Equal(["@I1@"], Ids(outcome));
        Assert.True(outcome.Matches[0].Wildcard);
    }

    [Fact]
    public void KnownNames_AreNotWildcards()
    {
        var outcome = Core.Match([Candidate("@I1@", "Smith", "Mary")], "Mary Smith", null, Nicknames());

        Assert.False(outcome.Matches[0].Wildcard);
    }

    [Fact]
    public void Candidate_SurnameOfOnlyPunctuation_IsAWildcardLikeUnknown()
    {
        var outcome = Core.Match([Candidate("@I1@", "----", "Mary")], "Mary Smith", null, Nicknames());

        Assert.Equal(["@I1@"], Ids(outcome));
        Assert.True(outcome.Matches[0].Wildcard);
    }
}
