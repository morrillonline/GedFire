using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Validate;
using GedCore.Validate.Evidence;

namespace GedCore.Tests;

/// <summary>
/// Shared builders for the evidence rule tests: dry-run a changeset against a synthetic document and run
/// <see cref="EvidenceChecker.Check"/> on the result, as check_plausibility does.
/// </summary>
internal static class EvidenceTestRun
{
    /// <summary>John Smith (@I1@), with a source @S1@ to cite and whatever <paramref name="facts"/> adds under him.</summary>
    public static string Document(string facts = "", string records = "") => $"""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME John /Smith/
        1 SEX M
        {facts}
        0 @S1@ SOUR
        1 TITL Fictional County Register
        {records}
        0 TRLR
        """;

    /// <summary>A changeset of one item holding <paramref name="ops"/>, with a findings table of F-1 to F-3 unless given.</summary>
    public static string Changeset(string ops, string? findings = null, string people = "", string newSources = "") => $$"""
        {
          {{(newSources.Length > 0 ? $"\"newSources\": [{newSources}]," : "")}}
          "items": [{ "item": 1, {{(people.Length > 0 ? $"\"people\": [{people}]," : "")}} "ops": [{{ops}}] }],
          "findings": {{findings ?? """[{ "id": "F-1", "item": 1 }, { "id": "F-2", "item": 1 }, { "id": "F-3", "item": 1 }]"""}}
        }
        """;

    /// <summary>A createOrUpdateVital on @I1@ with the given payload and citations, both as JSON members.</summary>
    public static string Vital(string fact, string payload, string citations, string extra = "") =>
        $$"""{ "op": "createOrUpdateVital", "record": "@I1@", "fact": "{{fact}}", {{payload}}, "citations": [{{citations}}]{{(extra.Length > 0 ? ", " + extra : "")}} }""";

    /// <summary>A citation of @S1@ drafted from F-1.</summary>
    public static string Cite(int quay, string? dataText = null, string? commentary = null, string finding = "F-1", string page = "p. 1") =>
        "{ \"source\": \"@S1@\", \"page\": " + JsonSerializer.Serialize(page)
        + (dataText is null ? "" : ", \"dataText\": " + JsonSerializer.Serialize(dataText))
        + $", \"quay\": {quay}, \"findings\": [\"{finding}\"]"
        + (commentary is null ? "" : ", \"commentary\": " + JsonSerializer.Serialize(commentary))
        + " }";

    public static string Commentary(string text) => "{ \"source\": \"@VOID@\", \"commentary\": " + JsonSerializer.Serialize(text) + " }";

    /// <summary>A finding with an extract and, optionally, the record it was read from as record-schema JSON.</summary>
    public static EvidenceFinding Finding(string id, string extract, string? record = null) =>
        new(id, extract, record is null ? null : FindingRecord.Read(JsonDocument.Parse(record).RootElement.Clone()));

    /// <summary>A note on @I1@ citing F-1 with the given extract.</summary>
    public static IReadOnlyList<GedDiagnostic> Note(
        string text, string citedText, string facts = "", string purpose = "", EvidenceOptions? options = null)
    {
        string note = $$"""{ "op": "createOrUpdateNote", "record": "@I1@", "text": "{{text}}", {{(purpose.Length > 0 ? $"\"purpose\": \"{purpose}\"," : "")}} "citations": [{{Cite(2, citedText)}}] }""";
        return Check(Document(facts), Changeset(note), [Finding("F-1", citedText)], options);
    }

    public static IReadOnlyList<GedDiagnostic> Check(
        string document, string changesetJson, IReadOnlyList<EvidenceFinding>? findings = null, EvidenceOptions? options = null)
    {
        var changeset = Apply.Changeset.Parse(changesetJson);
        int[] items = [.. changeset.Items.Select(i => i.Number)];
        var result = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Lines(document)), changeset, items, dryRun: true);
        Assert.True(result.Errors.Count == 0, string.Join("; ", result.Errors));
        return EvidenceChecker.Check(new EvidenceRequest(result, changeset, changesetJson, items)
        {
            Findings = findings ?? [],
            Options = options ?? EvidenceOptions.None,
        });
    }

    // The document's lines without indentation or blank lines, so facts can be spliced in as written.
    static string Lines(string document) =>
        string.Join("\n", document.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)) + "\n";

    public static GedDiagnostic Single(IReadOnlyList<GedDiagnostic> diagnostics, string code)
    {
        var matches = diagnostics.Where(d => d.Code == code).ToList();
        Assert.True(matches.Count == 1, $"expected one {code}, got: {string.Join(" | ", diagnostics.Select(d => $"{d.Code} {d.Severity} {d.Message}"))}");
        return matches[0];
    }

    public static void None(IReadOnlyList<GedDiagnostic> diagnostics, string code) =>
        Assert.True(diagnostics.All(d => d.Code != code), string.Join(" | ", diagnostics.Where(d => d.Code == code).Select(d => d.Message)));
}
