using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Features.Conversations;
using Pastel.Modules.Asistente.Features.Settings;

namespace Pastel.Modules.Asistente.Features;

/// <summary>Registro de manejadores y montaje de rutas bajo <c>/api/asistente</c>.</summary>
internal static class AsistenteEndpoints
{
    public static IServiceCollection AddAsistenteFeatures(this IServiceCollection services)
    {
        services.AddSingleton<ConversationLocks>();
        services.AddScoped<SettingsHandler>();
        services.AddScoped<ScopesHandler>();
        services.AddScoped<ConversationsHandler>();
        return services;
    }

    public static void Map(IEndpointRouteBuilder api)
    {
        SettingsEndpoint.Map(api);
        ConversationsEndpoint.Map(api);
    }
}
