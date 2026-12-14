using System.Text.Json;
using System.Text.Json.Nodes;
using Pastel.Modules.Asistente.Providers.Schema;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class ToolSchemaAdapterTests
{
    private const string Complex = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "properties": {
            "title": { "type": "string", "description": "Título", "minLength": 1, "pattern": "^[a-z]" },
            "due": { "type": ["string", "null"], "format": "date-time" },
            "ref": { "type": "string", "format": "uuid", "description": "Id" },
            "priority": { "type": "integer", "enum": [1, 2, 3], "minimum": 1, "maximum": 3 },
            "kind": { "oneOf": [ { "type": "string", "enum": ["a", "b"] }, { "type": "integer" } ] },
            "owner": { "$ref": "#/$defs/Person" },
            "tags": { "type": "array", "items": { "type": "string" }, "minItems": 0, "maxItems": 5 },
            "extra": {},
            "free": { "type": "object", "additionalProperties": true },
            "maybe": { "anyOf": [ { "$ref": "#/$defs/Person" }, { "type": "null" } ] },
            "tree": { "$ref": "#/$defs/Node" }
          },
          "required": ["title", "ghost"],
          "additionalProperties": false,
          "$defs": {
            "Person": { "type": "object", "properties": { "name": { "type": "string" } }, "required": ["name"], "additionalProperties": false },
            "Node": { "type": "object", "properties": { "child": { "$ref": "#/$defs/Node" }, "label": { "type": "string" } } }
          }
        }
        """;

    private static JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void GeminiSchemaExpandsRefsAndDropsWhatGeminiRejects()
    {
        var result = ToolSchemaAdapter.ForGemini(Schema(Complex))!;

        var serialized = result.ToJsonString();
        foreach (var banned in new[] { "$ref", "$defs", "$schema", "oneOf", "additionalProperties", "pattern", "minLength", "\"type\":\"object\"", "\"string\"" })
        {
            Assert.DoesNotContain(banned, serialized, StringComparison.Ordinal);
        }

        var p = result["properties"]!;
        Assert.Equal("OBJECT", (string)result["type"]!);
        Assert.Equal(["title"], result["required"]!.AsArray().Select(n => (string)n!));
        Assert.Equal("Título", (string)p["title"]!["description"]!);
        Assert.Equal("STRING", (string)p["due"]!["type"]!);
        Assert.True((bool)p["due"]!["nullable"]!);
        Assert.Equal("date-time", (string)p["due"]!["format"]!);
        Assert.Null(p["ref"]!["format"]);
        Assert.Contains("formato uuid", (string)p["ref"]!["description"]!, StringComparison.Ordinal);
        Assert.Equal("INTEGER", (string)p["priority"]!["type"]!);
        Assert.Null(p["priority"]!["enum"]);
        Assert.Contains("valores permitidos: 1, 2, 3", (string)p["priority"]!["description"]!, StringComparison.Ordinal);
        Assert.Equal(2, p["kind"]!["anyOf"]!.AsArray().Count);
        Assert.Equal("OBJECT", (string)p["owner"]!["type"]!);
        Assert.Equal("STRING", (string)p["owner"]!["properties"]!["name"]!["type"]!);
        Assert.Equal("ARRAY", (string)p["tags"]!["type"]!);
        Assert.Equal(5, (int)p["tags"]!["maxItems"]!);
        Assert.Equal("STRING", (string)p["extra"]!["type"]!);
        Assert.Contains("JSON", (string)p["extra"]!["description"]!, StringComparison.Ordinal);
        Assert.Equal("STRING", (string)p["free"]!["type"]!);
        Assert.Equal("OBJECT", (string)p["maybe"]!["type"]!);
        Assert.True((bool)p["maybe"]!["nullable"]!);
        // El árbol recursivo se expande una vez y se corta sin romper la solicitud.
        Assert.Equal("OBJECT", (string)p["tree"]!["type"]!);
        Assert.Equal("STRING", (string)p["tree"]!["properties"]!["child"]!["type"]!);
    }

    [Fact]
    public void GeminiHasNoParametersWhenTheToolTakesNone()
    {
        Assert.Null(ToolSchemaAdapter.ForGemini(Schema("""{"type":"object","properties":{}}""")));
        Assert.Null(ToolSchemaAdapter.ForGemini(Schema("{}")));
        Assert.Null(ToolSchemaAdapter.ForGemini(default));
    }

    [Fact]
    public void AnthropicAndOpenAiKeepFullJsonSchemaButDropDollarSchemaAndFixTheRoot()
    {
        foreach (var result in new[] { ToolSchemaAdapter.ForAnthropic(Schema(Complex)), ToolSchemaAdapter.ForOpenAi(Schema(Complex)) })
        {
            Assert.Null(result["$schema"]);
            Assert.Equal("object", (string)result["type"]!);
            Assert.Equal("#/$defs/Person", (string)result["properties"]!["owner"]!["$ref"]!);
            Assert.NotNull(result["properties"]!["kind"]!["oneOf"]);
            Assert.False((bool)result["additionalProperties"]!);
        }

        Wire.AssertJson("""{"type":"object","properties":{}}""", ToolSchemaAdapter.ForOpenAi(default));
        Wire.AssertJson("""{"type":"object","properties":{}}""", ToolSchemaAdapter.ForAnthropic(Schema("""{"type":"object"}""")));
    }

    [Fact]
    public void ConvertingDoesNotMutateTheOriginalSchema()
    {
        var source = Schema(Complex);
        _ = ToolSchemaAdapter.ForGemini(source);
        _ = ToolSchemaAdapter.ForOpenAi(source);

        Assert.Equal(JsonNode.Parse(Complex)!.ToJsonString(), JsonNode.Parse(source.GetRawText())!.ToJsonString());
    }
}
