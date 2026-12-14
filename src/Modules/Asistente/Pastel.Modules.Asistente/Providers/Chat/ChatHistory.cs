using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace Pastel.Modules.Asistente.Providers.Chat;

/// <summary>Resultado de una herramienta ya resuelto para enviar al proveedor (nombre incluido: Gemini lo exige).</summary>
internal sealed record ToolResultItem(string CallId, string Name, string Text, bool IsError);

/// <summary>Turno neutral de la conversación: lo que cada proveedor traduce a su formato nativo.</summary>
internal abstract record ChatTurn;

/// <summary>Texto de la persona.</summary>
internal sealed record UserTurn(string Text) : ChatTurn;

/// <summary>Turno del modelo: <see cref="TextContent"/> y <see cref="FunctionCallContent"/> en orden, con sus campos opacos.</summary>
internal sealed record AssistantTurn(IReadOnlyList<AIContent> Parts) : ChatTurn
{
    public IEnumerable<FunctionCallContent> Calls => Parts.OfType<FunctionCallContent>();

    /// <summary>Partes con contenido real (sin los textos vacíos que solo llevan una firma opaca): lo que Anthropic y OpenAI aceptan.</summary>
    public IEnumerable<AIContent> VisibleParts => Parts.Where(p => p is FunctionCallContent || p is TextContent { Text.Length: > 0 });

    public string Text => string.Concat(Parts.OfType<TextContent>().Select(t => t.Text));
}

/// <summary>Todos los resultados de las llamadas del turno anterior del modelo, en el orden de las llamadas.</summary>
internal sealed record ToolResultsTurn(IReadOnlyList<ToolResultItem> Results) : ChatTurn;

/// <summary>Conversación lista para traducir: prompt de sistema y turnos alternados, siempre con cada llamada seguida de su resultado.</summary>
internal sealed record PreparedChat(string? System, IReadOnlyList<ChatTurn> Turns);

/// <summary>
/// Normaliza el historial de <c>Microsoft.Extensions.AI</c> para los tres proveedores, que comparten estas reglas: el sistema va aparte,
/// los turnos del mismo rol se unen, no hay texto vacío y cada llamada a herramienta tiene su resultado justo después (si falta uno por
/// una interrupción se completa con un error, y un resultado sin llamada se descarta), porque cualquiera de ellos rechaza lo contrario.
/// </summary>
internal static class ChatHistory
{
    /// <summary>Propiedad opcional de <see cref="FunctionResultContent"/>: verdadera si el resultado es un error de la herramienta.</summary>
    public const string IsErrorProperty = "isError";

    /// <summary>Firma opaca de Gemini (<c>thoughtSignature</c>), guardada en <see cref="AIContent.AdditionalProperties"/> para devolverla tal cual.</summary>
    public const string ThoughtSignatureProperty = "thoughtSignature";

    public const string EmptyResultText = "(sin contenido)";
    public const string MissingResultText = "La herramienta no devolvió un resultado porque la acción se interrumpió.";
    private const string ToolFailedText = "La herramienta falló.";

    private sealed record RawResult(string CallId, string Text, bool IsError);

    private sealed record RawResultsTurn(List<RawResult> Results) : ChatTurn;

    public static PreparedChat Prepare(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var system = new List<string>();
        if (!string.IsNullOrWhiteSpace(options?.Instructions))
        {
            system.Add(options.Instructions.Trim());
        }

        var raw = new List<ChatTurn>();
        foreach (var message in messages)
        {
            if (message.Role == ChatRole.System)
            {
                var text = JoinText(message.Contents);
                if (text.Length > 0)
                {
                    system.Add(text);
                }

                continue;
            }

            var results = message.Contents.OfType<FunctionResultContent>().Select(ToRawResult).ToList();
            if (results.Count > 0)
            {
                AddRaw(raw, new RawResultsTurn(results));
            }

            if (message.Role == ChatRole.Assistant)
            {
                var parts = message.Contents.Where(IsAssistantPart).ToList();
                if (parts.Count > 0)
                {
                    AddRaw(raw, new AssistantTurn(parts));
                }
            }
            else if (message.Role != ChatRole.Tool && JoinText(message.Contents) is { Length: > 0 } userText)
            {
                AddRaw(raw, new UserTurn(userText));
            }
        }

        return new PreparedChat(system.Count == 0 ? null : string.Join("\n\n", system), Resolve(raw));
    }

