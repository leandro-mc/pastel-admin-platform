using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Modules;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.AppAccess;

internal sealed record ManagedAppView(string Code, string Name);

/// <summary><c>Grantable</c> solo orienta a la interfaz: el servidor vuelve a comprobarlo al guardar.</summary>
internal sealed record AppRoleView(Guid Id, string Name, string? Description, bool Grantable);

internal sealed record AppUserView(Guid Id, string DisplayName, string Email, bool IsActive, IReadOnlyList<Guid> RoleIds);

internal sealed record AppAccessView(
    ManagedAppView App, IReadOnlyList<AppRoleView> Roles, IReadOnlyList<AppUserView> Users, int Page, int PageSize, int TotalCount);

internal sealed record SetAppAccessRequest(Guid[]? RoleIds);

internal sealed record AppAccessChanged(IReadOnlyList<Guid> RoleIds);

/// <summary>
/// Accesos de una aplicación: quién tiene cada uno de sus roles. Un rol es de una app cuando no es de sistema y todos
/// sus permisos son de ella; estas rutas no pueden dar ni quitar ningún otro.
/// </summary>
internal sealed class AppAccessHandler(
    IdentityDbContext db, ModuleCatalog catalog, IPermissionEvaluator evaluator, IPrivilegeGuard guard,
    IAuditTrail audit, ICurrentUser currentUser, IHttpContextAccessor accessor)
{
    public async Task<IReadOnlyList<ManagedAppView>> ListAppsAsync(CancellationToken cancellationToken)
    {
        var enabled = await db.Modules.AsNoTracking().Where(m => m.IsEnabled).Select(m => m.Code).ToListAsync(cancellationToken);
        return catalog.ManagedApps.Where(m => enabled.Contains(m.Code)).Select(m => new ManagedAppView(m.Code, m.Name)).ToList();
    }

    public async Task<Result<AppAccessView>> GetAsync(
        string code, string? search, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var app = (await ListAppsAsync(cancellationToken)).FirstOrDefault(m => m.Code == code);
        if (app is null)
        {
            return IdentityErrors.AppNotFound;
        }

        var roles = await RolesOfAsync(code, cancellationToken);
        var isOwner = accessor.HttpContext?.GetSessionUser()?.Roles
            .Contains(AppRole.OwnerName, StringComparer.OrdinalIgnoreCase) ?? false;
        var held = currentUser.UserId is { } actorId
            ? await evaluator.GetEffectivePermissionsAsync(actorId, cancellationToken)
            : new HashSet<string>();
        var roleViews = roles.Select(role => new AppRoleView(
            role.Id, role.Name, role.Description,
            isOwner || role.RolePermissions.All(x => held.Contains(x.Permission.Code)
                && catalog.GrantPolicyOf(x.Permission.Code) == PermissionGrantPolicy.Delegable))).ToList();

        var request = PageRequest.Normalize(page, pageSize);
        var users = db.Users.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = LikePattern.Contains(search);
            users = users.Where(x => EF.Functions.ILike(x.Email, pattern, LikePattern.EscapeCharacter)
                || EF.Functions.ILike(x.DisplayName, pattern, LikePattern.EscapeCharacter));
        }

        var total = await users.CountAsync(cancellationToken);
        var roleIds = roles.Select(r => r.Id).ToArray();
        var rows = await users.OrderBy(x => x.NormalizedEmail).Skip(request.Skip).Take(request.PageSize)
            .Select(x => new
            {
                x.Id,
                x.DisplayName,
                x.Email,
                x.IsActive,
                RoleIds = x.UserRoles.Where(link => roleIds.Contains(link.RoleId)).Select(link => link.RoleId).ToList(),
            })
            .ToListAsync(cancellationToken);
        return new AppAccessView(
            app, roleViews,
            rows.Select(x => new AppUserView(x.Id, x.DisplayName, x.Email, x.IsActive, x.RoleIds)).ToList(),
            request.Page, request.PageSize, total);
    }

    public Task<Result<AppAccessChanged>> SetAsync(
        string code, Guid userId, SetAppAccessRequest request, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyAsync(code, userId, request, token), cancellationToken);

    private async Task<Result<AppAccessChanged>> ApplyAsync(
        string code, Guid userId, SetAppAccessRequest request, CancellationToken cancellationToken)
    {
        if ((await ListAppsAsync(cancellationToken)).All(m => m.Code != code))
        {
            return IdentityErrors.AppNotFound;
        }

        var user = await db.FindWithRolesAsync(userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var roles = await RolesOfAsync(code, cancellationToken);
        var requested = (request.RoleIds ?? []).Distinct().ToHashSet();
        if (requested.Any(id => roles.All(role => role.Id != id)))
        {
            return IdentityErrors.AppRoleNotInApp;
        }

        var current = user.UserRoles.Where(link => roles.Any(role => role.Id == link.RoleId)).ToList();
        var changed = roles.Where(role => requested.Contains(role.Id) != current.Any(link => link.RoleId == role.Id)).ToList();
        if (changed.Count == 0)
        {
            return new AppAccessChanged(requested.ToList());
        }

        if (await guard.AuthorizeActionOnUserAsync(user, "set_app_roles", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (await guard.AuthorizeAppRoleChangeAsync(user, changed, "set_app_roles", cancellationToken) is { } roleDenied)
        {
            return roleDenied;
        }

        var before = current.Select(link => link.Role.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        db.UserRoles.RemoveRange(current.Where(link => !requested.Contains(link.RoleId)).ToArray());
        foreach (var role in changed.Where(role => requested.Contains(role.Id)))
        {
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        }

        var after = roles.Where(role => requested.Contains(role.Id)).Select(role => role.Name)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        audit.Add(new AuditRecord(
            "admin.user.app-roles-updated", "identity", currentUser.UserId, user.Id, user.Email,
            Before: new { app = code, roles = before }, After: new { app = code, roles = after }));
        await db.SaveChangesAsync(cancellationToken);
        return new AppAccessChanged(requested.ToList());
    }

    private async Task<List<AppRole>> RolesOfAsync(string code, CancellationToken cancellationToken)
    {
        var prefix = code + ".";
        return await db.Roles.AsNoTracking().Include(r => r.RolePermissions).ThenInclude(x => x.Permission)
            .Where(r => !r.IsSystemRole && r.RolePermissions.Any()
                && r.RolePermissions.All(x => x.Permission.Code.StartsWith(prefix)))
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);
    }
}
