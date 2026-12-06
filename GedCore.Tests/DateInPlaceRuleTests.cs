using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN602 (DateInPlaceRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class DateInPlaceRuleTests
{
    static IReadOnlyList<Validate.GedDiagnostic> Placed(string place) =>
        Check(Document(), Changeset(Vital("DEAT", $"\"place\": \"{place}\"", Cite(2, "Bath, Maine 1900"))), [Finding("F-1", "Bath, Maine 1900")]);

    [Theory]
    [InlineData("1900, Bath, Maine")]
    [InlineData("Bath, JUN 1900, Maine")]
    public void APlaceLevelThatIsADate_IsWarned(string place) => Single(Placed(place), "GEN602");

    [Fact]
    public void APlainPlace_IsNotWarned() => None(Placed("Bath, Maine"), "GEN602");
}
