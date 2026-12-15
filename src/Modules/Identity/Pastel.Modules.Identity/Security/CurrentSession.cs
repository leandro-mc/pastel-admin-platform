using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Persistence;

namespace Pastel.Modules.Identity.Security;

/// <summary>
/// Identifica la sesión de quien hace la petición, para no cerrarla por accidente. La cookie de renovación viaja en cada llamada a la API;
/// su huella se busca entre las sesiones de esa misma cuenta. Si la cookie corresponde a una renovación recién rotada (gracia de reuso),
/// la sesión es la que la sucedió. Si no se puede identificar devuelve <c>null</c> y las acciones que lo necesitan se niegan.
/// </summary>
internal static class CurrentSession
{
    private const int MaxTokenLength = 256;

    public static async Task<Guid?> ResolveAsync(
        IdentityDbContext db, SessionCookies cookies, HttpContext? http, Guid? userId, CancellationToken cancellationToken)
    {
        var token = http is null ? null : cookies.ReadRefresh(http.Request);
        if (userId is null || token is null || token.Length > MaxTokenLength)
        {
            return null;
        }

        var hash = TokenSecrets.Hash(token);
        var row = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.TokenHash == hash && t.UserId == userId)
            .Select(t => new { t.Id, t.RevokedAt, t.ReplacedByTokenHash })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        if (row.RevokedAt is null)
        {
            return row.Id;
        }

        if (row.ReplacedByTokenHash is null)
        {
            return null;
        }

        return await db.RefreshTokens.AsNoTracking()
            .Where(t => t.TokenHash == row.ReplacedByTokenHash && t.UserId == userId && t.RevokedAt == null)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
