using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Agents;
using Pastel.Documents;
using Pastel.Modules.Cosecha.Agents;
using Pastel.Modules.Cosecha.Features;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.Platform.Modules;
using Pastel.Platform.Persistence;

namespace Pastel.Modules.Cosecha;

/// <summary>Módulo Cosecha: planear envíos de una asociación de productores a varios compradores. Ver <c>MODULE.md</c> y <c>docs/modules/COSECHA.md</c>.</summary>
internal sealed class CosechaModule : IPastelModule
{
    public string Code => CosechaPermissions.Code;

    public string Name => "Cosecha";

    public int Order => 40;

    public IReadOnlyList<PermissionGroup> Permissions => CosechaPermissions.Groups;

    public IReadOnlyList<SuggestedRole> SuggestedRoles { get; } =
    [
        new(
            "Cosecha — Gestor",
            "Gestiona todo Cosecha: catálogo, productores, compradores, pedidos, envíos, pagos y reportes.",
            [
                CosechaPermissions.Access,
                CosechaPermissions.CatalogRead,
                CosechaPermissions.CatalogManage,
                CosechaPermissions.ProducersRead,
                CosechaPermissions.ProducersManage,
                CosechaPermissions.BuyersRead,
                CosechaPermissions.BuyersManage,
                CosechaPermissions.OrdersRead,
                CosechaPermissions.OrdersManage,
                CosechaPermissions.ShipmentsRead,
                CosechaPermissions.ShipmentsManage,
                CosechaPermissions.SettlementsRead,
                CosechaPermissions.SettlementsManage,
                CosechaPermissions.ReportsRead,
                CosechaPermissions.MarketRead,
                CosechaPermissions.MarketManage,
            ]),
        new(
            "Cosecha — Comercial",
            "Busca y atiende compradores: prospectos, contacto, muestras, cotizaciones y kit. No ve pagos a productores.",
            [
                CosechaPermissions.Access,
                CosechaPermissions.MarketRead,
                CosechaPermissions.MarketManage,
                CosechaPermissions.BuyersRead,
                CosechaPermissions.CatalogRead,
                CosechaPermissions.OrdersRead,
            ]),
        new("Cosecha — Comprador", "Consulta solo sus pedidos y el estado de sus envíos.", [CosechaPermissions.Access, CosechaPermissions.OrdersReadOwn]),
    ];

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPastelDbContext<CosechaDbContext>(configuration, CosechaDbContext.Schema).AddCosechaFeatures().AddCosechaMarket(configuration).AddPastelDocuments(configuration);
        services.AddAgentTools<CosechaTools>(CosechaAgent.Definition);
    }

    public void MapEndpoints(IEndpointRouteBuilder api) => CosechaEndpoints.Map(api);

    public Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        PastelDbContextExtensions.MigrateModuleAsync<CosechaDbContext>(services, cancellationToken);

    public Task<bool> HasPendingMigrationsAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        PastelDbContextExtensions.HasPendingMigrationsAsync<CosechaDbContext>(services, cancellationToken);
}
