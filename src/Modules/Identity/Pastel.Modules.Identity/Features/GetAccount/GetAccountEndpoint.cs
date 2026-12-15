using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.GetAccount;

/// <summary>
/// <c>GET /api/auth/account</c>: los datos que la persona de la sesión puede editar en «Mi cuenta». La cuenta sale siempre de la
/// sesión; no hay ningún identificador en la ruta, la consulta ni el cuerpo.
/// </summary>
internal static class GetAccountEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) => auth.MapGet("/account", HandleAsync).RequireSession();

    private static async Task<IResult> HandleAsync(
        ICurrentUser currentUser, IdentityDbContext db, AccountViewFactory view, HttpContext http, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        var user = await db.Users.AsNoTracking().Include(x => x.ExternalLogins)
            .SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        return user is null
            ? PastelProblem.From(IdentityErrors.InvalidSession, http)
            : Results.Ok(await view.BuildAsync(user, cancellationToken));
    }
}
