using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pastel.Modules.Asistente.Providers.Schema;

/// <summary>
/// Adapta el esquema JSON de los argumentos de una herramienta (<c>AIFunctionDeclaration.JsonSchema</c>) a lo que admite cada proveedor.
/// Anthropic y OpenAI aceptan JSON Schema completo (<c>$ref</c>, <c>oneOf</c>, <c>additionalProperties</c>…): solo se asegura la raíz
/// <c>type: object</c> y se quita <c>$schema</c>. Gemini usa <c>parameters</c> (subconjunto de OpenAPI, ver <see cref="GeminiSchemaConverter"/>).
/// </summary>
internal static class ToolSchemaAdapter
{
    /// <summary><c>input_schema</c> de Anthropic.</summary>
    public static JsonObject ForAnthropic(JsonElement schema) => ForFullJsonSchema(schema);

    /// <summary><c>parameters</c> de OpenAI (sin modo estricto).</summary>
    public static JsonObject ForOpenAi(JsonElement schema) => ForFullJsonSchema(schema);

    /// <summary><c>parameters</c> de Gemini, o <see langword="null"/> si la herramienta no tiene argumentos (Gemini rechaza un objeto sin propiedades).</summary>
    public static JsonObject? ForGemini(JsonElement schema) => GeminiSchemaConverter.Convert(schema);

    private static JsonObject ForFullJsonSchema(JsonElement schema)
    {
        var root = Clone(schema) ?? [];
        root.Remove("$schema");
        root["type"] = "object";
        root["properties"] ??= new JsonObject();
        return root;
    }

    /// <summary>Copia profunda del esquema como objeto, o <see langword="null"/> si no es un objeto JSON.</summary>
    internal static JsonObject? Clone(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object ? JsonNode.Parse(schema.GetRawText()) as JsonObject : null;
}
