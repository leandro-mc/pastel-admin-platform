using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Brisa.Domain;
using Pastel.Modules.Brisa.Persistence;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Brisa.Common;

/// <summary>La persona de la petición, con su zona horaria y su «hoy» (nunca el de la zona del servidor).</summary>
internal sealed record Person(Guid UserId, string TimeZoneId, TimeZoneInfo Zone, DateOnly Today);

/// <summary>
/// Resuelve quién hace la petición y cuál es su «hoy». La zona es la de «Mi cuenta» (<see cref="ICurrentUser.TimeZoneId"/>); una sola
/// lectura de ajustes por petición, y solo si hace falta.
/// </summary>
internal sealed class PersonContext(BrisaDbContext db, ICurrentUser currentUser, IClock clock)
{
    private Person? _cached;

    public async Task<Result<Person>> GetAsync(CancellationToken cancellationToken)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        if (currentUser.UserId is not { } userId)
        {
            return PlatformErrors.Unauthorized;
        }

        var account = currentUser.TimeZoneId;
        string? legacy = null;
        if (!TaskRules.TryResolveZone(account, out _))
        {
            // Sin zona válida en «Mi cuenta», se respeta la que la persona eligió antes en Brisa (ya no se escribe).
            legacy = await db.Settings.AsNoTracking()
                .Where(s => s.UserId == userId)
                .Select(s => s.TimeZoneId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var (zoneId, zone) = ResolveZone(account, legacy);
        _cached = new Person(userId, zoneId, zone, TaskRules.LocalDate(clock.UtcNow, zone));
        return _cached;
    }

    /// <summary>
    /// Cadena de respaldo, sin fallar nunca: la zona de «Mi cuenta» si es válida; si no, la que la persona guardó antes en Brisa;
    /// si no, la de Costa Rica; en último caso UTC.
    /// </summary>
    public static (string Id, TimeZoneInfo Zone) ResolveZone(string? account, string? legacy)
    {
        if (TaskRules.TryResolveZone(account, out var own))
        {
            return (account!, own);
        }

        if (TaskRules.TryResolveZone(legacy, out var previous))
        {
            return (legacy!, previous);
        }

        if (TaskRules.TryResolveZone(TaskRules.DefaultTimeZoneId, out var fallback))
        {
            return (TaskRules.DefaultTimeZoneId, fallback);
        }

        return ("UTC", TimeZoneInfo.Utc);
    }
}
