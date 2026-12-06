using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN571, GEN572 and GEN573 (DerivedDateRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class DerivedDateRuleTests
{
    const string Census = """{ "persons": [{ "name": "John Smith", "xref": "@I1@", "age": 30 }], "event": { "date": "1880" } }""";

    static IReadOnlyList<GedDiagnostic> Birth(string date, string citations, string? record = null) =>
        Check(Document(), Changeset(Vital("BIRT", $"\"date\": \"{date}\"", citations)), [Finding("F-1", "John Smith, 30", record)]);

    [Fact]
    public void ACalculatedDateGradedAboveQuay1_IsWarned() =>
        Assert.Contains("graded at most QUAY 1", Single(Birth("CAL 1850", Cite(2, "John Smith, 30", "Thirty in the 1880 census.")), "GEN571").Message);

    [Fact]
    public void ACalculatedDateWithoutCommentary_IsWarned() => Single(Birth("CAL 1850", Cite(1, "John Smith, 30")), "GEN571");

    [Fact]
    public void ACalculatedDateAtQuay1WithItsReasoning_IsNotWarned() =>
        None(Birth("CAL 1850", Cite(1, "John Smith, 30", "Thirty in the 1880 census.")), "GEN571");

    [Fact]
    public void ABirthYearFromAStatedAgeWrittenPlain_IsWarned() =>
        Assert.Contains("written as CAL", Single(Birth("1850", Cite(1, "John Smith, 30"), Census), "GEN572").Message);

    [Fact]
    public void AnAboutDateNoCitedTextDates_IsWarnedUnlessExplained()
    {
        Assert.Equal(GedDiagnosticSeverity.Warning, Single(Birth("ABT 1850", Cite(1, "John Smith, 30")), "GEN573").Severity);
        Assert.Equal(GedDiagnosticSeverity.Info, Single(Birth("ABT 1850", Cite(1, "John Smith, 30", "Thirty in 1880.")), "GEN573").Severity);
    }

    [Fact]
    public void AnAboutDateTheTextDates_IsNotWarned() => None(Birth("ABT 1850", Cite(1, "born about 1850")), "GEN573");
}
