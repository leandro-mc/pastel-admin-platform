using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class GeminiChatClientTests
{
    private const string TextStream =
        "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Hola\"}],\"role\":\"model\"},\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":30,\"totalTokenCount\":30},\"modelVersion\":\"gemini-2.5-flash\",\"responseId\":\"r1\"}\r\n\r\n"
        + "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\" mundo\"}],\"role\":\"model\"},\"finishReason\":\"STOP\",\"index\":0}],\"usageMetadata\":{\"promptTokenCount\":30,\"candidatesTokenCount\":4,\"thoughtsTokenCount\":6,\"cachedContentTokenCount\":10,\"totalTokenCount\":40},\"modelVersion\":\"gemini-2.5-flash\",\"responseId\":\"r1\"}\r\n\r\n";

    private const string ToolStream =
        """
        data: {"candidates":[{"content":{"parts":[{"functionCall":{"name":"brisa_create_task","args":{"title":"Pan","done":false}},"thoughtSignature":"SIG-OPACA=="},{"functionCall":{"name":"brisa_list_tasks","args":{}}}],"role":"model"},"finishReason":"STOP","index":0}],"usageMetadata":{"promptTokenCount":50,"candidatesTokenCount":12,"totalTokenCount":62}}


        """;

    [Fact]
    public async Task StreamsTextWithUsageAndSendsTheKeyOnlyInTheHeader()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var options = new ChatOptions { Instructions = "Sistema", MaxOutputTokens = 99, Tools = [Wire.Tool("brisa_create_task", "Crea.", Wire.TaskSchema)] };

        var updates = await Wire.StreamAsync(h.Client("gemini"), [new ChatMessage(ChatRole.User, "Hola")], options);

        Assert.Equal("Hola mundo", Wire.Text(updates));
        var usage = Assert.Single(Wire.Contents<UsageContent>(updates)).Details;
        Assert.Equal(30, usage.InputTokenCount);
        Assert.Equal(10, usage.OutputTokenCount);
        Assert.Equal(6, usage.ReasoningTokenCount);
        Assert.Equal(10, usage.CachedInputTokenCount);
        Assert.Equal(ChatFinishReason.Stop, updates[^1].FinishReason);

        var request = Assert.Single(h.Handler.Requests);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:streamGenerateContent?alt=sse", request.Uri.ToString());
        Assert.Equal(ProviderHarness.Key, request.Headers["x-goog-api-key"]);
        var body = request.Json;
        Wire.AssertJson("""{"parts":[{"text":"Sistema"}]}""", body["systemInstruction"]);
        Assert.Equal(99, (int)body["generationConfig"]!["maxOutputTokens"]!);
        Assert.Null(body["generationConfig"]!["thinkingConfig"]);
        var declaration = body["tools"]![0]!["functionDeclarations"]![0]!;
        Assert.Equal("OBJECT", (string)declaration["parameters"]!["type"]!);
        Assert.Equal("STRING", (string)declaration["parameters"]!["properties"]!["title"]!["type"]!);
        Assert.Null(declaration["parameters"]!["additionalProperties"]);
        Wire.AssertJson("""{"functionCallingConfig":{"mode":"AUTO"}}""", body["toolConfig"]);
    }

    [Fact]
    public async Task GeneratesStableIdsKeepsTheSignatureAndSendsFunctionResponsesAsObjects()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(ToolStream));

        var updates = await Wire.StreamAsync(h.Client("gemini"), [new ChatMessage(ChatRole.User, "Anota")]);

        var calls = Wire.Contents<FunctionCallContent>(updates).ToList();
        Assert.Equal(2, calls.Count);
        Assert.All(calls, c => Assert.StartsWith("gemini_call_", c.CallId, StringComparison.Ordinal));
        Assert.NotEqual(calls[0].CallId, calls[1].CallId);
        Assert.Equal("SIG-OPACA==", calls[0].AdditionalProperties!["thoughtSignature"]);
        Assert.Null(calls[1].AdditionalProperties);
        Assert.Equal("Pan", ((JsonElement)calls[0].Arguments!["title"]!).GetString());
        Assert.Equal(ChatFinishReason.ToolCalls, updates[^1].FinishReason);

        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "Anota"),
            new(ChatRole.Assistant, [.. calls.Cast<AIContent>()]),
            new(ChatRole.Tool, [new FunctionResultContent(calls[0].CallId, """{"id":"1"}"""), new FunctionResultContent(calls[1].CallId, "Sin tareas") { Exception = new InvalidOperationException() }]),
        };
        await Wire.StreamAsync(h.Client("gemini"), messages);

        var contents = h.Handler.Requests[1].Json["contents"]!.AsArray();
        Assert.Equal(3, contents.Count);
        Wire.AssertJson("""{"role":"model","parts":[{"functionCall":{"name":"brisa_create_task","args":{"title":"Pan","done":false}},"thoughtSignature":"SIG-OPACA=="},{"functionCall":{"name":"brisa_list_tasks","args":{}}}]}""", contents[1]);
        Wire.AssertJson("""{"role":"user","parts":[{"functionResponse":{"name":"brisa_create_task","response":{"id":"1"}}},{"functionResponse":{"name":"brisa_list_tasks","response":{"error":"Sin tareas"}}}]}""", contents[2]);
    }

    [Fact]
    public async Task WrapsTextResultsAndKeepsProviderGivenIds()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream));
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "x"),
            new(ChatRole.Assistant, [new FunctionCallContent("fc-7", "a_tool", null)]),
            new(ChatRole.Tool, [new FunctionResultContent("fc-7", "texto plano")]),
        };

        await Wire.StreamAsync(h.Client("gemini"), messages);

        var parts = h.Handler.Requests[0].Json["contents"]![2]!["parts"]!;
        Wire.AssertJson("""[{"functionResponse":{"name":"a_tool","response":{"result":"texto plano"},"id":"fc-7"}}]""", parts);
        Assert.Equal("fc-7", (string)h.Handler.Requests[0].Json["contents"]![1]!["parts"]![0]!["functionCall"]!["id"]!);
    }

    [Fact]
    public async Task StreamWithoutFinishReasonIsBadResponse()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(TextStream[..TextStream.IndexOf("\"finishReason\"", StringComparison.Ordinal)] + "\"x\":1}]}\r\n\r\n"));

        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("gemini"))).Code);
    }
}
