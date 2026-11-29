using GedCore.Ged70;
using GedCore.Validate;

namespace GedCore.Tests;

/// <summary>Shared builders for the plausibility rule tests: parse an in-memory document and find a finding by code.</summary>
internal static class PlausibilityTestDocuments
{
    public static GedDocument Parse(string ged) => Ged70Parser.Parse(ged.Replace("\r\n", "\n"));

    public static GedDiagnostic Single(GedDocument doc, string code)
    {
        var diags = PlausibilityChecker.Check(doc);
        var matches = diags.Where(d => d.Code == code).ToList();
        Assert.True(matches.Count >= 1, $"expected at least one {code} diagnostic, got: {string.Join(", ", diags.Select(d => d.Code))}");
        return matches[0];
    }
}
