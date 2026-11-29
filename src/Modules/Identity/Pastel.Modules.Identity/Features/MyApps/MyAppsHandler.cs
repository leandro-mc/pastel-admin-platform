using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.MyApps;

internal sealed record MyAppView(string Code, string Name, bool Active);

/// <summary>
/// Aplicaciones que la persona de la sesión puede activar por su cuenta (las que sugieren un rol <c>SelfService</c>).
/// Solo actúa sobre la propia cuenta y solo concede ese rol, y únicamente mientras no se le hayan agregado permisos.
/// </summary>
internal sealed class MyAppsHandler(IdentityDbContext db, SelfServiceApps selfService, IAuditTrail audit, ICurrentUser currentUser)
{

    public async Task<IReadOnlyList<MyAppView>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var apps = await selfService.AvailableAsync(cancellationToken);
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

        var app = (await selfService.AvailableAsync(cancellationToken)).FirstOrDefault(a => a.Module.Code == code);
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
            if (!app.CanBeGranted)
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
}
