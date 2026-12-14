using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Features;
using Pastel.Modules.Asistente.Persistence;
using Pastel.Modules.Asistente.Providers;
using Pastel.Platform.Modules;
using Pastel.Platform.Persistence;

namespace Pastel.Modules.Asistente;

/// <summary>
/// Módulo Asistente: chat dentro de Pastel con un proveedor de IA de la persona (Gemini, OpenAI o Anthropic, con su propia clave)
/// que consulta y modifica lo que ella puede en las demás apps. Ver <c>MODULE.md</c> y <c>docs/modules/ASISTENTE.md</c>.
/// </summary>
internal sealed class AsistenteModule : IPastelModule
{
    public string Code => AsistentePermissions.Code;

    public string Name => "Asistente";

    public int Order => 60;

    public IReadOnlyList<PermissionGroup> Permissions => AsistentePermissions.Groups;

    public IReadOnlyList<SuggestedRole> SuggestedRoles { get; } =
    [
        new("Asistente — Usuario", "Usa el asistente de IA con su propio proveedor y clave.", [AsistentePermissions.Access], SelfService: true),
    ];

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPastelDbContext<AsistenteDbContext>(configuration, AsistenteDbContext.Schema);
        services.AddAssistantProviders();
        services.TryAddSingleton<IChatProviderFactory, UnavailableChatProviderFactory>();
        services.AddAsistenteCore(configuration);
        services.AddAsistenteFeatures();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        AsistenteEndpoints.Map(api);
    }

    public Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        PastelDbContextExtensions.MigrateModuleAsync<AsistenteDbContext>(services, cancellationToken);

    public Task<bool> HasPendingMigrationsAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        PastelDbContextExtensions.HasPendingMigrationsAsync<AsistenteDbContext>(services, cancellationToken);
}
