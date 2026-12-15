using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Features.Conversations;
using Pastel.Modules.Asistente.Features.Actions;
using Pastel.Modules.Asistente.Features.Messages;
using Pastel.Modules.Asistente.Features.ToolCalls;
using Pastel.Modules.Asistente.Features.Undo;
using Pastel.Modules.Asistente.Features.Settings;

namespace Pastel.Modules.Asistente.Features;

/// <summary>Registro de manejadores y montaje de rutas bajo <c>/api/asistente</c>.</summary>
internal static class AsistenteEndpoints
{
    public static IServiceCollection AddAsistenteFeatures(this IServiceCollection services)
    {
        services.AddSingleton<ConversationLocks>();
        services.AddSingleton<ICatalogSource, ScopedCatalogSource>();
        services.AddScoped<SettingsHandler>();
        services.AddScoped<ScopesHandler>();
        services.AddScoped<ConversationsHandler>();
        services.AddScoped<IChatStore, EfChatStore>();
        services.AddScoped<ToolRunner>();
        services.AddScoped<ChatEngine>();
        services.AddScoped<TurnPreparer>();
        services.AddScoped<MessagesHandler>();
        services.AddScoped<ActionsHandler>();
        services.AddScoped<UndoHandler>();
        services.AddScoped<ToolResultHandler>();
        return services;
    }

    public static void Map(IEndpointRouteBuilder api)
    {
        SettingsEndpoint.Map(api);
        ConversationsEndpoint.Map(api);
    }
}
