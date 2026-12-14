using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pastel.Modules.Asistente.Providers.Schema;

/// <summary>
/// Convierte un esquema JSON al subconjunto de OpenAPI que Gemini acepta en <c>functionDeclarations[].parameters</c>. Decisión: se usa
/// <c>parameters</c> y no <c>parametersJsonSchema</c> porque funciona en todas las versiones de la API y modelos, y un campo no admitido
/// hace fallar TODA la solicitud (400). Reglas: tipos en mayúsculas; <c>$ref</c> y <c>$defs</c> se expanden (límite de profundidad);
/// <c>oneOf</c> y <c>anyOf</c> pasan a <c>anyOf</c> y <c>null</c> a <c>nullable</c>; <c>allOf</c> se funde; se descartan <c>$schema</c>,
/// <c>additionalProperties</c>, <c>default</c>, <c>pattern</c>, longitudes y todo campo desconocido; <c>format</c> solo si Gemini lo admite;
/// <c>enum</c> solo en textos. Lo que se pierde (formato, valores no textuales) se anota en la descripción para que el modelo lo sepa.
/// Un valor libre (sin tipo) o un objeto sin propiedades no existe en este subconjunto: pasa a texto con la indicación de enviar JSON.
/// </summary>
internal static partial class GeminiSchemaConverter
{
    private const int MaxDepth = 16;
    private const string AnyHint = "Escribe aquí el valor como JSON serializado en un texto.";

    private static readonly HashSet<string> TextFormats = ["date-time", "enum"];
    private static readonly HashSet<string> IntegerFormats = ["int32", "int64"];
    private static readonly HashSet<string> NumberFormats = ["float", "double"];

    public static JsonObject? Convert(JsonElement schema)
    {
        if (ToolSchemaAdapter.Clone(schema) is not { } root)
        {
            return null;
        }

        var context = new Context(Definitions(root));
        var converted = Node(root, context, 0);
        return converted["properties"] is JsonObject { Count: > 0 } && converted["type"]?.GetValue<string>() == "OBJECT" ? converted : null;
    }

    private sealed class Context(IReadOnlyDictionary<string, JsonNode> definitions)
    {
        public IReadOnlyDictionary<string, JsonNode> Definitions { get; } = definitions;

        public HashSet<string> ActiveRefs { get; } = [];
    }

    private static Dictionary<string, JsonNode> Definitions(JsonObject root)
    {
        var definitions = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var (prefix, key) in new[] { ("#/$defs/", "$defs"), ("#/definitions/", "definitions") })
        {
            if (root[key] is JsonObject block)
            {
                foreach (var (name, value) in block.Where(p => p.Value is not null))
                {
                    definitions[prefix + name] = value!;
                }
            }
        }

