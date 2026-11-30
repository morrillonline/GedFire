using System.Text.Json.Nodes;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>One citation is one source, page and grade; a page correction also names the held page it replaces.</summary>
internal sealed record CiteKey(string Source, string? Locator, int Quay, string? ReplacesPage = null);

internal sealed record Claim(DraftFinding Finding, CiteKey Cite, string Extract);

internal sealed record FactKey(
    string Record, string Tag, string? Date, string? Place, string? Value, string Substructures, string? ReplacedCitations);

internal sealed record Asserted(DraftFinding Finding, DraftFact Fact, CiteKey Cite);

internal sealed record AssertedRelation(DraftFinding Finding, DraftRelation Relation, CiteKey? Cite);

/// <summary>Where a vital op lands among the instances the record already holds of its tag.</summary>
internal sealed record Placement(JsonObject? Match, bool Add, ExistingFact? Instance);
