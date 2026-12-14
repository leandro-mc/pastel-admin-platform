using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Anthropic;

/// <summary>
/// Flujo de <c>/v1/messages</c>: <c>message_start</c>, <c>content_block_start|delta|stop</c>, <c>message_delta</c>, <c>message_stop</c>, <c>ping</c>
/// y <c>error</c>. El texto sale por delta; las llamadas a herramientas se acumulan (<c>input_json_delta</c>) y salen completas en
/// <c>content_block_stop</c>. El uso se emite una sola vez al terminar. Los bloques desconocidos (p. ej. <c>thinking</c>) se ignoran.
/// </summary>
internal sealed class AnthropicStreamParser(ProviderTransport transport) : IStreamParser
{
    private readonly Dictionary<long, ToolCallBuilder> _tools = [];
    private readonly UsageTotals _usage = new();
    private long _cacheRead;
    private long _cacheCreation;
    private long _plainInput;
    private string? _messageId;
    private string? _model;
    private ChatFinishReason _finish = ChatFinishReason.Stop;
    private bool _stopped;

    public bool IsComplete => _stopped;

    public IReadOnlyList<ChatResponseUpdate> Handle(SseEvent sse)
    {
        try
        {
            using var document = JsonDocument.Parse(sse.Data);
            return Dispatch(document.RootElement.GetStringOrNull("type") ?? sse.Name, document.RootElement);
        }
        catch (JsonException)
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }
    }

    public IReadOnlyList<ChatResponseUpdate> Finish()
    {
        // Sin message_stop el flujo se cortó; un bloque de herramienta sin cerrar tiene argumentos incompletos.
        if (!_stopped || _tools.Count > 0)
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }

        var final = new ChatResponseUpdate(ChatRole.Assistant, []) { MessageId = _messageId, ResponseId = _messageId, ModelId = _model, FinishReason = _finish };
        if (_usage.ToContent() is { } usage)
        {
            final.Contents.Add(usage);
        }

        return [final];
    }

    private List<ChatResponseUpdate> Dispatch(string? type, JsonElement root)
    {
        switch (type)
        {
            case "message_start":
                var message = root.Get("message") ?? default;
                _messageId = message.GetStringOrNull("id");
                _model = message.GetStringOrNull("model");
                ReadUsage(message.Get("usage"));
                return [];
            case "content_block_start":
                return BlockStart(root);
            case "content_block_delta":
                return BlockDelta(root);
            case "content_block_stop":
                return BlockStop(root);
            case "message_delta":
                _finish = MapStopReason(root.Get("delta")?.GetStringOrNull("stop_reason")) ?? _finish;
                ReadUsage(root.Get("usage"));
                return [];
            case "message_stop":
                _stopped = true;
                return [];
            case "error":
                throw transport.StreamError(root);
            default:
                return [];
        }
    }

    private List<ChatResponseUpdate> BlockStart(JsonElement root)
    {
        var block = root.Get("content_block") ?? default;
        switch (block.GetStringOrNull("type"))
        {
            case "tool_use" when root.GetLongOrNull("index") is { } index:
                _tools[index] = new ToolCallBuilder { Id = block.GetStringOrNull("id"), Name = block.GetStringOrNull("name") };
                break;
            case "text" when block.GetStringOrNull("text") is { Length: > 0 } text:
                return [TextUpdate(text)];
        }

        return [];
    }

    private List<ChatResponseUpdate> BlockDelta(JsonElement root)
    {
        var delta = root.Get("delta") ?? default;
        switch (delta.GetStringOrNull("type"))
        {
            case "text_delta" when delta.GetStringOrNull("text") is { Length: > 0 } text:
                return [TextUpdate(text)];
            case "input_json_delta" when root.GetLongOrNull("index") is { } index && _tools.TryGetValue(index, out var tool):
                tool.Append(delta.GetStringOrNull("partial_json"));
                break;
        }

        return [];
    }

    private List<ChatResponseUpdate> BlockStop(JsonElement root)
    {
        if (root.GetLongOrNull("index") is { } index && _tools.Remove(index, out var tool))
        {
            return [new ChatResponseUpdate(ChatRole.Assistant, [tool.Build()]) { MessageId = _messageId, ResponseId = _messageId, ModelId = _model }];
        }

        return [];
    }

    private ChatResponseUpdate TextUpdate(string text) =>
        new(ChatRole.Assistant, [new TextContent(text)]) { MessageId = _messageId, ResponseId = _messageId, ModelId = _model };

    /// <summary>
    /// <c>input_tokens</c> no incluye la caché: entrada total = nueva + escritura + lectura de caché. <c>message_delta</c> repite los valores
    /// acumulados, así que cada campo presente sustituye al anterior.
    /// </summary>
    private void ReadUsage(JsonElement? usage)
    {
        if (usage is not { } u)
        {
            return;
        }

        _plainInput = u.GetLongOrNull("input_tokens") ?? _plainInput;
        _cacheCreation = u.GetLongOrNull("cache_creation_input_tokens") ?? _cacheCreation;
        _cacheRead = u.GetLongOrNull("cache_read_input_tokens") ?? _cacheRead;
        _usage.Input = _plainInput + _cacheCreation + _cacheRead;
        _usage.CachedInput = _cacheRead;
        _usage.CacheCreation = _cacheCreation;
        _usage.Output = u.GetLongOrNull("output_tokens") ?? _usage.Output;
    }

    private static ChatFinishReason? MapStopReason(string? reason) => reason switch
    {
        "tool_use" => ChatFinishReason.ToolCalls,
        "max_tokens" or "model_context_window_exceeded" => ChatFinishReason.Length,
        "refusal" => ChatFinishReason.ContentFilter,
        "end_turn" or "stop_sequence" or "pause_turn" => ChatFinishReason.Stop,
        _ => null,
    };
}
