using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Destino de los eventos del turno. El motor no sabe de HTTP: en las pruebas es una lista.</summary>
internal interface IChatEventSink
{
    ValueTask SendAsync(string name, object data);
}

/// <summary>
/// Escritor de <c>text/event-stream</c> (<c>MODULE.md</c> «Flujo SSE»): cabeceras al instante, un evento por <c>event:</c>/<c>data:</c> de una
/// línea, comentario <c>: ping</c> periódico para mantener viva la conexión por los proxys, y tolerancia a que la persona cierre la pestaña
/// (los envíos pasan a ser no-ops; el turno se cancela por <c>RequestAborted</c>).
/// </summary>
internal sealed class SseWriter(HttpContext http) : IChatEventSink, IAsyncDisposable
{
    /// <summary><c>no-transform</c> impide que un proxy comprima o reescriba el flujo; <c>no-store</c> que se guarde.</summary>
    public const string CacheControlValue = "no-store, no-transform";

    public const string ContentTypeValue = "text/event-stream; charset=utf-8";

    /// <summary>Intervalo del <c>: ping</c> (15 s; las pruebas lo acortan).</summary>
    public static TimeSpan PingInterval { get; set; } = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private Task _pings = Task.CompletedTask;
    private bool _disconnected;

    public async Task StartAsync()
    {
        var response = http.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = ContentTypeValue;
        response.Headers[HeaderNames.CacheControl] = CacheControlValue;
        response.Headers["X-Accel-Buffering"] = "no";
        await response.StartAsync(http.RequestAborted);
        _pings = PingLoopAsync();
    }

    public async ValueTask SendAsync(string name, object data) =>
        await WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(data, Json)}\n\n");

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _pings;
        _stop.Dispose();
        _gate.Dispose();
    }

    private async Task PingLoopAsync()
    {
        using var timer = new PeriodicTimer(PingInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                await WriteAsync(": ping\n\n");
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async ValueTask WriteAsync(string text)
    {
        if (_disconnected)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (_disconnected)
            {
                return;
            }

            await http.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(text));
            await http.Response.Body.FlushAsync();
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            _disconnected = true;
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Resultado de un endpoint que responde con un flujo SSE: abre la respuesta, ejecuta el turno y libera lo que lo sostiene (conversación, cliente del proveedor).</summary>
internal sealed class SseResult(Func<SseWriter, Task> run, IAsyncDisposable? lease) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        await using var disposeLease = lease;
        await using var writer = new SseWriter(httpContext);
        await writer.StartAsync();
        await run(writer);
    }
}
