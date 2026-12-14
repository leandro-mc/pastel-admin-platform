using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class OpenAiChatClientTests
{
    private const string TextStream =
        """
        data: {"id":"chatcmpl-1","object":"chat.completion.chunk","model":"gpt-4.1-mini","choices":[{"index":0,"delta":{"role":"assistant","content":"","refusal":null},"finish_reason":null}],"usage":null}

        data: {"id":"chatcmpl-1","object":"chat.completion.chunk","model":"gpt-4.1-mini","choices":[{"index":0,"delta":{"content":"Hola"},"finish_reason":null}],"usage":null}

        data: {"id":"chatcmpl-1","object":"chat.completion.chunk","model":"gpt-4.1-mini","choices":[{"index":0,"delta":{"content":" mundo"},"finish_reason":null}],"usage":null}

        data: {"id":"chatcmpl-1","object":"chat.completion.chunk","model":"gpt-4.1-mini","choices":[{"index":0,"delta":{},"finish_reason":"stop"}],"usage":null}

        data: {"id":"chatcmpl-1","object":"chat.completion.chunk","model":"gpt-4.1-mini","choices":[],"usage":{"prompt_tokens":120,"completion_tokens":9,"total_tokens":129,"prompt_tokens_details":{"cached_tokens":64},"completion_tokens_details":{"reasoning_tokens":3}}}

        data: [DONE]


        """;

    private const string ToolStream =
        """
        data: {"id":"chatcmpl-2","model":"gpt-4.1-mini","choices":[{"index":0,"delta":{"role":"assistant","content":null,"tool_calls":[{"index":0,"id":"call_A","type":"function","function":{"name":"brisa_create_task","arguments":""}}]},"finish_reason":null}]}

        data: {"id":"chatcmpl-2","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"ti"}}]},"finish_reason":null}]}

        data: {"id":"chatcmpl-2","choices":[{"index":0,"delta":{"tool_calls":[{"index":1,"id":"call_B","type":"function","function":{"name":"brisa_list_tasks","arguments":""}}]},"finish_reason":null}]}

        data: {"id":"chatcmpl-2","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"tle\":\"Pan\"}"}}]},"finish_reason":null}]}

        data: {"id":"chatcmpl-2","choices":[{"index":0,"delta":{"tool_calls":[{"index":1,"function":{"arguments":"{}"}}]},"finish_reason":null}]}

        data: {"id":"chatcmpl-2","choices":[{"index":0,"delta":{},"finish_reason":"tool_calls"}]}

        data: {"id":"chatcmpl-2","choices":[],"usage":{"prompt_tokens":50,"completion_tokens":20,"total_tokens":70}}

        data: [DONE]


        """;

    [Fact]
    public async Task StreamsTextAndUsageAndBuildsTheNativeRequest()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var options = new ChatOptions { Instructions = "Sistema", MaxOutputTokens = 321, Temperature = 0.9f, Tools = [Wire.Tool("brisa_create_task", "Crea.", Wire.TaskSchema)] };

        var updates = await Wire.StreamAsync(h.Client("openai", "gpt-4.1"), [new ChatMessage(ChatRole.User, "Hola")], options);

        Assert.Equal("Hola mundo", Wire.Text(updates));
        var usage = Assert.Single(Wire.Contents<UsageContent>(updates)).Details;
        Assert.Equal(120, usage.InputTokenCount);
        Assert.Equal(9, usage.OutputTokenCount);
        Assert.Equal(64, usage.CachedInputTokenCount);
        Assert.Equal(3, usage.ReasoningTokenCount);
        Assert.Equal(ChatFinishReason.Stop, updates[^1].FinishReason);

        var request = Assert.Single(h.Handler.Requests);
        Assert.Equal("https://api.openai.com/v1/chat/completions", request.Uri.ToString());
        Assert.Equal("Bearer " + ProviderHarness.Key, request.Headers["authorization"]);
        var body = request.Json;
        Assert.Equal("gpt-4.1", (string)body["model"]!);
        Assert.Equal(321, (int)body["max_completion_tokens"]!);
        Assert.Null(body["max_tokens"]);
        Assert.Null(body["temperature"]);
        Assert.True((bool)body["stream_options"]!["include_usage"]!);
        Wire.AssertJson("""{"role":"system","content":"Sistema"}""", body["messages"]![0]);
        Assert.Equal("function", (string)body["tools"]![0]!["type"]!);
        Assert.Equal("brisa_create_task", (string)body["tools"]![0]!["function"]!["name"]!);
        Assert.Equal("auto", (string)body["tool_choice"]!);
    }

    [Fact]
    public async Task AssemblesToolCallsByIndexAndSendsOneToolMessagePerCall()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(ToolStream));

        var updates = await Wire.StreamAsync(h.Client("openai"), [new ChatMessage(ChatRole.User, "Anota")]);

        var calls = Wire.Contents<FunctionCallContent>(updates).ToList();
        Assert.Equal(["call_A", "call_B"], calls.Select(c => c.CallId));
        Assert.Equal("Pan", ((JsonElement)calls[0].Arguments!["title"]!).GetString());
        Assert.Empty(calls[1].Arguments!);
        Assert.Equal(ChatFinishReason.ToolCalls, updates[^1].FinishReason);
        Assert.Equal(70, Assert.Single(Wire.Contents<UsageContent>(updates)).Details.TotalTokenCount);

        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "Anota"),
            new(ChatRole.Assistant, [.. calls.Cast<AIContent>()]),
            new(ChatRole.Tool, [new FunctionResultContent("call_A", """{"id":"1"}"""), new FunctionResultContent("call_B", "[]")]),
        };
        await Wire.StreamAsync(h.Client("openai"), messages);

        var sent = h.Handler.Requests[1].Json["messages"]!.AsArray();
        Assert.Equal(4, sent.Count);
        Assert.Equal("assistant", (string)sent[1]!["role"]!);
        Assert.Null(sent[1]!["content"]);
        Assert.Equal("call_A", (string)sent[1]!["tool_calls"]![0]!["id"]!);
        Assert.Equal("""{"title":"Pan"}""", (string)sent[1]!["tool_calls"]![0]!["function"]!["arguments"]!);
        Wire.AssertJson("""{"role":"tool","tool_call_id":"call_A","content":"{\"id\":\"1\"}"}""", sent[2]);
        Wire.AssertJson("""{"role":"tool","tool_call_id":"call_B","content":"[]"}""", sent[3]);
    }

    [Fact]
    public async Task CutStreamOrTruncatedArgumentsAreBadResponse()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream.Replace("data: [DONE]\n\n", string.Empty, StringComparison.Ordinal)));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("openai"))).Code);

        h.Handler.Respond(ProviderHarness.Sse(ToolStream.Replace("tle\\\":\\\"Pan\\\"}", "tle\\\":\\\"Pa", StringComparison.Ordinal)));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("openai"))).Code);

        h.Handler.Respond(ProviderHarness.Sse(Wire.Data("""{"error":{"message":"CUERPO-SECRETO","type":"server_error","code":null}}""")));
        var error = await Wire.FailsAsync(h.Client("openai"));
        Assert.Equal(ProviderErrors.BadResponse, error.Code);
        Assert.DoesNotContain("CUERPO-SECRETO", error.Message, StringComparison.Ordinal);
    }
}
