using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Pastel.Platform.Modules;

namespace Pastel.Agents;

internal static class AssistantToolHosting
{
    /// <summary>
    /// Registra el catálogo del asistente: el conjunto de herramientas (singleton, se construye una vez) y el catálogo por petición,
    /// más una comprobación de arranque que construye el conjunto antes de aceptar tráfico (nombres repetidos o marcas inválidas
    /// detienen el arranque, no el primer chat). Sin ninguna app registrada el catálogo existe y está vacío.
    /// </summary>
    public static IServiceCollection AddAssistantToolCatalog(this IServiceCollection services)
    {
        services.TryAddSingleton<AssistantToolSet>();
        services.TryAddScoped<IAssistantToolCatalog, AssistantToolCatalog>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPastelStartupTask, AssistantToolStartupCheck>());
        return services;
    }
}

/// <summary>Construye (y con ello valida) las herramientas del asistente al arrancar, antes de las migraciones.</summary>
internal sealed class AssistantToolStartupCheck : IPastelStartupTask
{
    public int Order => -1000;

    public Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var set = services.GetRequiredService<AssistantToolSet>();
        services.GetRequiredService<ILoggerFactory>().CreateLogger("Pastel.Agents").LogInformation(
            "Herramientas del asistente: {Tools} en {Modules} apps; {Unsupported} sin soporte en proceso",
            set.Tools.Count, set.Modules.Count, set.Unsupported.Count);
        return Task.CompletedTask;
    }
}
