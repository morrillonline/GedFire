using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN531 (UnstatedDateRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class UnstatedDateRuleTests
{
    static IReadOnlyList<GedDiagnostic> Dated(string fact, string date, string text, string? commentary = null) =>
        Check(Document(), Changeset(Vital(fact, $"\"date\": \"{date}\"", Cite(2, text, commentary))), [Finding("F-1", text)]);

    [Fact]
    public void ADateTheExtractSpellsOut_IsNotWarned() => None(Dated("DEAT", "24 JUN 1945", "Date of death: June 24, 1945"), "GEN531");

    [Fact]
    public void ANumericDateWithATwoDigitYear_StatesTheDate() => None(Dated("BURI", "26 JUN 1945", "Burial date 6/26-'45"), "GEN531");

    [Fact]
    public void AYearNoCitedTextStates_IsWarned()
    {
        var diagnostic = Single(Dated("BURI", "1955", "Buried in the family plot, 1950"), "GEN531");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("the year is stated in no cited text", diagnostic.Message);
    }

    [Fact]
    public void AFullDateFromAYearOnlyExtract_NamesTheMissingMonth() =>
        Assert.Contains("the month", Single(Dated("BIRT", "5 JUN 1850", "born in 1850"), "GEN531").Message);

    [Theory]
    [InlineData("ABT 1955")]
    [InlineData("CAL 1955")]
    [InlineData("BEF 1955")]
    public void AQualifiedDate_IsLeftToTheDerivedDateChecks(string date) =>
        None(Dated("BURI", date, "Buried in the family plot, 1950"), "GEN531");

    [Fact]
    public void Commentary_LowersItToInfo() =>
        Assert.Equal(GedDiagnosticSeverity.Info,
            Single(Dated("BURI", "1955", "Buried in the family plot, 1950", "The stone reads 1955; the register's 1950 is a misreading."), "GEN531").Severity);

    static IReadOnlyList<GedDiagnostic> Residence(string date, string title)
    {
        const string extract = "Abraham Test, 1 free white male over 16";
        string cite = $$"""{ "source": "@S2@", "page": "Kittery, York", "dataText": "{{extract}}", "quay": 2, "findings": ["F-1"] }""";
        return Check(Document(records: $"0 @S2@ SOUR\n1 TITL {title}"),
            Changeset(Vital("RESI", $"\"value\": \"Kittery\", \"date\": \"{date}\"", cite)), [Finding("F-1", extract)]);
    }

    [Fact]
    public void AYearTheCitedSourcesTitleStates_IsNotWarned() =>
        None(Residence("1790", "United States, Census, 1790"), "GEN531");

    [Fact]
    public void AYearNoTitleOrCitedTextStates_IsStillWarned() =>
        Assert.Contains("the year", Single(Residence("1790", "Essex County deeds"), "GEN531").Message);

    [Fact]
    public void ASourcesTitle_NeverStatesTheMonth() =>
        Assert.Contains("the month", Single(Residence("AUG 1790", "United States, Census, 1790"), "GEN531").Message);

    [Fact]
    public void EveryDayOfTheMonthWrittenInWords_StatesTheDay()
    {
        string[] ordinals = ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth"];
        string[] units = ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];
        string[] teens = ["tenth", "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth"];
        IEnumerable<(int Day, string Words)> days =
        [
            .. ordinals.Select((word, i) => (i + 1, word)),
            .. teens.Select((word, i) => (i + 10, word)),
            (20, "twentieth"), (30, "thirtieth"), (31, "thirty first"), (31, "one and thirtieth"),
            .. ordinals.Select((word, i) => (i + 21, "twenty " + word)),
            .. ordinals.Select((word, i) => (i + 21, "Twenty-" + word)),
            .. units.Select((word, i) => (i + 21, word + " and twentieth")),
        ];

        foreach (var (day, words) in days)
            None(Dated("PROB", $"{day} MAY 1830", $"on the {words} day of May Anno Domini 1830"), "GEN531");
    }

    [Theory]
    [InlineData("6 JUN 1830", "twenty sixth day of June 1830")]
    [InlineData("20 JUN 1830", "six and twentieth day of June 1830")]
    [InlineData("7 JUN 1830", "seven children, June 1830")]
    public void ADayTheWordsDoNotMake_IsWarned(string date, string text) =>
        Assert.Contains("the day", Single(Dated("PROB", date, text), "GEN531").Message);
}
