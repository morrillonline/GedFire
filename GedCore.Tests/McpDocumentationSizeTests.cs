using System.Text.Json;
using GedFire.Mcp;

namespace GedCore.Tests;

/// <summary>Every agent pays for these strings, so they have a ceiling.</summary>
public class McpDocumentationSizeTests
{
    const int LongestTool = 500;
    const int LongestField = 300;

    [Fact]
    public void NoToolDescription_IsOverItsLimit()
    {
        var tooLong = McpToolCollectionFactory.Describe().Where(t => t.Description!.Length > LongestTool);

        Assert.Empty(tooLong.Select(t => $"{t.Name}: {t.Description!.Length}"));
    }

    [Fact]
    public void NoFieldDescription_IsOverItsLimit()
    {
        var tooLong = McpToolCollectionFactory.Describe()
            .SelectMany(t => new[] { t.InputSchema, t.OutputSchema!.Value })
            .SelectMany(Descriptions)
            .Where(d => d.Length > LongestField);

        Assert.Empty(tooLong.Distinct());
    }

    static IEnumerable<string> Descriptions(JsonElement node) => node.ValueKind switch
    {
        JsonValueKind.Object => node.EnumerateObject().SelectMany(p =>
            p.Name == "description" && p.Value.ValueKind == JsonValueKind.String ? [p.Value.GetString()!] : Descriptions(p.Value)),
        JsonValueKind.Array => node.EnumerateArray().SelectMany(Descriptions),
        _ => [],
    };
}
