using GedFire.Match;

namespace GedCore.Tests;

public class RecordPersonContradictionTests
{
    // A will: its maker Ezra Marlow, and his son of the same name.
    static RecordDescription Will() => new()
    {
        Persons =
        [
            new RecordPersonDescription { Name = "Ezra Marlow", Role = "testator" },
            new RecordPersonDescription { Name = "Ezra Marlow", Role = "son" },
            new RecordPersonDescription { Name = "Ezra Marlow" },
        ],
    };

    static RecordPersonMatch Maker() => new()
    {
        Index = 0,
        Name = "Ezra Marlow",
        Verdict = "candidates",
        Candidates =
        [
            new RecordCandidateMatch
            {
                Xref = "@I2@", Name = "Ezra Marlow", Score = 90, Subscores = new RecordSubscores { Name = 100 }, MatchedKin = [],
                GivenName = "same", Contradictions = [new RecordContradiction("sex", "M", "F")],
            },
        ],
        SameNameSurvey =
        [
            new RecordSurveyEntry { Xref = "@I2@", Name = "Ezra Marlow", Outcome = "leading", GivenName = "same" },
            new RecordSurveyEntry { Xref = "@I3@", Name = "Ezra Marlow", Outcome = "candidate", GivenName = "same" },
        ],
        PotentialNewPerson = false,
        PossibleDuplicates = [],
    };

    [Fact]
    public void ATreePersonAnotherRecordPersonIsMatchedTo_IsContradictedOnEveryRow()
    {
        var person = new RecordPersonContradiction(Will(), i => i == 1 ? "@I2@" : null).AddTo(Maker());

        var expected = new RecordContradiction("recordPerson", "Ezra Marlow (son)", "Ezra Marlow");
        Assert.Equal([new RecordContradiction("sex", "M", "F"), expected], person.Candidates[0].Contradictions);
        Assert.Equal([expected], person.SameNameSurvey[0].Contradictions);
        Assert.Empty(person.SameNameSurvey[1].Contradictions);
    }

    [Fact]
    public void TheFirstOtherPersonInRecordOrderIsNamed_WithItsRoleWhenItHasOne()
    {
        var both = new RecordPersonContradiction(Will(), i => i == 0 ? null : "@I3@").AddTo(Maker());
        var roleless = new RecordPersonContradiction(Will(), i => i == 2 ? "@I3@" : null).AddTo(Maker());

        Assert.Equal("Ezra Marlow (son)", Assert.Single(both.SameNameSurvey[1].Contradictions).Record);
        Assert.Equal("Ezra Marlow", Assert.Single(roleless.SameNameSurvey[1].Contradictions).Record);
    }

    [Fact]
    public void ThePersonsOwnMatch_IsNoContradiction()
    {
        var person = new RecordPersonContradiction(Will(), i => i == 0 ? "@I2@" : null).AddTo(Maker());

        Assert.Empty(person.SameNameSurvey[0].Contradictions);
    }

    [Fact]
    public void AnotherPersonWithNoChosenMatch_IsNoContradiction()
    {
        var person = new RecordPersonContradiction(Will(), _ => null).AddTo(Maker());

        Assert.All(person.SameNameSurvey, s => Assert.Empty(s.Contradictions));
    }
}
