using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Agents;
using Pastel.Modules.Brisa.Agents;
using Pastel.Modules.Brisa.Features;
using Pastel.Modules.Brisa.Persistence;
using Pastel.Platform.Modules;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;

namespace Pastel.Modules.Brisa;

/// <summary>Módulo Brisa: pendientes del día a día. Ver <c>MODULE.md</c> y <c>docs/modules/BRISA.md</c> para el alcance de producto.</summary>
internal sealed class BrisaModule : IPastelModule
{
    public string Code => BrisaPermissions.Code;

    public string Name => "Brisa";

    public int Order => 10;

    public IReadOnlyList<PermissionGroup> Permissions => BrisaPermissions.Groups;

    public IReadOnlyList<SuggestedRole> SuggestedRoles { get; } =
    [
        new("Brisa — Usuario", "Usa Brisa y gestiona sus propios pendientes.", [BrisaPermissions.Access, BrisaPermissions.ItemsManage], SelfService: true),
    ];

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPastelDbContext<BrisaDbContext>(configuration, BrisaDbContext.Schema);
        services.AddBrisaFeatures();

        // Sin brisa.access el 403 lleva un código propio: el cliente móvil sabe que debe ofrecer activar Brisa (PUT /api/auth/apps/brisa).
        services.AddPermissionDeniedError(BrisaPermissions.Access, BrisaErrors.NotActivated);
        services.AddAgentTools<BrisaTools>(BrisaAgent.Definition);
    }

    public void MapEndpoints(IEndpointRouteBuilder api) => BrisaEndpoints.Map(api);

    public Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        PastelDbContextExtensions.MigrateModuleAsync<BrisaDbContext>(services, cancellationToken);

    public Task<bool> HasPendingMigrationsAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        PastelDbContextExtensions.HasPendingMigrationsAsync<BrisaDbContext>(services, cancellationToken);
}
