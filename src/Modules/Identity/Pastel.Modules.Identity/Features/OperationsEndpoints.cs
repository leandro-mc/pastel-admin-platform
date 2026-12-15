using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Features.Backups;
using Pastel.Modules.Identity.Features.Storage;
using Pastel.Modules.Identity.Security;

namespace Pastel.Modules.Identity.Features;

/// <summary>
/// Pantallas «Respaldos» y «Almacenamiento» de Workspace: servicios, límites de uso y rutas <c>/api/admin/backups</c> y
/// <c>/api/admin/storage</c>. Todo es de solo propietario (<see cref="OperationsPermissions"/>) y queda auditado.
/// </summary>
internal static class OperationsEndpoints
{
    public static IServiceCollection AddIdentityOperations(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .Validate(
                x => x.LimitBytes is >= StorageOptions.MinLimitBytes and <= StorageOptions.MaxLimitBytes,
                "Identity:Storage:LimitBytes debe estar entre 16 MiB y 10 TiB.")
            .ValidateOnStart();
        services.AddIdentityOpsRateLimits(configuration);
        services.AddSingleton<ReadAuditThrottle>();
        services.AddSingleton<StorageReadingCache>();
        services.AddScoped<BackupsHandler>();
        services.AddScoped<StorageCatalog>();
        services.AddScoped<StorageHandler>();
        services.AddScoped<StorageSnapshotter>();
        services.AddHostedService<StorageSnapshotService>();
        return services;
    }

    public static void Map(IEndpointRouteBuilder apiRoot)
    {
        BackupsEndpoint.Map(apiRoot.MapGroup("/admin/backups"));
        StorageEndpoint.Map(apiRoot.MapGroup("/admin/storage"));
    }
}
