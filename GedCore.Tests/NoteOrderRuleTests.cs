using GedCore.Validate;
using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN592 (NoteOrderRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class NoteOrderRuleTests
{
    const string OutOfOrder = "In 1870 he married Mary. He was born in 1850.";

    [Fact]
    public void ABiographyThatGoesBackInTime_IsWarned() =>
        Assert.Contains("about 1850 follows one about 1870", Single(Note(OutOfOrder, OutOfOrder, purpose: "biography"), "GEN592").Message);

    [Fact]
    public void ANoteThatIsNotABiography_IsNotChecked() => None(Note(OutOfOrder, OutOfOrder), "GEN592");

    [Fact]
    public void ABiographyInOrder_IsNotWarned()
    {
        const string inOrder = "He was born in 1850. In 1870 he married Mary.";

        None(Note(inOrder, inOrder, purpose: "biography"), "GEN592");
    }
}
