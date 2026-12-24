using System.Text.Json;
using System.Text.Json.Nodes;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The describe_schemas MCP tool: the same versioned schemas `gedfire schema`
// prints, for a caller that reaches GedFire only over MCP.
// Static reference data; never reads the bound document.
// ---------------------------------------------------------------------------

public sealed class DescribeSchemasTool
{
    public const string ToolName = "describe_schemas";

    public const string Title = "Describe Schemas";

    public const string Description =
        "Return the versioned JSON Schemas of GedFire's file contracts: finding, finding-file, record, argument, " +
        "changeset, cards, changeset-report, draft-report and correlation. Pass name for one. Reads nothing.";

    public static readonly string InputSchemaJson = $$"""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "name": { "type": "string", "enum": [{{string.Join(", ", SchemaCatalog.Names.Select(n => $"\"{n}\""))}}], "description": "The one schema to return; omit for all." }
          }
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "schemas": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "name": { "type": "string" },
                  "version": { "type": "string", "description": "<major>.<minor>, the schema's x-schemaVersion." },
                  "id": { "type": "string", "description": "The schema's $id; it changes with the major version." },
                  "schema": { "type": "object", "description": "The standalone JSON Schema document." }
                },
                "required": ["name", "version", "id", "schema"]
              }
            }
          },
          "required": ["schemas"]
        }
        """;

    readonly ToolGate _gate;

    public DescribeSchemasTool(ToolGate gate) =>
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(JsonElement? name = null, CancellationToken cancellationToken = default) =>
        HandleAsync(name ?? default, cancellationToken);

    public Task<CallToolResult> HandleAsync(JsonElement name, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, _ => Task.FromResult(Execute(name)), cancellationToken);

    static CallToolResult Execute(JsonElement name)
    {
        if (!ToolArguments.TryReadOptionalString(name, "name", out string? wanted, out string? error))
            return CallToolResults.Error(error!);
        IReadOnlyList<PublishedSchema> schemas = SchemaCatalog.All;
        if (wanted is not null)
        {
            if (SchemaCatalog.Find(wanted) is not { } one)
                return CallToolResults.Error($"name must be one of {string.Join(", ", SchemaCatalog.Names)}, got \"{wanted}\".");
            schemas = [one];
        }
        return CallToolResults.Success(
            new DescribeSchemasResult([.. schemas.Select(s => new DescribedSchema(s.Name, s.Version, s.Id, s.Document()))]),
            CallToolResults.JsonOptions);
    }
}

public sealed record DescribeSchemasResult(IReadOnlyList<DescribedSchema> Schemas);

public sealed record DescribedSchema(string Name, string Version, string Id, JsonObject Schema);