    /// <summary>Texto de un resultado de herramienta, tal como el modelo debe leerlo (JSON o mensaje).</summary>
    public static string ResultText(FunctionResultContent result)
    {
        var text = result.Result switch
        {
            null => result.Exception is null ? string.Empty : ToolFailedText,
            string s => s,
            JsonElement { ValueKind: JsonValueKind.String } e => e.GetString() ?? string.Empty,
            JsonElement e => e.GetRawText(),
            JsonNode n => n.ToJsonString(),
            var other => JsonSerializer.Serialize(other),
        };
        return string.IsNullOrWhiteSpace(text) ? EmptyResultText : text;
    }

    /// <summary>Valor de texto de una propiedad opaca, venga como <see cref="string"/> o ya rehidratada como <see cref="JsonElement"/>.</summary>
    public static string? GetText(AIContent content, string key) => content.AdditionalProperties?.GetValueOrDefault(key) switch
    {
        string s when s.Length > 0 => s,
        JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
        _ => null,
    };

    /// <summary>Identificador seguro para el proveedor (letras, dígitos, <c>_</c> y <c>-</c>; ≤ 40). Igual en la llamada y en su resultado.</summary>
    public static string SafeId(string id)
    {
        var builder = new StringBuilder(Math.Min(id.Length, 40));
        foreach (var c in id.Take(40))
        {
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        }

        return builder.Length == 0 ? "call" : builder.ToString();
    }

    /// <summary>Argumentos de una llamada como objeto JSON (siempre un objeto, aunque falten).</summary>
    public static JsonObject ArgumentsNode(FunctionCallContent call) =>
        call.Arguments is { Count: > 0 } arguments && JsonSerializer.SerializeToNode(arguments) is JsonObject node ? node : [];

    private static bool IsAssistantPart(AIContent content) => content switch
    {
        TextContent text => text.Text.Length > 0 || GetText(text, ThoughtSignatureProperty) is not null,
        FunctionCallContent call => !call.InformationalOnly && !string.IsNullOrWhiteSpace(call.Name),
        _ => false,
    };

    private static RawResult ToRawResult(FunctionResultContent result)
    {
        var isError = result.Exception is not null
            || result.AdditionalProperties?.GetValueOrDefault(IsErrorProperty) is true or JsonElement { ValueKind: JsonValueKind.True };
        return new RawResult(result.CallId, ResultText(result), isError);
    }

    private static string JoinText(IEnumerable<AIContent> contents) =>
        string.Join("\n", contents.OfType<TextContent>().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t))).Trim();

    private static void AddRaw(List<ChatTurn> turns, ChatTurn turn)
    {
        switch (turns.LastOrDefault(), turn)
        {
            case (UserTurn last, UserTurn next):
                turns[^1] = new UserTurn(last.Text + "\n\n" + next.Text);
                break;
            case (AssistantTurn last, AssistantTurn next):
                turns[^1] = new AssistantTurn([.. last.Parts, .. next.Parts]);
                break;
            case (RawResultsTurn last, RawResultsTurn next):
                last.Results.AddRange(next.Results);
                break;
            default:
                turns.Add(turn);
                break;
        }
    }

    /// <summary>Empareja cada llamada con su resultado (completando los que faltan) y descarta los resultados huérfanos.</summary>
    private static List<ChatTurn> Resolve(List<ChatTurn> raw)
    {
        var turns = new List<ChatTurn>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            switch (raw[i])
            {
                case AssistantTurn assistant:
                    turns.Add(assistant);
                    var calls = assistant.Calls.ToList();
                    if (calls.Count == 0)
                    {
                        break;
                    }

                    var provided = i + 1 < raw.Count && raw[i + 1] is RawResultsTurn next ? next.Results : [];
                    turns.Add(new ToolResultsTurn([.. calls.Select(call => Match(call, provided))]));
                    i += provided.Count > 0 ? 1 : 0;
                    break;
                case UserTurn user:
                    turns.Add(user);
                    break;
            }
        }

        return turns;
    }

    private static ToolResultItem Match(FunctionCallContent call, List<RawResult> provided) =>
        provided.FirstOrDefault(r => r.CallId == call.CallId) is { } found
            ? new ToolResultItem(call.CallId, call.Name, found.Text, found.IsError)
            : new ToolResultItem(call.CallId, call.Name, MissingResultText, true);
}
