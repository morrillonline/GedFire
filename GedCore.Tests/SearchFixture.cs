namespace GedCore.Tests;

/// <summary>A synthetic search that found a record: a census search for a fictional Hannah Vale.</summary>
public static class SearchFixture
{
    public const string Search = """{ "query": "Hannah Vale", "filters": ["birth:1785-1795", "place:Massachusetts"], "hits": 41, "coverage": { "place": "Massachusetts", "from": 1785, "to": 1795 }, "spellings": ["Vale", "Vail"] }""";

    /// <summary>Gives the draft written as <c>{ "id": ..., "extract": ...</c> the search, just before its extract.</summary>
    public static string On(string finding, string search = Search) =>
        finding.Replace("\"extract\":", $"\"search\": {search}, \"extract\":");
}
