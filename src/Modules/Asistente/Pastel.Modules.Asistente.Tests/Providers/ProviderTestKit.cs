using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

/// <summary>Solicitud capturada por el manejador falso: lo que realmente saldría hacia el proveedor.</summary>
internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string Body)
{
    public JsonNode Json => JsonNode.Parse(Body)!;
}

/// <summary>Manejador HTTP falso: registra cada solicitud y responde con lo guionizado (sin red).</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    public List<RecordedRequest> Requests { get; } = [];

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Responder { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));

    public FakeHandler Respond(HttpResponseMessage response)
    {
        Responder = (_, _) => Task.FromResult(response);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => string.Join(",", h.Value));
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, headers, body));
        return await Responder(request, cancellationToken);
    }
}

/// <summary>Registro en memoria: junta TODO lo que los componentes escriben (mensaje formateado y excepción) para buscar fugas.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    public List<string> Entries { get; } = [];

    public ILogger CreateLogger(string categoryName) => new Capture(this);

    public void Dispose()
    {
    }

    private sealed class Capture(CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner.Entries.Add(formatter(state, exception) + " " + exception);
    }
}

/// <summary>Contenido que entrega un prefijo y luego falla como una conexión cortada.</summary>
internal sealed class CutContent(string prefix) : HttpContent
{
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();

    protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new CutStream(Encoding.UTF8.GetBytes(prefix)));

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }

    private sealed class CutStream(byte[] data) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position >= data.Length)
            {
                throw new IOException("conexión cortada");
            }

            var n = Math.Min(buffer.Length, data.Length - _position);
            data.AsMemory(_position, n).CopyTo(buffer);
            _position += n;
            return ValueTask.FromResult(n);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Arma la fábrica real (<c>AddAssistantProviders</c>) con el manejador primario sustituido por el falso.</summary>
internal sealed class ProviderHarness : IDisposable
{
    public const string Key = "TEST-KEY-0123456789-abcdef";

    private readonly ServiceProvider _services;

    public ProviderHarness(TimeSpan? timeout = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs));
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddAssistantProviders();
        foreach (var name in ChatProviderFactory.Definitions.Select(d => d.HttpClientName))
        {
            services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => Handler);
        }

        _services = services.BuildServiceProvider();
        Factory = timeout is null
            ? _services.GetRequiredService<IChatProviderFactory>()
            : new ChatProviderFactory(_services.GetRequiredService<IHttpClientFactory>(), () => timeout.Value, _services.GetRequiredService<ILoggerFactory>());
    }

    public FakeHandler Handler { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    public IChatProviderFactory Factory { get; }

    public IServiceProvider Services => _services;

    public IChatClient Client(string provider, string? model = null) =>
        Factory.Create(provider, model ?? Factory.Providers.First(p => p.Id == provider).DefaultModel, Key);

    public void Dispose() => _services.Dispose();

    public static HttpResponseMessage Sse(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") };

    public static HttpResponseMessage Json(HttpStatusCode status, string body, int? retryAfterSeconds = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (retryAfterSeconds is { } seconds)
        {
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        }

        return response;
    }
}

internal static class Wire
{
    /// <summary>Evento SSE con nombre (Anthropic).</summary>
    public static string Event(string name, string json) => $"event: {name}\ndata: {json}\n\n";

    /// <summary>Evento SSE solo con datos (OpenAI, Gemini).</summary>
    public static string Data(string json) => $"data: {json}\n\n";

    public static AIFunctionDeclaration Tool(string name, string description, string schemaJson) =>
        AIFunctionFactory.CreateDeclaration(name, description, JsonDocument.Parse(schemaJson).RootElement.Clone());

    public const string TaskSchema = """
        {"type":"object","properties":{"title":{"type":"string","description":"Título"},"done":{"type":"boolean"}},"required":["title"],"additionalProperties":false}
        """;

    public static async Task<List<ChatResponseUpdate>> StreamAsync(IChatClient client, IEnumerable<ChatMessage> messages, ChatOptions? options = null)
    {
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in client.GetStreamingResponseAsync(messages, options))
        {
            updates.Add(update);
        }

        return updates;
    }

    public static IEnumerable<T> Contents<T>(IEnumerable<ChatResponseUpdate> updates) => updates.SelectMany(u => u.Contents).OfType<T>();

    public static string Text(IEnumerable<ChatResponseUpdate> updates) => string.Concat(Contents<TextContent>(updates).Select(t => t.Text));

    public static async Task<ProviderException> FailsAsync(IChatClient client, ChatOptions? options = null) =>
        await Assert.ThrowsAsync<ProviderException>(() => StreamAsync(client, [new ChatMessage(ChatRole.User, "hola")], options));

    /// <summary>Compara JSON por valor (independiente del orden de propiedades y del formato).</summary>
    public static void AssertJson(string expected, JsonNode? actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Se esperaba {expected} y llegó {actual?.ToJsonString()}");
}
