using System.Text.Json;
using GedCore.Apply;
using GedFire.Mcp;

namespace GedCore.Tests;

/// <summary>
/// Guards ChangesetOpsCatalog (describe_changeset_ops's static reference
/// data) against drifting from the actual GedCore.Apply parser: every op's
/// "example" must parse via the real ChangeOp.ReadOp used by
/// validate_changeset/apply_changeset, not just look plausible. A field-name
/// typo or a field the real op no longer accepts fails here, not silently in
/// an agent's hands.
/// </summary>
public class ChangesetOpsCatalogTests
{
    // One line per case in ChangeOp.ReadOp's switch (GedCore/Apply/ChangeOp.cs)
    // -- keep this list and that switch in sync by hand; ContainsExactlyTheDialectsOpKinds
    // below only catches the two drifting apart, not which one is wrong.
    static readonly string[] ExpectedOpKinds =
    [
        "createOrUpdateVital", "createOrUpdateSpouse", "createOrUpdateChild", "createOrUpdateParent", "createOrUpdatePerson",
        "createOrUpdateSource", "createOrUpdateCitation", "createOrUpdateNote", "createOrUpdateMedia",
        "deleteVital", "deleteSpouse", "deleteChild", "deleteParent", "deletePerson", "deleteFamily",
        "deleteSource", "deleteCitation", "deleteCitationText", "deleteCitationPagePart", "deleteNote", "deleteMedia", "deleteMediaLink",
        "mergePerson", "mergeFamily", "createOrUpdateStructure", "deleteStructure",
    ];

    [Fact]
    public void ContainsExactlyTheDialectsOpKinds()
    {
        Assert.Equal(
            ExpectedOpKinds.OrderBy(k => k, StringComparer.Ordinal),
            ChangesetOpsCatalog.Ops.Select(o => o.Op).OrderBy(k => k, StringComparer.Ordinal));
    }

    public static IEnumerable<object[]> OpDescriptors() =>
        ChangesetOpsCatalog.Ops.Select(op => new object[] { op.Op });

    [Theory]
    [MemberData(nameof(OpDescriptors))]
    public void EveryOpsExample_ParsesAsThatExactOp(string opKind)
    {
        var descriptor = ChangesetOpsCatalog.Ops.Single(o => o.Op == opKind);
        string exampleJson = descriptor.Example.GetRawText();
        string changesetJson = $$"""{ "items": [ { "item": 1, "ops": [ {{exampleJson}} ] } ] }""";

        var changeset = Changeset.Parse(changesetJson);

        var op = Assert.Single(changeset.Items.Single().Ops);
        Assert.Equal(opKind, op.Kind);
    }

    [Fact]
    public void EveryField_IsDocumentedWithANonEmptyDescription()
    {
        foreach (var op in ChangesetOpsCatalog.Ops)
            foreach (var field in op.Fields)
            {
                Assert.False(string.IsNullOrWhiteSpace(field.Name), $"{op.Op}: field with a blank name");
                Assert.False(string.IsNullOrWhiteSpace(field.Type), $"{op.Op}.{field.Name}: blank type");
                Assert.False(string.IsNullOrWhiteSpace(field.Description), $"{op.Op}.{field.Name}: blank description");
            }
    }

    [Fact]
    public void EnvelopeExample_ParsesAsAWholeChangesetWithAtLeastOneItem()
    {
        var changeset = Changeset.Parse(ChangesetOpsCatalog.Envelope.Example.GetRawText());

        Assert.NotEmpty(changeset.Items);
        Assert.All(changeset.Items, item => Assert.NotEmpty(item.Ops));
    }

    [Fact]
    public void EveryExample_IsCanonical_AndTheChangesetSchemaAcceptsIt()
    {
        var schema = SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.Changeset);
        var changesets = ChangesetOpsCatalog.Ops
            .Select(op => $$"""{ "items": [ { "item": 1, "ops": [ {{op.Example.GetRawText()}} ] } ] }""")
            .Append(ChangesetOpsCatalog.Envelope.Example.GetRawText());

        foreach (string json in changesets)
        {
            using var document = JsonDocument.Parse(json);
            Assert.Empty(Changeset.Read(json).Errors);
            Assert.True(schema.Evaluate(document.RootElement).IsValid, json);
        }
    }

    [Fact]
    public async Task DescribeChangesetOpsTool_ReturnsTheCatalogAsStructuredContent()
    {
        var tool = new DescribeChangesetOpsTool(new ToolGate());

        var result = await tool.HandleAsync(default, CancellationToken.None);

        Assert.False(result.IsError);
        var structured = result.StructuredContent!.Value;
        Assert.Equal(ChangesetOpsCatalog.Ops.Count, structured.GetProperty("ops").GetArrayLength());
        Assert.True(structured.GetProperty("envelope").TryGetProperty("example", out _));

        // Every op's own example survives the round trip through JSON
        // serialization intact enough to still parse as that op.
        foreach (var opEl in structured.GetProperty("ops").EnumerateArray())
        {
            string kind = opEl.GetProperty("op").GetString()!;
            string exampleJson = opEl.GetProperty("example").GetRawText();
            var changeset = Changeset.Parse($$"""{ "items": [ { "item": 1, "ops": [ {{exampleJson}} ] } ] }""");
            Assert.Equal(kind, changeset.Items.Single().Ops.Single().Kind);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""["createOrUpdateVital","deleteStructure"]""")]
    public async Task DescribeChangesetOpsTool_ResultMeetsItsOwnOutputSchema(string? ops)
    {
        var tool = new DescribeChangesetOpsTool(new ToolGate());
        using var argument = JsonDocument.Parse(ops ?? "null");

        var result = await tool.HandleAsync(ops is null ? default : argument.RootElement, CancellationToken.None);

        var schema = Json.Schema.JsonSchema.FromText(DescribeChangesetOpsTool.OutputSchemaJson,
            new Json.Schema.BuildOptions { SchemaRegistry = new Json.Schema.SchemaRegistry() });
        var structured = result.StructuredContent!.Value;
        var evaluation = schema.Evaluate(structured, new Json.Schema.EvaluationOptions { OutputFormat = Json.Schema.OutputFormat.List });
        Assert.True(evaluation.IsValid, string.Join("; ", (evaluation.Details ?? []).Where(d => d.Errors is not null)
            .Select(d => $"{d.InstanceLocation}: {string.Join(", ", d.Errors!.Values)}")));
    }

    [Fact]
    public async Task DescribeChangesetOpsTool_WithOps_ReturnsOnlyThoseAndWhatTheyHold()
    {
        var tool = new DescribeChangesetOpsTool(new ToolGate());
        using var argument = JsonDocument.Parse("""["createOrUpdateVital"]""");

        var structured = (await tool.HandleAsync(argument.RootElement, CancellationToken.None)).StructuredContent!.Value;

        Assert.Equal("createOrUpdateVital", Assert.Single(structured.GetProperty("ops").EnumerateArray()).GetProperty("op").GetString());
        var names = structured.GetProperty("structures").EnumerateArray().Select(s => s.GetProperty("name").GetString()).ToList();
        Assert.Contains("citation", names);
        Assert.DoesNotContain("mergeFact", names);
    }

    [Fact]
    public async Task DescribeChangesetOpsTool_AnUnknownOp_IsRefusedByName()
    {
        var tool = new DescribeChangesetOpsTool(new ToolGate());
        using var argument = JsonDocument.Parse("""["orderFamilies"]""");

        var result = await tool.HandleAsync(argument.RootElement, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("unknown op orderFamilies", ((ModelContextProtocol.Protocol.TextContentBlock)result.Content[0]).Text);
    }
}
