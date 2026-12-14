using System.Net;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class ProviderSecurityTests
{
    [Fact]
    public async Task TheKeyIsNeverInAnyUrlLogOrExceptionAcrossSuccessAndFailure()
    {
        using var h = new ProviderHarness();
        var errors = new List<string>();
        foreach (var provider in new[] { "anthropic", "openai", "gemini" })
        {
            foreach (var response in new[] { ProviderHarness.Json(HttpStatusCode.Unauthorized, """{"error":{"message":"clave @@K@@ inválida"}}""".Replace("@@K@@", ProviderHarness.Key, StringComparison.Ordinal)), ProviderHarness.Sse("data: {oops}\n\n") })
            {
                h.Handler.Respond(response);
                errors.Add((await Wire.FailsAsync(h.Client(provider))).ToString());
            }

            h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.Unauthorized, """{"error":{"message":"clave @@K@@"}}""".Replace("@@K@@", ProviderHarness.Key, StringComparison.Ordinal)));
            var listed = await h.Factory.ListModelsAsync(provider, ProviderHarness.Key, CancellationToken.None);
            Assert.True(listed.IsFailure);
            errors.Add(listed.Error.Message + listed.Error.Code);
        }

        Assert.NotEmpty(h.Handler.Requests);
        Assert.All(h.Handler.Requests, r =>
        {
            Assert.DoesNotContain(ProviderHarness.Key, r.Uri.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("key=", r.Uri.Query, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ProviderHarness.Key, r.Body, StringComparison.Ordinal);
        });
        Assert.All(errors, e => Assert.DoesNotContain(ProviderHarness.Key, e, StringComparison.Ordinal));
        Assert.DoesNotContain(ProviderHarness.Key, string.Join('\n', h.Logs.Entries), StringComparison.Ordinal);
        Assert.NotEmpty(h.Logs.Entries);
    }

    [Theory]
    [InlineData("clave con espacio")]
    [InlineData("clave\nX-Inyectada: 1")]
    [InlineData("clavé")]
    [InlineData("")]
    public async Task KeysThatCouldBreakAHeaderAreRejectedWithoutEchoingThem(string key)
    {
        using var h = new ProviderHarness();

        var create = Assert.Throws<ProviderException>(() => h.Factory.Create("openai", "gpt-4.1", key));
        var listed = await h.Factory.ListModelsAsync("gemini", key, CancellationToken.None);

        Assert.Equal(ProviderErrors.Unauthorized, create.Code);
        Assert.Equal(ProviderErrors.Unauthorized, listed.Error.Code);
        Assert.DoesNotContain("X-Inyectada", create.ToString() + listed.Error.Message, StringComparison.Ordinal);
        Assert.Empty(h.Handler.Requests);
    }

    [Fact]
    public void NamedClientsHaveFixedBaseAddressesAndNoRedirects()
    {
        using var h = new ProviderHarness();
        var clients = h.Services.GetRequiredService<IHttpClientFactory>();

        Assert.Equal("https://api.anthropic.com/v1/", clients.CreateClient("asistente-anthropic").BaseAddress!.ToString());
        Assert.Equal("https://api.openai.com/v1/", clients.CreateClient("asistente-openai").BaseAddress!.ToString());
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/", clients.CreateClient("asistente-gemini").BaseAddress!.ToString());
        using var handler = ProviderRegistration.CreatePrimaryHandler();
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
    }

    [Fact]
    public async Task TheRealHandlerDoesNotFollowRedirectsOverALoopbackServer()
    {
        var port = FreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var hits = new List<string>();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                hits.Add(context.Request.RawUrl!);
                context.Response.StatusCode = 302;
                context.Response.RedirectLocation = $"http://127.0.0.1:{port}/destino-final";
                context.Response.Close();
            }
        });
        using var client = new HttpClient(ProviderRegistration.CreatePrimaryHandler());

        using var response = await client.GetAsync($"http://127.0.0.1:{port}/origen");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(["/origen"], hits);
    }

    [Fact]
    public async Task OversizedLineOrStreamIsCutAsBadResponse()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse("data: " + new string('x', SseReaderLimits.Line + 10) + "\n\n"));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("openai"))).Code);

        var chunk = Wire.Data("""{"choices":[{"delta":{"content":"@@Y@@"}}]}""".Replace("@@Y@@", new string('y', 200_000), StringComparison.Ordinal));
        h.Handler.Respond(ProviderHarness.Sse(string.Concat(Enumerable.Repeat(chunk, 50))));
        Assert.Equal(ProviderErrors.BadResponse, (await Wire.FailsAsync(h.Client("openai"))).Code);
    }

    [Fact]
    public async Task ChatOptionsModelIdCannotChangeTheModelOrTheUrl()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Sse(Wire.Data("""{"candidates":[{"content":{"parts":[{"text":"x"}]},"finishReason":"STOP"}]}""")));

        await Wire.StreamAsync(h.Client("gemini", "gemini-2.5-flash"), [new ChatMessage(ChatRole.User, "x")], new ChatOptions { ModelId = "../../otro:modelo" });

        Assert.Contains("/models/gemini-2.5-flash:streamGenerateContent", h.Handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    private static int FreePort()
    {
        var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }

    private static class SseReaderLimits
    {
        public const int Line = Pastel.Modules.Asistente.Providers.Http.SseReader.DefaultMaxLineBytes;
    }
}
