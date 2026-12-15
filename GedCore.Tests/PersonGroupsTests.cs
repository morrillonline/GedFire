using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedCore.Tests;

public class PersonGroupsTests
{
    static readonly DraftSource Source = new("Fictional Register", null, null, "p. 1", null, "original", "primary");

    static DraftFinding Finding(string id, string target, string? card = null, string? difficulty = null) =>
        new(id, Source, "extract", new DraftTarget(target, card, null), [new DraftFact(target, "RESI", "1850", null, 2, null, null, null)])
        {
            Argument = difficulty is null ? null : new JsonObject { ["difficulty"] = difficulty },
        };

    static DraftNote Note(string record) => new(record, "A note.") { Cites = [new DraftCite("F-1", 2, null)] };

    [Fact]
    public void FindingsThatShareATarget_AreOneGroup_InTheOrderTheTargetsFirstAppear()
    {
        var groups = PersonGroups.Of([Finding("F-1", "@I2@"), Finding("F-2", "@I1@"), Finding("F-3", "@I2@")], []);

        Assert.Equal(["@I2@", "@I1@"], groups.Select(g => g.Target));
        Assert.Equal(["F-1", "F-3"], groups[0].Findings.Select(f => f.Id));
    }

    [Fact]
    public void ANote_JoinsTheGroupOfThePersonItIsOn_OrOfTheFindingThatDeclaresThem_ElseAGroupOfItsOwn()
    {
        var declaring = Finding("F-2", "@I2@") with { People = [new DraftPerson("@NewI_a@", "Ada /Thistlewood/", "F")] };

        var groups = PersonGroups.Of([Finding("F-1", "@I1@"), declaring], [Note("@NewI_a@"), Note("@I9@"), Note("@I1@")]);

        Assert.Equal(["@I1@", "@I2@", "@I9@"], groups.Select(g => g.Target));
        Assert.Equal(["@I1@"], groups[0].Notes.Select(n => n.Record));
        Assert.Equal(["@NewI_a@"], groups[1].Notes.Select(n => n.Record));
        Assert.Empty(groups[2].Findings);
        Assert.Equal(["@I9@"], groups[2].Notes.Select(n => n.Record));
    }

    [Fact]
    public void AGroupsDifficulty_IsTheHardestItsFindingsState_AndLowWhenNoneDoes()
    {
        var stated = new PersonGroup("@I1@", [Finding("F-1", "@I1@", difficulty: "medium"), Finding("F-2", "@I1@"), Finding("F-3", "@I1@", difficulty: "High")], []);
        var unstated = new PersonGroup("@I1@", [Finding("F-1", "@I1@")], []);

        Assert.Equal("high", stated.Difficulty);
        Assert.Equal("low", unstated.Difficulty);
    }

    [Fact]
    public void AGroupsCards_AreTheCardsItsFindingsName_EachOnce()
    {
        var group = new PersonGroup("@I1@", [Finding("F-1", "@I1@", "enrich-death"), Finding("F-2", "@I1@"), Finding("F-3", "@I1@", "Biography"), Finding("F-4", "@I1@", "enrich-death")], []);

        Assert.Equal(["enrich-death", "Biography"], group.Cards);
    }
}
