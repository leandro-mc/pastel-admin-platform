using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Pastel.Modules.Asistente.Providers;

internal static class ProviderRegistration
{
    /// <summary>
    /// Registra <see cref="IChatProviderFactory"/> (con <c>AddSingleton</c>: gana a cualquier valor por defecto) y un <c>HttpClient</c> con nombre
    /// por proveedor, con dirección base fija. Los clientes no siguen redirecciones, no guardan cookies, no registran nada por sí mismos (se quita el registro de <c>HttpClientFactory</c>, que incluiría excepciones y rutas) y el tiempo
    /// máximo (<c>Asistente:ProviderTimeoutSeconds</c>) lo aplica el transporte a toda la llamada, flujo incluido.
    /// </summary>
    public static IServiceCollection AddAssistantProviders(this IServiceCollection services)
    {
        foreach (var definition in ChatProviderFactory.Definitions)
        {
            services.AddHttpClient(definition.HttpClientName, client =>
            {
                client.BaseAddress = definition.BaseAddress;
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Pastel-Asistente/1.0");
            })
            .ConfigurePrimaryHttpMessageHandler(CreatePrimaryHandler)
            .RemoveAllLoggers();
        }

        services.AddSingleton<IChatProviderFactory>(sp => new ChatProviderFactory(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<ILoggerFactory>()));
        return services;
    }

    /// <summary>Manejador de los proveedores: sin redirecciones (una respuesta 3xx es un error), sin cookies ni descompresión automática (el flujo SSE llega tal cual).</summary>
    internal static SocketsHttpHandler CreatePrimaryHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = System.Net.DecompressionMethods.None,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(15),
    };
}
