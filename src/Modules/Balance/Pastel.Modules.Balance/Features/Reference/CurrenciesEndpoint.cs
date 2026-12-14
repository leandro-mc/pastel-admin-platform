using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Platform.Security;

namespace Pastel.Modules.Balance.Features.Reference;

/// <summary><c>GET /api/balance/currencies</c>: el catálogo de monedas (fuente única para la interfaz).</summary>
internal static class CurrenciesEndpoint
{
    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/currencies", (ReferenceHandler h) => Results.Json(h.ListCurrencies())).RequirePermission(BalancePermissions.Access);
}
