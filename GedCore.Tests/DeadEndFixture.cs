namespace GedCore.Tests;

/// <summary>A synthetic dead end: a search of a fictional register that found nothing.</summary>
public static class DeadEndFixture
{
    /// <summary>The finding file; a null <paramref name="id"/> leaves draft.id out, for validate_finding's write.</summary>
    public static string File(string? id = "F-dead", string target = "@I1@", string card = "enrich-birth", string source = "Fictional County Register") =>
        $$"""
        {
          "draft": {
            {{(id is null ? "" : $"\"id\": \"{id}\",")}}
            "purpose": "dead-end",
            "target": { "xref": "{{target}}", "card": "{{card}}" },
            "source": { "name": "{{source}}", "class": "original", "information": "primary", "locator": "https://records.example/search?q=quillfeather", "accessed": "15 Dec 2026" },
            "extract": "No results for Quillfeather, Larkspur, 1840-1850.",
            "search": {
              "query": "Ezra Quillfeather",
              "filters": ["place:Larkspur, Fictional County", "years:1840-1850"],
              "hits": 0,
              "coverage": { "place": "Larkspur, Fictional County", "from": 1840, "to": 1850 },
              "spellings": ["Quillfeather", "Quilfeather"]
            }
          },
          "meta": { "status": "searched" }
        }
        """;
}
