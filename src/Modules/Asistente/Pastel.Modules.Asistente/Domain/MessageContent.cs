using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Pastel.Modules.Asistente.Domain;

/// <summary>
/// Contenido canónico de un mensaje: la lista de <see cref="AIContent"/> de <c>Microsoft.Extensions.AI</c> serializada con sus opciones
/// estándar, con los campos opacos del proveedor (<c>AdditionalProperties</c>, p. ej. la firma de pensamiento de Gemini) incluidos para
/// reenviarlos tal cual en el turno siguiente.
/// </summary>
internal static class MessageContent
{
    private static readonly JsonSerializerOptions Options = AIJsonUtilities.DefaultOptions;

    public static string Serialize(IEnumerable<AIContent> contents) =>
        JsonSerializer.Serialize(contents.ToList(), Options);

    public static string Text(string text) => Serialize([new TextContent(text)]);

    /// <summary>Lee el contenido guardado; si la fila no se puede leer (versión antigua o dañada) devuelve una lista vacía en vez de romper la conversación.</summary>
    public static IList<AIContent> Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<AIContent>>(json, Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Texto de un resultado de herramienta. Al leer de la base, <see cref="FunctionResultContent.Result"/> llega como <see cref="JsonElement"/>:
    /// se normaliza a texto para que los proveedores reciban siempre el mismo tipo que al escribirlo.
    /// </summary>
    public static string ResultText(FunctionResultContent result) => result.Result switch
    {
        null => string.Empty,
        string text => text,
        JsonElement { ValueKind: JsonValueKind.String } element => element.GetString() ?? string.Empty,
        JsonElement element => element.GetRawText(),
        var other => other.ToString() ?? string.Empty,
    };
}
