using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The describe_changeset_ops MCP tool: returns the changeset envelope shape,
// its structures and the full op dialect catalog (see ChangesetOpsCatalog) so an agent
// can compose a valid changeset for validate_changeset/apply_changeset
// without external documentation or trial-and-error against error messages.
// Pure static reference data -- no DocumentSession, no bound-file argument,
// available regardless of --read-only.
// ---------------------------------------------------------------------------

public sealed class DescribeChangesetOpsTool
{
    public const string ToolName = "describe_changeset_ops";

    public const string Title = "Describe Changeset Operations";

    public const string Description =
        "Return the changeset contract: the envelope, the ops with their fields and examples, and the structures they" +
        " hold. Call it before writing or editing a changeset by hand. Reads nothing.";

    public static readonly string InputSchemaJson = $$"""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "ops": { "type": "array", "items": { "type": "string", "enum": [{{string.Join(", ", ChangesetOpsCatalog.Ops.Select(o => $"\"{o.Op}\""))}}] }, "description": "The ops to return, with only the structures they hold; omit for the whole contract." }
          }
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "envelope": {
              "type": "object",
              "additionalProperties": false,
              "description": "The changeset file's own wrapper, independent of any op.",
              "properties": {
                "description": { "type": "string" },
                "example": { "description": "One complete, valid changeset file." }
              },
              "required": ["description", "example"]
            },
            "structures": {
              "type": "array",
              "description": "Every object the envelope and the ops hold, by the name an op's field type gives.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "name": { "type": "string" },
                  "description": { "type": "string" },
                  "fields": { "$ref": "#/$defs/fields" }
                },
                "required": ["name", "description", "fields"]
              }
            },
            "ops": {
              "type": "array",
              "description": "Every op kind the v2 dialect defines.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "op": { "type": "string", "description": "The exact \"op\" value to use in a changeset." },
                  "verb": { "type": "string", "enum": ["createOrUpdate", "delete", "merge"] },
                  "noun": { "type": "string" },
                  "summary": { "type": "string", "description": "What this op does and its idempotency/no-op rule." },
                  "fields": { "$ref": "#/$defs/fields" },
                  "example": { "description": "One complete, valid op object for this \"op\" value." }
                },
                "required": ["op", "verb", "noun", "summary", "fields", "example"]
              }
            }
          },
          "required": ["envelope", "structures", "ops"],
          "$defs": {
            "fields": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "name": { "type": "string" },
                  "type": { "type": "string", "description": "string, integer, boolean, array of string, object (<structure>), array of <structure>, or array of op; an enumerated string lists its values." },
                  "required": { "type": "boolean" },
                  "description": { "type": "string" }
                },
                "required": ["name", "type", "required", "description"]
              }
            }
          }
        }
        """;

    readonly ToolGate _gate;

    public DescribeChangesetOpsTool(ToolGate gate) =>
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // The delegate McpServerTool.Create binds arguments to and invokes.
    Task<CallToolResult> InvokeAsync(JsonElement? ops = null, CancellationToken cancellationToken = default) =>
        HandleAsync(ops ?? default, cancellationToken);

    public Task<CallToolResult> HandleAsync(JsonElement ops, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, _ => Task.FromResult(Execute(ops)), cancellationToken);

    static CallToolResult Execute(JsonElement ops)
    {
        if (!ToolArguments.TryReadOptionalStringList(ops, "ops", out var wanted, out string? error))
            return CallToolResults.Error(error!);
        var unknown = wanted.Where(name => ChangesetOpsCatalog.Ops.All(o => o.Op != name)).ToList();
        if (unknown.Count > 0)
            return CallToolResults.Error($"unknown op {string.Join(", ", unknown)}; the ops are {string.Join(", ", ChangesetOpsCatalog.Ops.Select(o => o.Op))}.");
        var result = wanted.Count == 0
            ? new DescribeChangesetOpsResult(ChangesetOpsCatalog.Envelope, ChangesetOpsCatalog.Structures, ChangesetOpsCatalog.Ops)
            : new DescribeChangesetOpsResult(ChangesetOpsCatalog.Envelope,
                ChangesetOpsCatalog.StructuresOf(wanted), [.. ChangesetOpsCatalog.Ops.Where(o => wanted.Contains(o.Op))]);
        return CallToolResults.Success(result, CallToolResults.JsonOptions);
    }
}
