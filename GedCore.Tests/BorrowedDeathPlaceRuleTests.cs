using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN561 (BorrowedDeathPlaceRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class BorrowedDeathPlaceRuleTests
{
    const string Burial = """
        1 BURI
        2 PLAC Oak Grove Cemetery, Bath, Maine
        """;

    static IReadOnlyList<GedDiagnostic> Death(string place, string? commentary = null) =>
        Check(Document(Burial), Changeset(Vital("DEAT", $"\"place\": \"{place}\"", Cite(2, "Death: Bath, Maine. Burial: Oak Grove Cemetery", commentary))),
            [Finding("F-1", "memorial")]);

    [Fact]
    public void ADeathPlaceThatIsTheBurialTown_IsWarned() =>
        Assert.Equal(GedDiagnosticSeverity.Warning, Single(Death("Bath, Maine"), "GEN561").Severity);

    [Fact]
    public void Commentary_LowersItToInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info, Single(Death("Bath, Maine", "No record states where he died; he was buried in his home town."), "GEN561").Severity);

    [Fact]
    public void ADifferentPlace_IsNotWarned() => None(Death("Portland, Maine"), "GEN561");
}
