using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class AnthropicChatClientTests
{
    private const string TextStream =
        """
        event: message_start
        data: {"type":"message_start","message":{"id":"msg_01","type":"message","role":"assistant","content":[],"model":"claude-sonnet-4-5","stop_reason":null,"usage":{"input_tokens":25,"cache_creation_input_tokens":100,"cache_read_input_tokens":400,"output_tokens":1}}}

        event: content_block_start
        data: {"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}

        event: ping
        data: {"type":"ping"}

        event: content_block_delta
        data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hola"}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":", ¿qué tal?"}}

        event: content_block_stop
        data: {"type":"content_block_stop","index":0}

        event: message_delta
        data: {"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":15}}

        event: message_stop
        data: {"type":"message_stop"}


        """;

    private const string ToolStream =
        """
        event: message_start
        data: {"type":"message_start","message":{"id":"msg_02","model":"claude-sonnet-4-5","usage":{"input_tokens":10,"output_tokens":1}}}

        event: content_block_start
        data: {"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Reviso."}}

        event: content_block_stop
        data: {"type":"content_block_stop","index":0}

        event: content_block_start
        data: {"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_A","name":"brisa_create_task","input":{}}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":""}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"title\": \"Compr"}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"ar pan\", \"done\":"}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":" false}"}}

        event: content_block_stop
        data: {"type":"content_block_stop","index":1}

        event: content_block_start
        data: {"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_B","name":"brisa_list_tasks","input":{}}}

        event: content_block_stop
        data: {"type":"content_block_stop","index":2}

        event: message_delta
        data: {"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":42}}

        event: message_stop
        data: {"type":"message_stop"}


        """;

    [Fact]
    public async Task StreamsTextAndUsageWithCachedTokens()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var tool = Wire.Tool("brisa_create_task", "Crea una tarea.", Wire.TaskSchema);
        var options = new ChatOptions { Instructions = "Eres el asistente.", MaxOutputTokens = 777, Tools = [tool, Wire.Tool("brisa_list_tasks", "Lista.", """{"type":"object","properties":{}}""")] };

        var updates = await Wire.StreamAsync(h.Client("anthropic"), [new ChatMessage(ChatRole.User, "Hola")], options);

        Assert.Equal("Hola, ¿qué tal?", Wire.Text(updates));
        Assert.Equal(["Hola", ", ¿qué tal?"], Wire.Contents<TextContent>(updates).Select(t => t.Text));
        var usage = Assert.Single(Wire.Contents<UsageContent>(updates)).Details;
        Assert.Equal(525, usage.InputTokenCount);
        Assert.Equal(15, usage.OutputTokenCount);
        Assert.Equal(400, usage.CachedInputTokenCount);
        Assert.Equal(100, usage.AdditionalCounts!["cache_creation_input_tokens"]);
        Assert.Equal(ChatFinishReason.Stop, updates[^1].FinishReason);

        var request = Assert.Single(h.Handler.Requests);
        Assert.Equal("https://api.anthropic.com/v1/messages", request.Uri.ToString());
        Assert.Equal(ProviderHarness.Key, request.Headers["x-api-key"]);
        Assert.Equal("2023-06-01", request.Headers["anthropic-version"]);
        Assert.DoesNotContain("authorization", request.Headers.Keys);
        var body = request.Json;
        Assert.True((bool)body["stream"]!);
        Assert.Equal(777, (int)body["max_tokens"]!);
        Wire.AssertJson("""{"type":"ephemeral"}""", body["system"]![0]!["cache_control"]);
        Assert.Equal("Eres el asistente.", (string)body["system"]![0]!["text"]!);
        Assert.Null(body["tools"]![0]!["cache_control"]);
        Wire.AssertJson("""{"type":"ephemeral"}""", body["tools"]![1]!["cache_control"]);
        Assert.Equal("brisa_create_task", (string)body["tools"]![0]!["name"]!);
        Assert.Equal("object", (string)body["tools"]![0]!["input_schema"]!["type"]!);
        Assert.Null(body["thinking"]);
    }

    [Fact]
    public async Task AssemblesFragmentedToolCallsAndSeveralPerStep()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(ToolStream));

        var updates = await Wire.StreamAsync(h.Client("anthropic"), [new ChatMessage(ChatRole.User, "Anota")]);

        var calls = Wire.Contents<FunctionCallContent>(updates).ToList();
        Assert.Equal(2, calls.Count);
        Assert.Equal("toolu_A", calls[0].CallId);
        Assert.Equal("brisa_create_task", calls[0].Name);
        Assert.Equal("Comprar pan", ((JsonElement)calls[0].Arguments!["title"]!).GetString());
        Assert.False(((JsonElement)calls[0].Arguments!["done"]!).GetBoolean());
        Assert.Equal("toolu_B", calls[1].CallId);
        Assert.Empty(calls[1].Arguments!);
        Assert.Equal("Reviso.", Wire.Text(updates));
        Assert.Equal(ChatFinishReason.ToolCalls, updates[^1].FinishReason);
        Assert.Equal(52, Assert.Single(Wire.Contents<UsageContent>(updates)).Details.TotalTokenCount);
    }

    [Fact]
    public async Task SendsToolResultsInOneUserMessageWithErrorFlag()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var call1 = new FunctionCallContent("toolu_A", "brisa_create_task", new Dictionary<string, object?> { ["title"] = "x" });
        var call2 = new FunctionCallContent("toolu_B", "brisa_list_tasks", null);
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "Haz cosas"),
            new(ChatRole.Assistant, [new TextContent("Voy"), call1, call2]),
            new(ChatRole.Tool, [new FunctionResultContent("toolu_A", """{"id":"1"}"""), new FunctionResultContent("toolu_B", "No existe") { Exception = new InvalidOperationException("interno") }]),
        };

        await Wire.StreamAsync(h.Client("anthropic"), messages);

        var sent = h.Handler.Requests[0].Json["messages"]!.AsArray();
        Assert.Equal(3, sent.Count);
        Wire.AssertJson("""[{"type":"text","text":"Voy"},{"type":"tool_use","id":"toolu_A","name":"brisa_create_task","input":{"title":"x"}},{"type":"tool_use","id":"toolu_B","name":"brisa_list_tasks","input":{}}]""", sent[1]!["content"]);
        Assert.Equal("user", (string)sent[2]!["role"]!);
        Wire.AssertJson("""[{"type":"tool_result","tool_use_id":"toolu_A","content":"{\"id\":\"1\"}"},{"type":"tool_result","tool_use_id":"toolu_B","content":"No existe","is_error":true}]""", sent[2]!["content"]);
        Assert.DoesNotContain("interno", h.Handler.Requests[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErrorEventInsideTheStreamIsMappedWithoutItsBody()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(Wire.Event("error", """{"type":"error","error":{"type":"overloaded_error","message":"CUERPO-SECRETO-DEL-PROVEEDOR"}}""")));

        var ex = await Wire.FailsAsync(h.Client("anthropic"));

        Assert.Equal(ProviderErrors.BadResponse, ex.Code);
        Assert.DoesNotContain("CUERPO-SECRETO", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StreamWithoutMessageStopOrWithUnfinishedToolBlockIsBadResponse()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream.Replace("event: message_stop", "event: ping", StringComparison.Ordinal).Replace("{\"type\":\"message_stop\"}", "{\"type\":\"ping\"}", StringComparison.Ordinal)));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("anthropic"))).Code);

        var unfinished = ToolStream.Replace("event: content_block_stop\ndata: {\"type\":\"content_block_stop\",\"index\":1}\n\n", string.Empty, StringComparison.Ordinal);
        h.Handler.Respond(ProviderHarness.Sse(unfinished));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("anthropic"))).Code);
    }
}
