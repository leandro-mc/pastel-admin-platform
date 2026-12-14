using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Pastel.Modules.Asistente.Providers.Chat;

/// <summary>
/// Ensambla una llamada a herramienta que llega en fragmentos (Anthropic: <c>input_json_delta</c>; OpenAI: <c>tool_calls[].function.arguments</c>).
/// Solo al completarse se interpreta el JSON: una llamada con argumentos incompletos o inválidos NUNCA se entrega (<c>bad_response</c>).
/// </summary>
internal sealed class ToolCallBuilder
{
    private readonly StringBuilder _arguments = new();

    public string? Id { get; set; }

    public string? Name { get; set; }

    public void Append(string? fragment) => _arguments.Append(fragment);

    public FunctionCallContent Build()
    {
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name))
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }

        return new FunctionCallContent(Id, Name, ParseArguments(_arguments.ToString()));
    }

    /// <summary>Objeto de argumentos (los valores quedan como <see cref="JsonElement"/>); vacío equivale a «sin argumentos».</summary>
    public static Dictionary<string, object?> ParseArguments(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw ProviderErrors.Create(ProviderErrors.BadResponse);
            }

            return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone(), StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }
    }
}
