using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Modules;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.MyApps;

internal sealed record MyAppView(string Code, string Name, bool Active);

/// <summary>
/// Aplicaciones que la persona de la sesión puede activar por su cuenta (las que sugieren un rol <c>SelfService</c>).
/// Solo actúa sobre la propia cuenta y solo concede ese rol, y únicamente mientras no se le hayan agregado permisos.
/// </summary>
internal sealed class MyAppsHandler(IdentityDbContext db, ModuleCatalog catalog, IAuditTrail audit, ICurrentUser currentUser)
{
    private sealed record SelfServiceApp(IPastelModule Module, SuggestedRole Suggested, AppRole Role);

    public async Task<IReadOnlyList<MyAppView>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var apps = await AvailableAsync(cancellationToken);
        var roleIds = apps.Select(app => app.Role.Id).ToArray();
        var held = await db.UserRoles.AsNoTracking()
            .Where(link => link.UserId == userId && roleIds.Contains(link.RoleId))
            .Select(link => link.RoleId)
            .ToListAsync(cancellationToken);
        return apps.Select(app => new MyAppView(app.Module.Code, app.Module.Name, held.Contains(app.Role.Id))).ToList();
    }

    public Task<Result<MyAppView>> SetAsync(string code, bool active, CancellationToken cancellationToken) =>
        TransactionRunner.RunSerializableAsync(db, token => ApplyAsync(code, active, token), cancellationToken);

    private async Task<Result<MyAppView>> ApplyAsync(string code, bool active, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PlatformErrors.Unauthorized;
        }

        var app = (await AvailableAsync(cancellationToken)).FirstOrDefault(a => a.Module.Code == code);
        if (app is null)
        {
            return IdentityErrors.AppNotFound;
        }

        var link = await db.UserRoles.SingleOrDefaultAsync(x => x.UserId == userId && x.RoleId == app.Role.Id, cancellationToken);
        if (active == (link is not null))
        {
            return new MyAppView(app.Module.Code, app.Module.Name, active);
        }

        if (active)
        {
            // Si alguien amplió el rol, activarlo concedería más de lo que el módulo declaró: se rechaza.
            var codes = app.Role.RolePermissions.Select(x => x.Permission.Code);
            if (codes.Any(permission => !app.Suggested.PermissionCodes.Contains(permission)))
            {
                return IdentityErrors.AppActivationUnavailable;
            }

            db.UserRoles.Add(new UserRole { UserId = userId, RoleId = app.Role.Id });
        }
        else
        {
            db.UserRoles.Remove(link!);
        }

        audit.Add(new AuditRecord(
            active ? "auth.app.activated" : "auth.app.deactivated", "identity", userId, userId, null,
            After: new { app = app.Module.Code, role = app.Role.Name }));
        await db.SaveChangesAsync(cancellationToken);
        return new MyAppView(app.Module.Code, app.Module.Name, active);
    }

    private async Task<List<SelfServiceApp>> AvailableAsync(CancellationToken cancellationToken)
    {
        var declared = catalog.Modules
            .SelectMany(module => module.SuggestedRoles.Where(role => role.SelfService)
                .Select(role => (Module: module, Role: role)))
            .ToList();
        var names = declared.Select(x => x.Role.Name.ToUpperInvariant()).ToArray();
        var enabled = await db.Modules.AsNoTracking().Where(m => m.IsEnabled).Select(m => m.Code).ToListAsync(cancellationToken);
        var roles = await db.Roles.AsNoTracking().Include(r => r.RolePermissions).ThenInclude(x => x.Permission)
            .Where(r => names.Contains(r.NormalizedName) && !r.IsSystemRole)
            .ToListAsync(cancellationToken);
        return declared
            .Where(x => enabled.Contains(x.Module.Code))
            .Select(x => (x.Module, x.Role, Stored: roles.FirstOrDefault(r => r.NormalizedName == x.Role.Name.ToUpperInvariant())))
            .Where(x => x.Stored is not null)
            .Select(x => new SelfServiceApp(x.Module, x.Role, x.Stored!))
            .ToList();
    }
}
