using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN591 (NoteYearRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class NoteYearRuleTests
{
    [Fact]
    public void AYearNoCitationOrCitedFactGives_IsWarned() =>
        Assert.Contains("1938", Single(Note("He moved to Bath in 1938.", "John Smith moved to Bath."), "GEN591").Message);

    [Fact]
    public void AYearTheCitedTextStates_IsNotWarned() => None(Note("He moved to Bath in 1938.", "Smith, John, removed to Bath 1938."), "GEN591");

    [Fact]
    public void TheYearOfACitedFact_IsNotWarned()
    {
        const string birth = """
            1 BIRT
            2 DATE 1850
            2 SOUR @S1@
            3 QUAY 2
            """;

        None(Note("He was born in 1850 on the family farm.", "the family farm", birth), "GEN591");
    }

    [Fact]
    public void ADecade_IsNotAYear() => None(Note("He farmed through the 1880s.", "a farmer"), "GEN591");
}
