using Microsoft.EntityFrameworkCore;
using Pastel.Agents;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ListAgentGrants;

internal sealed class ListAgentGrantsHandler(IdentityDbContext db, IClock clock)
{
    private const int MaxSearchLength = 100;

    public async Task<Result<PagedResult<SecurityAgent>>> HandleAsync(ListAgentGrantsQuery query, CancellationToken cancellationToken)
    {
        var page = PageRequest.Normalize(query.Page, query.PageSize);
        var now = clock.UtcNow;
        var since7d = now.AddDays(-7);

        var grants = db.AgentGrants.AsNoTracking().AsQueryable();
        if (!string.Equals(query.Status, "all", StringComparison.OrdinalIgnoreCase))
        {
            grants = grants.Where(g => g.RevokedAt == null && g.ExpiresAt > now);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var pattern = LikePattern.Contains(term[..Math.Min(term.Length, MaxSearchLength)]);
            grants = grants.Where(g =>
                EF.Functions.ILike(g.Client.Name, pattern, LikePattern.EscapeCharacter)
                || EF.Functions.ILike(g.User.Email, pattern, LikePattern.EscapeCharacter));
        }

        var total = await grants.CountAsync(cancellationToken);
        var rows = await grants
            .OrderByDescending(g => g.LastUsedAt ?? g.CreatedAt).ThenByDescending(g => g.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(g => new
            {
                g.Id,
                ClientName = g.Client.Name,
                g.Client.RedirectUris,
                g.Module,
                g.Scopes,
                g.UserId,
                g.User.DisplayName,
                g.User.Email,
                g.CreatedAt,
                g.LastUsedAt,
                g.ExpiresAt,
                g.RevokedAt,
                g.RevokedReason,
            })
            .ToListAsync(cancellationToken);

        // Una sola consulta agrupada para toda la página (sin una por conexión). Usa el índice (GrantId, At).
        var ids = rows.Select(x => x.Id).ToArray();
        var activity = ids.Length == 0
            ? []
            : await db.AgentActivities.AsNoTracking()
                .Where(a => ids.Contains(a.GrantId) && a.At >= since7d)
                .GroupBy(a => a.GrantId)
                .Select(g => new { GrantId = g.Key, Calls = g.Count(), Failed = g.Count(a => a.Outcome != "ok") })
                .ToDictionaryAsync(x => x.GrantId, cancellationToken);

        var items = rows.Select(x =>
        {
            activity.TryGetValue(x.Id, out var counts);
            var status = x.RevokedAt is not null ? "revoked" : x.ExpiresAt <= now ? "expired" : "active";
            return new SecurityAgent(
                x.Id, x.ClientName, x.RedirectUris.Length == 0 ? null : AgentRedirects.DisplayHost(x.RedirectUris[0]), x.Module,
                x.Scopes, x.UserId, x.DisplayName, x.Email, x.CreatedAt, x.LastUsedAt, x.ExpiresAt, x.RevokedAt, x.RevokedReason,
                status, counts?.Calls ?? 0, counts?.Failed ?? 0);
        }).ToArray();
        return new PagedResult<SecurityAgent>(items, page.Page, page.PageSize, total);
    }
}
