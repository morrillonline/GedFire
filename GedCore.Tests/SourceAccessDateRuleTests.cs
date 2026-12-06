using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN603 (SourceAccessDateRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class SourceAccessDateRuleTests
{
    static IReadOnlyList<Validate.GedDiagnostic> NewSource(string fields)
    {
        string source = $$"""{ "xref": "@NewS1@", "ops": [{ "op": "createOrUpdateSource", "xref": "@NewS1@", "title": "Fictional Deaths", {{fields}} }] }""";
        string vital = Vital("DEAT", "\"date\": \"1890\"", """{ "source": "@NewS1@", "page": "p. 1", "dataText": "died 1890", "quay": 2 }""");
        return Check(Document(), Changeset(vital, newSources: source));
    }

    [Fact]
    public void AWebSourceWithoutAnAccessDate_IsWarned() => Single(NewSource("\"url\": \"https://example.org/deaths\""), "GEN603");

    [Fact]
    public void AWebSourceWithAnAccessDate_IsNotWarned() =>
        None(NewSource("\"url\": \"https://example.org/deaths\", \"accessed\": \"1 JAN 2026\""), "GEN603");
}
