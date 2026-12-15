using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ListSessions;

internal sealed class ListSessionsHandler(
    IdentityDbContext db, IClock clock, ICurrentUser currentUser, SessionCookies cookies, IHttpContextAccessor accessor)
{
    private const int MaxSearchLength = 100;

    public async Task<Result<PagedResult<SecuritySession>>> HandleAsync(ListSessionsQuery query, CancellationToken cancellationToken)
    {
        var page = PageRequest.Normalize(query.Page, query.PageSize);
        var now = clock.UtcNow;
        var sessions = db.RefreshTokens.AsNoTracking().Where(t => t.RevokedAt == null && t.ExpiresAt > now && t.User.IsActive);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = LikePattern.Contains(query.Search.Trim()[..Math.Min(query.Search.Trim().Length, MaxSearchLength)]);
            sessions = sessions.Where(t =>
                EF.Functions.ILike(t.User.Email, pattern, LikePattern.EscapeCharacter)
                || EF.Functions.ILike(t.User.DisplayName, pattern, LikePattern.EscapeCharacter));
        }

        var total = await sessions.CountAsync(cancellationToken);
        var currentId = await CurrentSession.ResolveAsync(db, cookies, accessor.HttpContext, currentUser.UserId, cancellationToken);
        var rows = await sessions
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(t => new
            {
                t.Id,
                t.UserId,
                t.User.DisplayName,
                t.User.Email,
                Roles = t.User.UserRoles.Select(ur => ur.Role.Name).ToList(),
                t.CreatedAt,
                t.ExpiresAt,
                t.CreatedByIp,
                PersonSessions = db.RefreshTokens.Count(x => x.UserId == t.UserId && x.RevokedAt == null && x.ExpiresAt > now),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(x => new SecuritySession(
            x.Id, x.UserId, x.DisplayName, x.Email, x.Roles.Order(StringComparer.Ordinal).ToArray(), x.CreatedAt, x.ExpiresAt,
            x.CreatedByIp, x.Id == currentId, x.PersonSessions)).ToArray();
        return new PagedResult<SecuritySession>(items, page.Page, page.PageSize, total);
    }
}
