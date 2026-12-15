using System.Text;
using System.Text.Json;
using GedFire.Mcp;

namespace GedCore.Tests;

public class FindingDraftHashTests
{
    // The expected hashes are what a review lock kept by a script computes for the same file:
    // sha256 of JSON.stringify({ draft: file.draft || null, argument: file.argument || null }).
    const string Finding = """
        { "draft": { "id": "F-900", "extract": "Ægir \"the elder\" died 3\tMarch 1860;\nburied at Larkspur — 100% sure. \\ 😀", "source": { "name": "Fictional Register", "locator": "p. 9", "class": "original", "information": "primary" }, "target": { "xref": "@I1@" }, "facts": [ { "record": "@I1@", "fact": "DEAT", "date": "3 MAR 1860", "quay": 3, "weight": 1.50 } ] }, "argument": { "anchors": [ "Only Ægir in Larkspur." ], "identity": "Surveyed." }, "meta": { "status": "new" } }
        """;

    const string FindingHash = "ee67ddcddff4cd5f1168f320875422f5a88d60d7fe317832d49d52c63dc25a9e";

    static byte[] Utf8(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void AFindingFilesHash_IsTheOneAScriptedLockComputes()
    {
        Assert.Equal(FindingHash, FindingDraftHash.OfFile(Utf8(Finding)));
        Assert.Equal("24cb91e3c918cd8d5f27c4fb633a7e138e5043a37f8c3efd6dee07b7766424fc",
            FindingDraftHash.OfFile(Utf8("""{ "draft": { "id": "F-901", "extract": "x" }, "meta": {} }""")));
    }

    [Fact]
    public void TheHash_IgnoresMetaLayoutAndAByteOrderMark_AndFollowsTheDraftAndTheArgument()
    {
        string reformatted = Finding.Replace("\"status\": \"new\"", "\"status\": \"applied\", \"log\": [1]").Replace("{ \"draft\": {", "{\n  \"draft\":   {");
        byte[] withMark = [0xEF, 0xBB, 0xBF, .. Utf8(Finding)];

        Assert.Equal(FindingHash, FindingDraftHash.OfFile(Utf8(reformatted)));
        Assert.Equal(FindingHash, FindingDraftHash.OfFile(withMark));
        Assert.NotEqual(FindingHash, FindingDraftHash.OfFile(Utf8(Finding.Replace("\"quay\": 3", "\"quay\": 2"))));
        Assert.NotEqual(FindingHash, FindingDraftHash.OfFile(Utf8(Finding.Replace("Surveyed.", "Surveyed again."))));
    }

    [Fact]
    public void AFileThatIsNotAJsonObject_HasNoHash_AndAnInlineEntryIsItsOwnDraft()
    {
        using var entry = JsonDocument.Parse("""{ "id": "F-901", "extract": "x" }""");

        Assert.Null(FindingDraftHash.OfFile(Utf8("{ nope")));
        Assert.Null(FindingDraftHash.OfFile(Utf8("[]")));
        Assert.Equal("24cb91e3c918cd8d5f27c4fb633a7e138e5043a37f8c3efd6dee07b7766424fc", FindingDraftHash.OfEntry(entry.RootElement));
    }
}
