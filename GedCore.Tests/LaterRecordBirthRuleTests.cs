using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN511 (LaterRecordBirthRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class LaterRecordBirthRuleTests
{
    const string Census = """{ "persons": [{ "name": "John Smith" }], "event": { "date": "1880", "type": "census" } }""";
    const string Register = """{ "persons": [{ "name": "John Smith" }], "event": { "date": "12 JUN 1850", "type": "birth register" } }""";

    static IReadOnlyList<GedDiagnostic> Birth(string date, int quay, string record) =>
        Check(Document(), Changeset(Vital("BIRT", $"\"date\": \"{date}\"", Cite(quay, $"John Smith, born {date}"))), [Finding("F-1", "census", record)]);

    [Fact]
    public void ABirthFromACensusAtQuay2_IsWarned()
    {
        var diagnostic = Single(Birth("ABT 1850", 2, Census), "GEN511");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("30 years after the birth at QUAY 2", diagnostic.Message);
    }

    [Fact]
    public void ABirthFromACensusAtQuay1_IsNotWarned() => None(Birth("ABT 1850", 1, Census), "GEN511");

    [Fact]
    public void ABirthRegisterEnteredWithinTheYear_IsNotWarnedAtQuay3() => None(Birth("5 JUN 1850", 3, Register), "GEN511");
}
