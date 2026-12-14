using System.Net;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class ProviderErrorMappingTests
{
    private const string Secret = "CUERPO-SECRETO-DEL-PROVEEDOR";

    public static TheoryData<string, int, string, string?> Cases() => new()
    {
        { "anthropic", 401, """{"type":"error","error":{"type":"authentication_error","message":"@@S@@"}}""", ProviderErrors.Unauthorized },
        { "openai", 401, """{"error":{"message":"@@S@@","type":"invalid_request_error","code":"invalid_api_key"}}""", ProviderErrors.Unauthorized },
        { "gemini", 403, """{"error":{"code":403,"message":"@@S@@","status":"PERMISSION_DENIED"}}""", ProviderErrors.Unauthorized },
        { "gemini", 400, """{"error":{"code":400,"message":"API key not valid. @@S@@","status":"INVALID_ARGUMENT","details":[{"@type":"x","reason":"API_KEY_INVALID"}]}}""", ProviderErrors.Unauthorized },
        { "anthropic", 429, """{"type":"error","error":{"type":"rate_limit_error","message":"@@S@@"}}""", ProviderErrors.RateLimited },
        { "openai", 429, """{"error":{"message":"@@S@@","type":"insufficient_quota","code":"insufficient_quota"}}""", ProviderErrors.RateLimited },
        { "gemini", 429, """{"error":{"code":429,"message":"@@S@@","status":"RESOURCE_EXHAUSTED"}}""", ProviderErrors.RateLimited },
        { "anthropic", 404, """{"type":"error","error":{"type":"not_found_error","message":"model: @@S@@"}}""", ProviderErrors.ModelNotFound },
        { "openai", 404, """{"error":{"message":"The model @@S@@ does not exist","type":"invalid_request_error","code":"model_not_found"}}""", ProviderErrors.ModelNotFound },
        { "gemini", 404, """{"error":{"code":404,"message":"models/@@S@@ is not found","status":"NOT_FOUND"}}""", ProviderErrors.ModelNotFound },
        { "anthropic", 400, """{"type":"error","error":{"type":"invalid_request_error","message":"prompt is too long: 250000 tokens > 200000 maximum @@S@@"}}""", ProviderErrors.ContextTooLong },
        { "openai", 400, """{"error":{"message":"@@S@@","type":"invalid_request_error","code":"context_length_exceeded"}}""", ProviderErrors.ContextTooLong },
        { "gemini", 400, """{"error":{"code":400,"message":"The input token count (2000000) exceeds the maximum number of tokens allowed. @@S@@","status":"INVALID_ARGUMENT"}}""", ProviderErrors.ContextTooLong },
        { "anthropic", 529, """{"type":"error","error":{"type":"overloaded_error","message":"@@S@@"}}""", ProviderErrors.BadResponse },
        { "openai", 500, """{"error":{"message":"@@S@@","type":"server_error"}}""", ProviderErrors.BadResponse },
        { "gemini", 503, """{"error":{"code":503,"message":"@@S@@","status":"UNAVAILABLE"}}""", ProviderErrors.BadResponse },
        { "openai", 502, "<html>" + Secret + "</html>", ProviderErrors.BadResponse },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task HttpErrorsMapToStableCodesWithoutTheProviderBody(string provider, int status, string body, string? code)
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Json((HttpStatusCode)status, body.Replace("@@S@@", Secret, StringComparison.Ordinal), status == 429 ? 7 : null));

        var ex = await Wire.FailsAsync(h.Client(provider));

        Assert.Equal(code, ex.Code);
        Assert.Equal(status == 429 ? 7 : null, ex.RetryAfterSeconds);
        Assert.DoesNotContain(Secret, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, string.Join('\n', h.Logs.Entries), StringComparison.Ordinal);
        Assert.StartsWith("asistente.provider.", ex.Code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("gemini")]
    public async Task RedirectsAreNotFollowedAndAreBadResponse(string provider)
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/steal") } });

        var ex = await Wire.FailsAsync(h.Client(provider));

        Assert.Equal(ProviderErrors.BadResponse, ex.Code);
        Assert.Single(h.Handler.Requests);
    }

    [Theory]
    [InlineData("anthropic")]
    [InlineData("openai")]
    [InlineData("gemini")]
    public async Task SlowProviderTimesOut(string provider)
    {
        using var h = new ProviderHarness(TimeSpan.FromMilliseconds(200));
        h.Handler.Responder = async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage();
        };

        var ex = await Wire.FailsAsync(h.Client(provider));

        Assert.Equal(ProviderErrors.Timeout, ex.Code);
        Assert.Equal(504, ProviderErrors.HttpStatus(ex.Code));
    }

    [Fact]
    public async Task StreamThatStallsAfterTheHeadersTimesOutToo()
    {
        using var h = new ProviderHarness(TimeSpan.FromMilliseconds(300));
        h.Handler.Responder = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StallingContent() });

        var ex = await Wire.FailsAsync(h.Client("openai"));

        Assert.Equal(ProviderErrors.Timeout, ex.Code);
    }

    [Fact]
    public async Task NetworkFailureIsUnreachableAndCutConnectionOrInvalidJsonIsBadResponse()
    {
        using var h = new ProviderHarness();
        h.Handler.Responder = (_, _) => throw new HttpRequestException("dns fallo con " + ProviderHarness.Key);
        var unreachable = await Wire.FailsAsync(h.Client("anthropic"));
        Assert.Equal(ProviderErrors.Unreachable, unreachable.Code);
        Assert.DoesNotContain(ProviderHarness.Key, unreachable.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(ProviderHarness.Key, string.Join('\n', h.Logs.Entries), StringComparison.Ordinal);

        h.Handler.Respond(new HttpResponseMessage(HttpStatusCode.OK) { Content = new CutContent("data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Ho\"}]}}]}\n\n") });
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("gemini"))).Code);

        h.Handler.Respond(ProviderHarness.Sse(Wire.Data("{esto no es json")));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("openai"))).Code);
        h.Handler.Respond(ProviderHarness.Sse(Wire.Data("{esto no es json")));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("gemini"))).Code);
        h.Handler.Respond(ProviderHarness.Sse(Wire.Event("content_block_delta", "{esto no es json")));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("anthropic"))).Code);
    }

    [Fact]
    public async Task CallerCancellationIsNotReportedAsAProviderError()
    {
        using var h = new ProviderHarness();
        h.Handler.Responder = async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage();
        };
        using var cts = new CancellationTokenSource(100);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in h.Client("openai").GetStreamingResponseAsync([new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.User, "x")], null, cts.Token))
            {
            }
        });
    }

    [Fact]
    public void EveryCodeHasASpanishMessageAndTheRightStatus()
    {
        Assert.Equal(7, ProviderErrors.Codes.Count);
        Assert.All(ProviderErrors.Codes, c => Assert.False(string.IsNullOrWhiteSpace(ProviderErrors.MessageFor(c))));
        Assert.Equal(502, ProviderErrors.HttpStatus(ProviderErrors.Unauthorized));
    }

    private sealed class StallingContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.CompletedTask;

        protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return Stream.Null;
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
