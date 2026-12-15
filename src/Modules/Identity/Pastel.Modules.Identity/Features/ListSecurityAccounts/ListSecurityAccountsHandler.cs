using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Modules.Identity.Security.Posture;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ListSecurityAccounts;

internal sealed class ListSecurityAccountsHandler(IdentityDbContext db, IClock clock)
{
    public const string Privileged = "privileged";
    public const string Locked = "locked";
    public const string Temporary = "temporary";

    private static readonly string OwnerNormalized = AppRole.OwnerName.ToUpperInvariant();

    public async Task<Result<PagedResult<SecurityAccount>>> HandleAsync(ListSecurityAccountsQuery query, CancellationToken cancellationToken)
    {
        var kind = query.Kind?.Trim().ToLowerInvariant() switch
        {
            null or "" or Privileged => Privileged,
            Locked => Locked,
            Temporary => Temporary,
            _ => null,
        };
        if (kind is null)
        {
            return Error.Validation(
                "identity.security.invalid_kind", "El tipo de cuentas no es válido.",
                new Dictionary<string, string[]> { ["kind"] = ["Use privileged, locked o temporary."] });
        }

        var page = PageRequest.Normalize(query.Page, query.PageSize);
        var now = clock.UtcNow;
        var inactiveBefore = now.AddDays(-SecurityPosture.InactiveDays);

        var accounts = kind switch
        {
            Locked => db.Users.AsNoTracking().Where(u => u.IsActive && u.LockoutEnd > now),
            Temporary => db.Users.AsNoTracking().Where(u => u.IsActive && u.MustChangePassword),
            _ => PrivilegedAccounts.Query(db).AsNoTracking(),
        };

        var total = await accounts.CountAsync(cancellationToken);
        var rows = await accounts
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(u => new
            {
                u.Id,
                u.DisplayName,
                u.Email,
                u.IsActive,
                Roles = u.UserRoles.Select(ur => ur.Role.Name).ToList(),
                IsOwner = u.UserRoles.Any(ur => ur.Role.NormalizedName == OwnerNormalized),
                IsAdministrator = u.UserRoles.Any(ur => ur.Role.NormalizedName == AdministratorRules.NormalizedName),
                DirectGrants = u.PermissionOverrides.Count(o => o.Effect == PermissionEffect.Grant),
                u.MustChangePassword,
                HasPassword = u.PasswordHash != null,
                u.LockoutEnd,
                LastActivityAt = db.RefreshTokens.Where(t => t.UserId == u.Id).Max(t => (DateTimeOffset?)t.CreatedAt),
                u.CreatedAt,
                ActiveSessions = db.RefreshTokens.Count(t => t.UserId == u.Id && t.RevokedAt == null && t.ExpiresAt > now),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(x => new SecurityAccount(
            x.Id, x.DisplayName, x.Email, x.IsActive, x.Roles.Order(StringComparer.Ordinal).ToArray(), x.IsOwner, x.IsAdministrator,
            x.DirectGrants, x.MustChangePassword, x.HasPassword, x.LockoutEnd > now ? x.LockoutEnd : null, x.LastActivityAt, x.CreatedAt,
            x.ActiveSessions, (x.LastActivityAt ?? x.CreatedAt) < inactiveBefore)).ToArray();
        return new PagedResult<SecurityAccount>(items, page.Page, page.PageSize, total);
    }
}
