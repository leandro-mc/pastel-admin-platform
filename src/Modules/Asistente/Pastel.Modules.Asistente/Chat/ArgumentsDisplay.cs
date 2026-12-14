using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Argumentos de una llamada para mostrar en el chat: textos largos y listas enormes recortados (lo guardado y ejecutado nunca se recorta).</summary>
internal static class ArgumentsDisplay
{
    public const int MaxStringChars = 200;
    public const int MaxItems = 20;
    private const int MaxDepth = 6;

    public static JsonNode? From(string argumentsJson)
    {
        try
        {
            return Trim(JsonNode.Parse(argumentsJson), 0);
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private static JsonNode? Trim(JsonNode? node, int depth)
    {
        if (depth > MaxDepth)
        {
            return JsonValue.Create("…");
        }

        switch (node)
        {
            case JsonObject obj:
                var trimmedObject = new JsonObject();
                foreach (var (key, value) in obj.ToArray())
                {
                    trimmedObject[key] = Trim(value, depth + 1);
                }

                return trimmedObject;
            case JsonArray array:
                var trimmedArray = new JsonArray();
                foreach (var item in array.Take(MaxItems))
                {
                    trimmedArray.Add(Trim(item, depth + 1));
                }

                if (array.Count > MaxItems)
                {
                    trimmedArray.Add(JsonValue.Create($"… y {array.Count - MaxItems} más"));
                }

                return trimmedArray;
            case JsonValue value when value.TryGetValue<string>(out var text):
                return JsonValue.Create(text.Length > MaxStringChars ? text[..SafeCut(text, MaxStringChars)] + "…" : text);
            case null:
                return null;
            default:
                return node.DeepClone();
        }
    }

    private static int SafeCut(string text, int length) =>
        length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;
}
