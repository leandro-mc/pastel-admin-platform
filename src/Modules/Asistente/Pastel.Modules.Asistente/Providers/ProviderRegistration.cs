using Microsoft.Extensions.DependencyInjection;

namespace Pastel.Modules.Asistente.Providers;

internal static class ProviderRegistration
{
    /// <summary>Registra <see cref="IChatProviderFactory"/> y sus <c>HttpClient</c>. La implementación llega con el paquete «proveedores».</summary>
    public static IServiceCollection AddAssistantProviders(this IServiceCollection services) => services;
}
