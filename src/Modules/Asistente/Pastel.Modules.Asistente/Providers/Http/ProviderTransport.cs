using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Pastel.Modules.Asistente.Providers.Http;

/// <summary>
/// Envío de solicitudes a UN proveedor con un <see cref="HttpClient"/> cuya <c>BaseAddress</c> es fija (las rutas son relativas: ninguna
/// entrada de la persona puede cambiar el servidor). Aplica un tiempo máximo TOTAL por llamada (cabeceras y flujo), traduce los
/// fallos a <see cref="ProviderException"/> y solo registra metadatos (proveedor, estado, tipo): nunca la clave ni cuerpos.
/// </summary>
internal sealed class ProviderTransport(string provider, HttpClient http, TimeSpan timeout, ILogger logger)
{
    public string Provider { get; } = provider;

    /// <summary>
    /// Envía la solicitud y devuelve la respuesta abierta (2xx) para leerla acotada. Cualquier otro estado, incluidas las redirecciones,
    /// sale como <see cref="ProviderException"/> sin copiar el cuerpo.
    /// </summary>
    public async Task<ProviderCall> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            deadline.Dispose();
            logger.LogWarning("El proveedor de IA {Provider} no respondió a tiempo", Provider);
            throw ProviderErrors.Create(ProviderErrors.Timeout);
        }
        catch (HttpRequestException ex)
        {
            deadline.Dispose();
            logger.LogWarning("No se pudo contactar al proveedor de IA {Provider}: {Reason}", Provider, ex.HttpRequestError);
            throw ProviderErrors.Create(ProviderErrors.Unreachable);
        }
        catch
        {
            deadline.Dispose();
            throw;
        }

        if (response.IsSuccessStatusCode)
        {
            return new ProviderCall(Provider, response, deadline, cancellationToken, logger);
        }

        try
        {
            throw await ProviderErrorClassifier.FromResponseAsync(Provider, response, logger, deadline.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw ProviderErrors.Create(ProviderErrors.Timeout);
        }
        finally
        {
            response.Dispose();
            deadline.Dispose();
        }
    }

    /// <summary>Error recibido dentro de un flujo ya abierto (<c>event: error</c>, <c>{"error":…}</c>).</summary>
    public ProviderException StreamError(JsonElement payload) => ProviderErrorClassifier.FromPayload(Provider, payload, logger);
}
