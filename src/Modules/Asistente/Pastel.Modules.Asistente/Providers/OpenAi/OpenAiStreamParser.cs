using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.OpenAi;

/// <summary>
/// Flujo de <c>chat/completions</c>: <c>delta.content</c> por fragmento, <c>delta.tool_calls</c> por <c>index</c> (el <c>id</c> y el nombre llegan en
/// el primer fragmento, los argumentos en pedazos), <c>finish_reason</c>, un último fragmento solo con <c>usage</c> y <c>[DONE]</c>. Las llamadas
/// se entregan completas al llegar <c>finish_reason</c>, en orden de <c>index</c>.
/// </summary>
internal sealed class OpenAiStreamParser(ProviderTransport transport) : IStreamParser
{
    private readonly SortedDictionary<long, ToolCallBuilder> _tools = [];
    private readonly UsageTotals _usage = new();
    private string? _id;
    private string? _model;
    private ChatFinishReason _finish = ChatFinishReason.Stop;
    private bool _emittedCalls;
    private bool _done;

    public bool IsComplete => _done;

    public IReadOnlyList<ChatResponseUpdate> Handle(SseEvent sse)
    {
        if (sse.Data.Trim() == "[DONE]")
        {
            _done = true;
            return FlushCalls();
        }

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
        if (!_done)
        {
            throw ProviderErrors.Create(ProviderErrors.BadResponse);
        }

        var final = new ChatResponseUpdate(ChatRole.Assistant, [])
        {
            MessageId = _id,
            ResponseId = _id,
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
        if (root.Get("error") is { ValueKind: JsonValueKind.Object })
        {
            throw transport.StreamError(root);
        }

        _id ??= root.GetStringOrNull("id");
        _model ??= root.GetStringOrNull("model");
        ReadUsage(root.Get("usage"));

        var updates = new List<ChatResponseUpdate>();
        var choice = root.GetArray("choices").FirstOrDefault();
        var delta = choice.Get("delta") ?? default;
        foreach (var text in new[] { delta.GetStringOrNull("content"), delta.GetStringOrNull("refusal") })
        {
            if (!string.IsNullOrEmpty(text))
            {
                updates.Add(Update(new TextContent(text)));
            }
        }

        foreach (var call in delta.GetArray("tool_calls"))
        {
            var index = call.GetLongOrNull("index") ?? 0;
            if (!_tools.TryGetValue(index, out var builder))
            {
                _tools[index] = builder = new ToolCallBuilder();
            }

            builder.Id ??= call.GetStringOrNull("id");
            var function = call.Get("function") ?? default;
            builder.Name ??= function.GetStringOrNull("name");
            builder.Append(function.GetStringOrNull("arguments"));
        }

        if (choice.GetStringOrNull("finish_reason") is { } reason)
        {
            _finish = reason switch
            {
                "length" => ChatFinishReason.Length,
                "tool_calls" or "function_call" => ChatFinishReason.ToolCalls,
                "content_filter" => ChatFinishReason.ContentFilter,
                _ => ChatFinishReason.Stop,
            };
            updates.AddRange(FlushCalls());
        }

        return updates;
    }

    private List<ChatResponseUpdate> FlushCalls()
    {
        var calls = _tools.Values.Select(b => Update(b.Build())).ToList();
        _emittedCalls |= calls.Count > 0;
        _tools.Clear();
        return calls;
    }

    private ChatResponseUpdate Update(AIContent content) =>
        new(ChatRole.Assistant, [content]) { MessageId = _id, ResponseId = _id, ModelId = _model };

    private void ReadUsage(JsonElement? usage)
    {
        if (usage is not { ValueKind: JsonValueKind.Object } u)
        {
            return;
        }

        _usage.Input = u.GetLongOrNull("prompt_tokens") ?? _usage.Input;
        _usage.Output = u.GetLongOrNull("completion_tokens") ?? _usage.Output;
        _usage.CachedInput = u.Get("prompt_tokens_details")?.GetLongOrNull("cached_tokens") ?? _usage.CachedInput;
        _usage.Reasoning = u.Get("completion_tokens_details")?.GetLongOrNull("reasoning_tokens") ?? _usage.Reasoning;
    }
}
