using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;

namespace Pastel.Modules.Identity.Security.Posture;

/// <summary>Una cuenta activa con acceso de administración, con lo mínimo para el panel y la postura.</summary>
internal sealed record PrivilegedAccount(
    Guid Id, DateTimeOffset CreatedAt, bool IsOwner, bool IsAdministrator, int DirectGrants, DateTimeOffset? LastActivityAt);

/// <summary>
/// Cuentas «con privilegios»: dueñas, administradoras o con cualquier permiso de Workspace (<c>settings.*</c>, acceso a Workspace o
/// privilegio de propietaria), ya sea por un rol o por una excepción individual concedida. El modo desarrollador no cuenta: es solo visual.
/// La actividad es la última renovación de sesión (no hay «último ingreso»; el historial de sesiones se conserva unos 37 días).
/// </summary>
internal static class PrivilegedAccounts
{
    private static readonly string OwnerNormalized = AppRole.OwnerName.ToUpperInvariant();

    public static IQueryable<AppUser> Query(IdentityDbContext db) =>
        db.Users.Where(u => u.IsActive && (
            u.UserRoles.Any(ur => ur.Role.NormalizedName == OwnerNormalized || ur.Role.NormalizedName == AdministratorRules.NormalizedName)
            || u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp =>
                rp.Permission.Code.StartsWith("settings.")
                || rp.Permission.Code == IdentityPermissions.WorkspaceAccess
                || rp.Permission.Code == IdentityPermissions.OwnerPrivilege))
            || u.PermissionOverrides.Any(o => o.Effect == PermissionEffect.Grant
                && (o.Permission.Code.StartsWith("settings.")
                    || o.Permission.Code == IdentityPermissions.WorkspaceAccess
                    || o.Permission.Code == IdentityPermissions.OwnerPrivilege))));

    /// <summary>Todas las cuentas con privilegios en una sola consulta (son pocas por diseño). La actividad sale de un máximo agrupado.</summary>
    public static Task<List<PrivilegedAccount>> ListAsync(IdentityDbContext db, CancellationToken cancellationToken) =>
        Query(db).AsNoTracking()
            .Select(u => new PrivilegedAccount(
                u.Id,
                u.CreatedAt,
                u.UserRoles.Any(ur => ur.Role.NormalizedName == OwnerNormalized),
                u.UserRoles.Any(ur => ur.Role.NormalizedName == AdministratorRules.NormalizedName),
                u.PermissionOverrides.Count(o => o.Effect == PermissionEffect.Grant
                    && (o.Permission.Code.StartsWith("settings.")
                        || o.Permission.Code == IdentityPermissions.WorkspaceAccess
                        || o.Permission.Code == IdentityPermissions.OwnerPrivilege)),
                db.RefreshTokens.Where(t => t.UserId == u.Id).Max(t => (DateTimeOffset?)t.CreatedAt)))
            .ToListAsync(cancellationToken);
}
