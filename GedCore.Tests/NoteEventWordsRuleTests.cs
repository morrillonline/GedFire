using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN593 (NoteEventWordsRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class NoteEventWordsRuleTests
{
    static readonly EvidenceOptions BornMeansBirth = new()
    {
        NoteEventWords = new Dictionary<string, System.Text.RegularExpressions.Regex> { ["BIRT"] = new(@"\bborn\b") },
    };

    [Fact]
    public void ANoteOfABirthTheRecordDoesNotHold_IsWarned() =>
        Assert.Contains("holds no BIRT", Single(Note("He was born at Bath.", "born at Bath", options: BornMeansBirth), "GEN593").Message);

    [Fact]
    public void ANoteOfABirthTheRecordHolds_IsNotWarned() =>
        None(Note("He was born at Bath.", "born at Bath", "1 BIRT\n2 PLAC Bath, Maine", options: BornMeansBirth), "GEN593");

    [Fact]
    public void WithoutThePolicyKey_NothingIsChecked() => None(Note("He was born at Bath.", "born at Bath"), "GEN593");
}
