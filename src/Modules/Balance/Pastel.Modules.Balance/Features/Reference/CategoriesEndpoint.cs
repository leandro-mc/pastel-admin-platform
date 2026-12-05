using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Balance.Common;
using Pastel.Modules.Balance.Persistence;
using Pastel.Platform.Security;

namespace Pastel.Modules.Balance.Features.Reference;

/// <summary><c>GET /api/balance/categories</c>: las categorías de gasto, leídas de la base (fuente única para los selectores).</summary>
internal static class CategoriesEndpoint
{
    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/categories", async (BalanceDbContext db, CancellationToken ct) =>
            Results.Json(await db.ExpenseCategories.AsNoTracking().OrderBy(x => x.SortOrder).Select(x => new CategoryDto(x.Code, x.Name)).ToListAsync(ct)))
            .RequirePermission(BalancePermissions.Access);
}
