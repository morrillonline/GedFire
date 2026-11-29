using System.Text;
using GedCore.Matching;

namespace GedCore.Tests;

/// <summary>
/// Covers the internal <c>HintScorer</c> (birth, death, parent, spouse and sex hints, and the event-agreement cap)
/// through <see cref="PersonMatchCore.Match"/>.
/// </summary>
public class HintScorerTests
{
    static readonly PersonMatchCore Core = new();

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

    static PersonMatchCandidate CandidateWithEvidence(
        string id,
        PersonMatchEvent? birth = null,
        PersonMatchEvent? death = null,
        PersonMatchParents? parents = null,
        IReadOnlyList<PersonMatchMarriage>? marriages = null) =>
        new(id, "Jane Doe", "DOE", "JANE", false, birth, death, parents, marriages ?? []);

    [Fact]
    public void BirthYearHint_NarrowsAnOtherwiseTiedPair()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            Candidate("young", "Smith", "Xvqz", birthYear: 1900),
            Candidate("old", "Smith", "Xvqz", birthYear: 1800),
        };
        var outcome = Core.Match(
            candidates, "Xvqz Smith", new MatchHints(Birth: new EventHint(Year: 1800)), Nicknames());

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.Equal("old", outcome.Matches[0].Id);
    }

    [Fact]
    public void SexHint_RanksDifferingSexBelowMatchingAndUnrecorded()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            Candidate("a-differs", "Smith", "Xvqz", isMale: false),
            Candidate("b-unrecorded", "Smith", "Xvqz", isMale: null),
            Candidate("c-matches", "Smith", "Xvqz", isMale: true),
        };
        var outcome = Core.Match(candidates, "Xvqz Smith", new MatchHints(IsMale: true), Nicknames());

        Assert.Equal(["c-matches", "b-unrecorded", "a-differs"], outcome.Matches.Select(m => m.Id));
        Assert.Equal(3, outcome.TotalMatches);
    }

    [Fact]
    public void SexHint_NeverRemovesADifferingCandidate()
    {
        var candidates = new List<PersonMatchCandidate> { Candidate("only", "Smith", "Xvqz", isMale: false) };
        var outcome = Core.Match(candidates, "Xvqz Smith", new MatchHints(IsMale: true), Nicknames());

        Assert.Equal("only", Assert.Single(outcome.Matches).Id);
    }

    [Fact]
    public void DeathHint_DoesNotMatchBirthEvidence()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            CandidateWithEvidence("birth-only", birth: new PersonMatchEvent(1850, "BOSTON")),
            CandidateWithEvidence("death-match", death: new PersonMatchEvent(1850, "BOSTON")),
        };

        var outcome = Core.Match(
            candidates,
            "Jane Doe",
            new MatchHints(Death: new EventHint(1850, "Boston")),
            Nicknames());

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.Equal("death-match", outcome.Matches[0].Id);
        Assert.Equal(100.0, outcome.Matches.Single(m => m.Id == "birth-only").FinalScore, 6);
        Assert.Equal(60.0, outcome.Matches.Single(m => m.Id == "birth-only").RawScore, 6);
        Assert.Equal(90.0, outcome.Matches.Single(m => m.Id == "death-match").RawScore, 6);
    }

    [Fact]
    public void FatherHint_DoesNotMatchMotherEvidence()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            CandidateWithEvidence("father-match", parents: new PersonMatchParents("ALEX SMITH", "BETH SMITH")),
            CandidateWithEvidence("mother-only", parents: new PersonMatchParents("CARL JONES", "ALEX SMITH")),
        };

        var outcome = Core.Match(
            candidates,
            "Jane Doe",
            new MatchHints(Parents: new ParentsHint(Father: "Alex Smith")),
            Nicknames());

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.Equal("father-match", outcome.Matches[0].Id);
        Assert.Equal(75.0, outcome.Matches.Single(m => m.Id == "mother-only").FinalScore, 6);
    }

    [Theory]
    [InlineData(1900, 70.0, 100.0)]
    [InlineData(1901, 66.666666666667, 95.238095238095)]
    [InlineData(1902, 63.333333333333, 90.476190476190)]
    [InlineData(1903, 60.0, 85.714285714286)]
    public void MarriageYearHint_UsesProportionalTenPointWeight(
        int hintYear, double expectedRaw, double expectedFinal)
    {
        var candidates = new List<PersonMatchCandidate>
        {
            CandidateWithEvidence("id-1", marriages: [new PersonMatchMarriage(null, 1900, null)]),
        };

        var outcome = Core.Match(
            candidates,
            "Jane Doe",
            new MatchHints(Spouse: new SpouseHint(Marriage: new EventHint(Year: hintYear))),
            Nicknames());

        Assert.Equal(expectedRaw, outcome.Matches[0].RawScore, 6);
        Assert.Equal(expectedFinal, outcome.Matches[0].FinalScore, 6);
    }

    [Fact]
    public void SpouseHint_DoesNotCombineLeavesAcrossMarriages()
    {
        var candidates = new List<PersonMatchCandidate>
        {
            CandidateWithEvidence("split", marriages:
            [
                new PersonMatchMarriage("ALEX SMITH", 1900, "BOSTON"),
                new PersonMatchMarriage("BETH JONES", 1920, "PORTLAND"),
            ]),
            CandidateWithEvidence("correlated", marriages:
            [
                new PersonMatchMarriage("ALEX SMITH", 1920, "PORTLAND"),
            ]),
        };
        var hints = new MatchHints(Spouse: new SpouseHint(
            "Alex Smith", new EventHint(1920, "Portland")));

        var outcome = Core.Match(candidates, "Jane Doe", hints, Nicknames());

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.Equal("correlated", outcome.Matches[0].Id);
        Assert.Equal(80.0, outcome.Matches.Single(m => m.Id == "split").FinalScore, 6);
    }

    [Fact]
    public void DuplicateDetection_SpouseWithSameSurnameButDifferentGivenName_IsNotAgreement()
    {
        var outcome = Core.Match(
            [MarriedTo("@I1@", "Clapp", "Mary", "James Morrill")], "Mary Unknown",
            new MatchHints(Spouse: new SpouseHint("Jabez Morrill")), Nicknames(), forDuplicateDetection: true);

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
    }

    [Fact]
    public void DuplicateDetection_FatherWithSameSurnameButDifferentGivenName_IsNotAgreement()
    {
        var candidate = Candidate("@I1@", "Smith", "Mary", father: "John Smith");
        var hints = new MatchHints(Parents: new ParentsHint("James Smith", null));

        var outcome = Core.Match([candidate], "Mary Unknown", hints, Nicknames(), forDuplicateDetection: true);

        Assert.Equal(PersonMatchType.None, outcome.PersonMatchType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1900)]
    public void UnknownSurname_WithoutAgreeingEvents_CannotReachSingle(int? birthYear)
    {
        var candidate = MarriedTo("@I1@", "____", "Mary", "Robert /Test/") with
        {
            Birth = birthYear is null ? null : new PersonMatchEvent(birthYear, null),
        };
        var hints = new MatchHints(Birth: new EventHint(1850), Spouse: new SpouseHint("Robert /Test/"), IsMale: false);

        var outcome = Core.Match([candidate], "Mary Smith", hints, Nicknames());

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.True(Assert.Single(outcome.Matches).FinalScore < PersonMatchCore.SingleMatchMinScore);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1850)]
    public void UnknownSurname_NameAlone_CannotReachSingle(int? birthYear)
    {
        var outcome = Core.Match([Candidate("@I1@", "Unknown", "Mary", birthYear)], "Mary Smith", null, Nicknames());

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.True(Assert.Single(outcome.Matches).FinalScore < PersonMatchCore.SingleMatchMinScore);
    }

    [Theory]
    [InlineData("birth", true)]
    [InlineData("birth", false)]
    [InlineData("death", true)]
    [InlineData("death", false)]
    [InlineData("marriage", true)]
    [InlineData("marriage", false)]
    public void UnknownSurname_AgreeingEvent_CanReachSingle(string kind, bool useYear)
    {
        var recorded = new PersonMatchEvent(1850, PersonNameNormalizer.Normalize("Testville"));
        var hint = useYear ? new EventHint(1850) : new EventHint(Place: "Testville");
        var candidate = Candidate("@I1@", "Unknown", "Mary") with
        {
            Birth = kind == "birth" ? recorded : null,
            Death = kind == "death" ? recorded : null,
            Marriages = kind == "marriage" ? [new PersonMatchMarriage(null, 1850, recorded.NormalizedPlace)] : [],
        };
        var hints = new MatchHints(
            Birth: kind == "birth" ? hint : null,
            Death: kind == "death" ? hint : null,
            Spouse: kind == "marriage" ? new SpouseHint(Marriage: hint) : null);

        var outcome = Core.Match([candidate], "Mary Smith", hints, Nicknames());

        Assert.Equal(PersonMatchType.Single, outcome.PersonMatchType);
        Assert.True(Assert.Single(outcome.Matches).FinalScore >= PersonMatchCore.SingleMatchMinScore);
    }

    [Fact]
    public void QueryUnknownSurname_WithoutAgreeingEvents_CannotReachSingle()
    {
        var outcome = Core.Match([Candidate("@I1@", "Smith", "Mary")], "Mary Unknown", null, Nicknames());

        Assert.Equal(PersonMatchType.Candidates, outcome.PersonMatchType);
        Assert.True(Assert.Single(outcome.Matches).FinalScore < PersonMatchCore.SingleMatchMinScore);
    }
}
