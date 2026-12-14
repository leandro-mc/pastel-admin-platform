using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Pastel.Modules.Asistente.Providers.Http;

/// <summary>
/// Respuesta 2xx abierta de un proveedor. Todas las lecturas están acotadas y comparten el tiempo máximo de la llamada; los fallos de red
/// o de formato salen como <see cref="ProviderException"/> y la cancelación de la persona se propaga tal cual.
/// </summary>
internal sealed class ProviderCall(
    string provider, HttpResponseMessage response, CancellationTokenSource deadline, CancellationToken caller, ILogger logger) : IDisposable
{
    public const int MaxJsonBytes = 4 * 1024 * 1024;

    private SseReader? _events;

    /// <summary>Siguiente evento del flujo SSE, o <see langword="null"/> al terminar.</summary>
    public async Task<SseEvent?> NextEventAsync()
    {
        try
        {
            _events ??= new SseReader(await response.Content.ReadAsStreamAsync(deadline.Token));
            return await _events.ReadEventAsync(deadline.Token);
        }
        catch (Exception ex) when (ex is not ProviderException)
        {
            throw Translate(ex) ?? ex;
        }
    }

    /// <summary>Cuerpo JSON completo (listas de modelos), con tope de tamaño. El llamador libera el documento.</summary>
    public async Task<JsonDocument> ReadJsonAsync()
    {
        try
        {
            if (response.Content.Headers.ContentLength > MaxJsonBytes)
            {
                throw ProviderErrors.Create(ProviderErrors.BadResponse);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, deadline.Token)) > 0)
            {
                if (buffer.Length + read > MaxJsonBytes)
                {
                    throw ProviderErrors.Create(ProviderErrors.BadResponse);
                }

                buffer.Write(chunk, 0, read);
            }

            return JsonDocument.Parse(buffer.ToArray());
        }
        catch (Exception ex) when (ex is not ProviderException)
        {
            throw Translate(ex) ?? ex;
        }
    }

    public void Dispose()
    {
        response.Dispose();
        deadline.Dispose();
    }

    /// <summary>Excepción estable para un fallo de lectura, o <see langword="null"/> si debe seguir como está (cancelación de la persona).</summary>
    private ProviderException? Translate(Exception ex)
    {
        if (ex is OperationCanceledException)
        {
            if (caller.IsCancellationRequested)
            {
                return null;
            }

            logger.LogWarning("El proveedor de IA {Provider} no terminó a tiempo", provider);
            return ProviderErrors.Create(ProviderErrors.Timeout);
        }

        if (ex is IOException or HttpRequestException or ObjectDisposedException or JsonException or InvalidOperationException)
        {
            logger.LogWarning("La respuesta del proveedor de IA {Provider} se interrumpió o no es válida ({Kind})", provider, ex.GetType().Name);
            return ProviderErrors.Create(ProviderErrors.BadResponse);
        }

        return null;
    }
}
