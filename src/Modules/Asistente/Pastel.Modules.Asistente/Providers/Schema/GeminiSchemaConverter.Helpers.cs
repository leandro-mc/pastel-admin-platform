using System.Text.Json.Nodes;

namespace Pastel.Modules.Asistente.Providers.Schema;

/// <summary>Utilidades de <see cref="GeminiSchemaConverter"/>: tipos, notas para el modelo, fusión de <c>allOf</c> y copia de campos permitidos.</summary>
internal static partial class GeminiSchemaConverter
{
    private static (List<string> Types, bool Nullable) Types(JsonObject schema)
    {
        var names = schema["type"] switch
        {
            JsonValue value when value.TryGetValue<string>(out var single) => [single],
            JsonArray array => array.Select(t => t?.ToString() ?? string.Empty).ToList(),
            _ => new List<string>(),
        };
        return ([.. names.Where(n => n.Length > 0 && n != "null")], names.Contains("null"));
    }

    private static string Infer(JsonObject schema) =>
        schema["properties"] is not null ? "object" : schema["items"] is not null ? "array" : schema["enum"] is not null ? "string" : string.Empty;

    /// <summary>Notas para el modelo sobre restricciones que Gemini no puede recibir como campos.</summary>
    private static string? Hints(JsonObject schema, string type)
    {
        var hints = new List<string>();
        if (Text(schema, "format") is { } format && !(type == "string" && TextFormats.Contains(format))
            && !(type == "integer" && IntegerFormats.Contains(format)) && !(type == "number" && NumberFormats.Contains(format)))
        {
            hints.Add($"formato {format}");
        }

        if (type != "string" && schema["enum"] is JsonArray values)
        {
            hints.Add("valores permitidos: " + string.Join(", ", values.Select(v => v?.ToJsonString())));
        }
        else if (schema["const"] is { } constant)
        {
            hints.Add("valor fijo: " + constant.ToJsonString());
        }

        return hints.Count == 0 ? null : "(" + string.Join("; ", hints) + ")";
    }

    private static JsonObject MergeAllOf(JsonObject schema)
    {
        if (schema["allOf"] is not JsonArray parts)
        {
            return schema;
        }

        var merged = (JsonObject)schema.DeepClone();
        merged.Remove("allOf");
        foreach (var part in parts.OfType<JsonObject>())
        {
            foreach (var (key, value) in part.Where(p => p.Value is not null))
            {
                if (merged[key] is JsonObject current && value is JsonObject extra)
                {
                    foreach (var (name, item) in extra.Where(p => p.Value is not null))
                    {
                        current.TryAdd(name, item!.DeepClone());
                    }
                }
                else if (merged[key] is JsonArray list && value is JsonArray more)
                {
                    foreach (var item in more.Where(i => i is not null))
                    {
                        list.Add(item!.DeepClone());
                    }
                }
                else
                {
                    merged.TryAdd(key, value!.DeepClone());
                }
            }
        }

        return merged;
    }

    private static JsonObject WithDescription(JsonObject result, string? description, string? hint = null)
    {
        var text = string.Join(' ', new[] { description, hint, Text(result, "description") }.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct());
        if (text.Length > 0)
        {
            result["description"] = text;
        }

        return result;
    }

    private static string? Text(JsonObject schema, string key) =>
        schema[key] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static void CopyNumber(JsonObject from, JsonObject to, string key)
    {
        if (from[key] is JsonValue { } value && value.TryGetValue<double>(out _))
        {
            to[key] = value.DeepClone();
        }
    }
}
