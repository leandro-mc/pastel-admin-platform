using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;
using Result = Pastel.SharedKernel.Result;
using Pastel.SharedKernel;

namespace Pastel.Agents;

/// <summary>
/// Traduce el <see cref="Result{T}"/> de los manejadores de cada módulo (los mismos que usa la API web, con sus validaciones)
/// al resultado de una herramienta MCP. Un fallo esperable vuelve como error de la herramienta, con el código y el motivo
/// que el agente puede leer y corregir; nunca como excepción.
/// </summary>
public static class AgentResults
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static CallToolResult From<T>(Result<T> result) => result.IsFailure ? Fail(result.Error) : Ok(result.Value);

    public static CallToolResult From(Result result, string okMessage = "Listo.") =>
        result.IsFailure ? Fail(result.Error) : Ok(new { ok = true, message = okMessage });

    public static CallToolResult Ok(object? value) => new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(value, Options) }] };

    /// <summary>Un archivo (PDF, Word) como recurso incrustado, más una línea de texto que lo describe.</summary>
    public static CallToolResult File(byte[] bytes, string mimeType, string fileName) => new()
    {
        Content =
        [
            new TextContentBlock { Text = JsonSerializer.Serialize(new { fileName, mimeType, bytes = bytes.Length }, Options) },
            new EmbeddedResourceBlock
            {
                Resource = new BlobResourceContents
                {
                    Uri = "pastel://file/" + Uri.EscapeDataString(fileName),
                    MimeType = mimeType,
                    Blob = bytes,
                },
            },
        ],
    };

    public static CallToolResult Fail(Error error) => new()
    {
        IsError = true,
        Content =
        [
            new TextContentBlock
            {
                Text = JsonSerializer.Serialize(new { error = new { code = error.Code, message = error.Message, fields = error.Details } }, Options),
            },
        ],
    };

    public static CallToolResult Denied(string code, string message) => Fail(Error.Forbidden(code, message));

    /// <summary>El código estable (<c>error.code</c>) de un resultado de <see cref="Fail"/>; nulo si el texto no tiene esa forma.</summary>
    internal static string? ErrorCodeOf(CallToolResult result)
    {
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        if (text is null)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