        return definitions;
    }

    private static JsonObject Node(JsonNode? source, Context context, int depth)
    {
        if (source is not JsonObject schema || depth > MaxDepth)
        {
            return Any(null);
        }

        if (schema["$ref"] is JsonValue refValue && refValue.TryGetValue<string>(out var reference))
        {
            return FollowReference(schema, reference, context, depth);
        }

        schema = MergeAllOf(schema);
        var description = Text(schema, "description");
        var alternatives = (schema["anyOf"] ?? schema["oneOf"]) as JsonArray;
        if (alternatives is not null)
        {
            return Alternatives(alternatives, description, context, depth);
        }

        var (types, nullable) = Types(schema);
        if (types.Count > 1)
        {
            return Union(schema, types, nullable, description, context, depth);
        }

        var type = types.Count == 1 ? types[0] : Infer(schema);
        var result = type switch
        {
            "object" => ObjectNode(schema, context, depth),
            "array" => ArrayNode(schema, context, depth),
            "string" => TextNode(schema),
            "integer" or "number" => NumberNode(schema, type),
            "boolean" => new JsonObject { ["type"] = "BOOLEAN" },
            _ => Any(null),
        };
        if (nullable)
        {
            result["nullable"] = true;
        }

        return WithDescription(result, description, Hints(schema, type));
    }

    private static JsonObject FollowReference(JsonObject schema, string reference, Context context, int depth)
    {
        if (!context.Definitions.TryGetValue(reference, out var target) || !context.ActiveRefs.Add(reference))
        {
            return Any(Text(schema, "description"));
        }

        try
        {
            var resolved = Node(target, context, depth + 1);
            return Text(schema, "description") is { } own && resolved["description"] is null ? WithDescription(resolved, own) : resolved;
        }
        finally
        {
            context.ActiveRefs.Remove(reference);
        }
    }

    private static JsonObject Alternatives(JsonArray options, string? description, Context context, int depth)
    {
        var nullable = options.Any(o => o is JsonObject { } obj && obj["type"]?.ToString() == "null");
        var real = options.Where(o => !(o is JsonObject { } obj && obj["type"]?.ToString() == "null")).ToList();
        if (real.Count == 0)
        {
            return Any(description);
        }

        JsonObject result;
        if (real.Count == 1)
        {
            result = Node(real[0], context, depth + 1);
        }
        else
        {
            result = new JsonObject { ["anyOf"] = new JsonArray([.. real.Select(o => (JsonNode)Node(o, context, depth + 1))]) };
        }

        if (nullable)
        {
            result["nullable"] = true;
        }

        return WithDescription(result, description);
    }

    private static JsonObject Union(JsonObject schema, List<string> types, bool nullable, string? description, Context context, int depth)
    {
        var options = types.Select(t =>
        {
            var clone = (JsonObject)schema.DeepClone();
            clone["type"] = t;
            clone.Remove("description");
            return (JsonNode)Node(clone, context, depth + 1);
        });
        var result = new JsonObject { ["anyOf"] = new JsonArray([.. options]) };
        if (nullable)
        {
            result["nullable"] = true;
        }

        return WithDescription(result, description);
    }

    private static JsonObject ObjectNode(JsonObject schema, Context context, int depth)
    {
        var properties = new JsonObject();
        if (schema["properties"] is JsonObject source)
        {
            foreach (var (name, value) in source)
            {
                properties[name] = Node(value, context, depth + 1);
            }
        }

        if (properties.Count == 0)
        {
            // Un objeto libre no existe en el subconjunto de Gemini (rechaza OBJECT sin propiedades).
            return depth == 0 ? new JsonObject { ["type"] = "OBJECT" } : Any(null);
        }

        var result = new JsonObject { ["type"] = "OBJECT", ["properties"] = properties };
        if (schema["required"] is JsonArray required)
        {
            var names = required.Select(r => r?.GetValue<string>()).Where(n => n is not null && properties.ContainsKey(n)).ToList();
            if (names.Count > 0)
            {
                result["required"] = new JsonArray([.. names.Select(n => (JsonNode)JsonValue.Create(n)!)]);
            }
        }

        return result;
    }

    private static JsonObject ArrayNode(JsonObject schema, Context context, int depth)
    {
        var result = new JsonObject { ["type"] = "ARRAY", ["items"] = Node(schema["items"], context, depth + 1) };
        CopyNumber(schema, result, "minItems");
        CopyNumber(schema, result, "maxItems");
        return result;
    }

    private static JsonObject TextNode(JsonObject schema)
    {
        var result = new JsonObject { ["type"] = "STRING" };
        if (schema["enum"] is JsonArray values && values.All(v => v is JsonValue value && value.TryGetValue<string>(out _)))
        {
            result["enum"] = values.DeepClone();
        }

        if (Text(schema, "format") is { } format && TextFormats.Contains(format))
        {
            result["format"] = format;
        }

        return result;
    }

    private static JsonObject NumberNode(JsonObject schema, string type)
    {
        var result = new JsonObject { ["type"] = type == "integer" ? "INTEGER" : "NUMBER" };
        if (Text(schema, "format") is { } format && (type == "integer" ? IntegerFormats : NumberFormats).Contains(format))
        {
            result["format"] = format;
        }

        CopyNumber(schema, result, "minimum");
        CopyNumber(schema, result, "maximum");
        return result;
    }

    /// <summary>Valor libre: Gemini no lo admite, así que se pide como JSON serializado en un texto.</summary>
    private static JsonObject Any(string? description) =>
        WithDescription(new JsonObject { ["type"] = "STRING" }, description, AnyHint);
}
