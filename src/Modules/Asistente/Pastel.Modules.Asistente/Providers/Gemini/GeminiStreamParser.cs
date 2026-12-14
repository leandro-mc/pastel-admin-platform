using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Gemini;

/// <summary>
/// Flujo de <c>streamGenerateContent?alt=sse</c>: cada evento trae <c>candidates[0].content.parts</c> (texto o <c>functionCall</c> completa),
/// <c>usageMetadata</c> acumulado y, al final, <c>finishReason</c>. No hay evento de cierre: el flujo termina bien solo si llegó un
/// <c>finishReason</c> (o un bloqueo de <c>promptFeedback</c>); si no, se considera cortado. Una llamada puede no traer <c>id</c>: se genera uno
/// único. La firma opaca <c>thoughtSignature</c> se conserva en <see cref="AIContent.AdditionalProperties"/> de la parte.
/// </summary>
internal sealed class GeminiStreamParser(ProviderTransport transport) : IStreamParser
{
    private const string GeneratedIdPrefix = "gemini_call_";

    private readonly UsageTotals _usage = new();
    private string? _responseId;
    private string? _model;
    private ChatFinishReason _finish = ChatFinishReason.Stop;
    private bool _finished;
    private bool _emittedCalls;

    public bool IsComplete => false;

    /// <summary>Verdadero si el identificador lo generamos nosotros (Gemini no lo dio): no se reenvía al proveedor.</summary>
    public static bool IsGeneratedId(string id) => id.StartsWith(GeneratedIdPrefix, StringComparison.Ordinal);

    public IReadOnlyList<ChatResponseUpdate> Handle(SseEvent sse)
    {
        try
        {
            using var document = JsonDocument.Parse(sse.Data);
            return Read(document.RootElement);
        }
        catch (JsonException)
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }
    }

    public IReadOnlyList<ChatResponseUpdate> Finish()
    {
        if (!_finished)
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }

        var final = new ChatResponseUpdate(ChatRole.Assistant, [])
        {
            MessageId = _responseId,
            ResponseId = _responseId,
            ModelId = _model,
            FinishReason = _emittedCalls && _finish == ChatFinishReason.Stop ? ChatFinishReason.ToolCalls : _finish,
        };
        if (_usage.ToContent() is { } usage)
        {
            final.Contents.Add(usage);
        }

        return [final];
    }

    private List<ChatResponseUpdate> Read(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
        {
            root = root[0];
        }

        if (root.Get("error") is { ValueKind: JsonValueKind.Object })
        {
            throw transport.StreamError(root);
        }

        _responseId ??= root.GetStringOrNull("responseId");
        _model ??= root.GetStringOrNull("modelVersion");
        ReadUsage(root.Get("usageMetadata"));
        if (root.Get("promptFeedback")?.GetStringOrNull("blockReason") is not null)
        {
            _finish = ChatFinishReason.ContentFilter;
            _finished = true;
        }

        var updates = new List<ChatResponseUpdate>();
        var candidate = root.GetArray("candidates").FirstOrDefault();
        foreach (var part in (candidate.Get("content") ?? default).GetArray("parts"))
        {
            if (!part.GetBool("thought") && ReadPart(part) is { } content)
            {
                updates.Add(new ChatResponseUpdate(ChatRole.Assistant, [content]) { MessageId = _responseId, ResponseId = _responseId, ModelId = _model });
            }
        }

        if (candidate.GetStringOrNull("finishReason") is { } reason && reason != "FINISH_REASON_UNSPECIFIED")
        {
            _finish = MapFinishReason(reason);
            _finished = true;
        }

        return updates;
    }

    private AIContent? ReadPart(JsonElement part)
    {
        var signature = part.GetStringOrNull(ChatHistory.ThoughtSignatureProperty);
        AIContent? content = null;
        if (part.Get("functionCall") is { ValueKind: JsonValueKind.Object } call)
        {
            var name = call.GetStringOrNull("name");
            if (string.IsNullOrWhiteSpace(name))
            {
                throw ProviderErrors.Create(ProviderErrors.BadResponse);
            }

            var arguments = call.Get("args") is { } args ? ToolCallBuilder.ParseArguments(args.GetRawText()) : [];
            var id = call.GetStringOrNull("id") is { Length: > 0 } given ? given : GeneratedIdPrefix + Guid.NewGuid().ToString("N")[..20];
            content = new FunctionCallContent(id, name, arguments);
            _emittedCalls = true;
        }
        else if (part.GetStringOrNull("text") is { } text && (text.Length > 0 || signature is not null))
        {
            content = new TextContent(text);
        }

        if (content is not null && signature is not null)
        {
            (content.AdditionalProperties ??= [])[ChatHistory.ThoughtSignatureProperty] = signature;
        }

        return content;
    }

    /// <summary>Entrada = <c>promptTokenCount</c> (incluye la caché); salida = candidatos + «thoughts» (se cobran como salida).</summary>
    private void ReadUsage(JsonElement? usage)
    {
        if (usage is not { ValueKind: JsonValueKind.Object } u)
        {
            return;
        }

        var thoughts = u.GetLongOrNull("thoughtsTokenCount");
        var candidates = u.GetLongOrNull("candidatesTokenCount");
        _usage.Input = u.GetLongOrNull("promptTokenCount") ?? _usage.Input;
        if (candidates is not null || thoughts is not null)
        {
            _usage.Output = (candidates ?? 0) + (thoughts ?? 0);
        }

        _usage.CachedInput = u.GetLongOrNull("cachedContentTokenCount") ?? _usage.CachedInput;
        _usage.Reasoning = thoughts ?? _usage.Reasoning;
    }

    private static ChatFinishReason MapFinishReason(string reason) => reason switch
    {
        "MAX_TOKENS" => ChatFinishReason.Length,
        "SAFETY" or "RECITATION" or "BLOCKLIST" or "PROHIBITED_CONTENT" or "SPII" or "IMAGE_SAFETY" => ChatFinishReason.ContentFilter,
        // El modelo no produjo una llamada ejecutable: no se entrega nada a medias.
        "MALFORMED_FUNCTION_CALL" or "UNEXPECTED_TOOL_CALL" or "TOO_MANY_TOOL_CALLS" or "MISSING_THOUGHT_SIGNATURE" =>
            throw ProviderErrors.Create(ProviderErrors.BadResponse),
        _ => ChatFinishReason.Stop,
    };
}
