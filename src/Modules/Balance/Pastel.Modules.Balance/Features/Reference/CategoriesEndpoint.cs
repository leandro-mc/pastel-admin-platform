using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Platform.Security;

namespace Pastel.Modules.Balance.Features.Reference;

/// <summary><c>GET /api/balance/categories</c>: las categorías de gasto, leídas de la base (fuente única para los selectores).</summary>
internal static class CategoriesEndpoint
{
    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/categories", async (ReferenceHandler h, CancellationToken ct) => Results.Json(await h.ListCategoriesAsync(ct)))
            .RequirePermission(BalancePermissions.Access);
}
