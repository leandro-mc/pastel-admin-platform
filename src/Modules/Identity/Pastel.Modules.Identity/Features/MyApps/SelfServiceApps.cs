using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Platform.Modules;

namespace Pastel.Modules.Identity.Features.MyApps;

/// <summary>Una app que la persona activa por su cuenta: el rol que el módulo declara y el guardado en la base.</summary>
internal sealed record SelfServiceApp(IPastelModule Module, SuggestedRole Suggested, AppRole Role)
{
    /// <summary>Solo se concede mientras nadie haya ampliado el rol más allá de lo que el módulo declaró.</summary>
    public bool CanBeGranted => Role.RolePermissions.All(link => Suggested.PermissionCodes.Contains(link.Permission.Code));
}

/// <summary>
/// Qué ofrece cada módulo habilitado sin que nadie lo asigne. Lo usan «Mi cuenta», el registro y sus opciones, para que
/// las tres rutas apliquen la misma regla.
/// </summary>
internal sealed class SelfServiceApps(IdentityDbContext db, ModuleCatalog catalog)
{
    public async Task<IReadOnlyList<SelfServiceApp>> AvailableAsync(CancellationToken cancellationToken)
    {
        var declared = catalog.Modules
            .SelectMany(module => module.SuggestedRoles.Where(role => role.SelfService)
                .Select(role => (Module: module, Role: role)))
            .ToList();
        var names = declared.Select(x => x.Role.Name.ToUpperInvariant()).ToArray();
        var enabled = await EnabledCodesAsync(cancellationToken);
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

    /// <summary>Apps habilitadas que toda cuenta tiene (hoy Ágora).</summary>
    public async Task<IReadOnlyList<IPastelModule>> IncludedAsync(CancellationToken cancellationToken)
    {
        var enabled = await EnabledCodesAsync(cancellationToken);
        return catalog.Modules.Where(m => m.EveryAccountPermissions.Count > 0 && enabled.Contains(m.Code)).ToList();
    }

    private Task<List<string>> EnabledCodesAsync(CancellationToken cancellationToken) =>
        db.Modules.AsNoTracking().Where(m => m.IsEnabled).Select(m => m.Code).ToListAsync(cancellationToken);
}
