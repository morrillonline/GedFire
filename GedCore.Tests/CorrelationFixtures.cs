using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GedCore.Tests;

/// <summary>
/// Test support, not a class under test: a synthetic household tree and the finding files the correlation tools read,
/// written to a temp folder because the tools take finding paths.
/// </summary>
internal sealed class CorrelationFixtures : IDisposable
{
    /// <summary>Ezra (born 12 MAR 1799), his wife Hannah and son Silas; a namesake who died in 1840; and a namesake the tree knows nothing of.</summary>
    public const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Ezra /Quillfeather/
        1 SEX M
        1 BIRT
        2 DATE 12 MAR 1799
        2 PLAC Larkspur, Fictional County
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Hannah /Quillfeather/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Silas /Quillfeather/
        1 SEX M
        1 BIRT
        2 DATE 1825
        1 FAMC @F1@
        0 @I10@ INDI
        1 NAME Ezra /Quillfeather/
        1 SEX M
        1 BIRT
        2 DATE 1801
        1 DEAT
        2 DATE 1840
        0 @I11@ INDI
        1 NAME Ezra /Quillfeather/
        1 SEX M
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        0 TRLR
        """;

    public const string Extract = "Larkspur, 1850: Ezra Quillfeather, 51, farmer; Hannah, wife; Silas, 25, son.";

    /// <param name="folder">Where the finding files are written: inside the GEDCOM's folder, where the tools may read them.</param>
    public CorrelationFixtures(string folder) => Folder = folder;

    public string Folder { get; }

    /// <summary>The 1850 census of Ezra's household, with Hannah and Silas declared as new people linked to their record persons.</summary>
    public static JsonObject Household(string id = "F-200") => JsonNode.Parse($$"""
        {
          "draft": {
            "id": "{{id}}",
            "extract": "{{Extract}}",
            "source": { "name": "Fictional Census of Larkspur", "locator": "p. 3, line 12", "class": "original", "information": "secondary" },
            "target": { "xref": "@I1@", "card": "enrich-life" },
            "facts": [ { "record": "@I1@", "fact": "CENS", "date": "1850", "place": "Larkspur, Fictional County", "quay": 2 } ],
            "people": [
              { "xref": "@NewI_wife@", "name": "Hannah /Quillfeather/", "sex": "F" },
              { "xref": "@NewI_son@", "name": "Silas /Quillfeather/", "sex": "M" }
            ]
          },
          "draftGaps": [
            "unbound: @NewI_wife@ Hannah Quillfeather (wife)",
            "unbound: @NewI_son@ Silas Quillfeather (son)"
          ],
          "record": {
            "persons": [
              { "role": "head", "name": "Ezra Quillfeather", "sex": "M", "age": 51 },
              { "role": "wife", "name": "Hannah Quillfeather", "sex": "F", "placeholder": "@NewI_wife@" },
              { "role": "son", "name": "Silas Quillfeather", "sex": "M", "age": 25, "placeholder": "@NewI_son@" }
            ],
            "relationships": [
              { "type": "spouse-of", "from": 1, "to": 0 },
              { "type": "child-of", "from": 2, "to": 0 },
              { "type": "child-of", "from": 2, "to": 1 }
            ],
            "event": { "date": "1850", "place": "Larkspur, Fictional County", "type": "census" }
          },
          "meta": { "status": "new", "log": [ { "at": "2026-12-14", "note": "harvested — Ægir's ledger" } ] }
        }
        """)!.AsObject();

    /// <summary>Writes the finding as <c>&lt;id&gt;.json</c>, indented two spaces as a pipeline writes it; returns its path.</summary>
    public string Write(JsonObject finding)
    {
        string path = Path.Combine(Folder, finding["draft"]!["id"]!.GetValue<string>() + ".json");
        File.WriteAllText(path, finding.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        return path;
    }

    public static JsonObject Read(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

    public static string Sha256(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    public static string Sha256(JsonNode? node) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(node?.ToJsonString() ?? "null")));

    public static JsonElement Arg(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static JsonElement Paths(params string[] paths) => Arg(JsonSerializer.Serialize(paths));

    public void Dispose()
    {
        try { Directory.Delete(Folder, recursive: true); } catch { /* best effort */ }
    }
}
