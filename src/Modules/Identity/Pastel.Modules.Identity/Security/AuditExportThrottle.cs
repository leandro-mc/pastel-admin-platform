using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Security;

/// <summary>
/// Una exportación de auditoría por persona cada 15 s. La exportación lee hasta 5000 filas y deja un evento de auditoría, así que se frena para que
/// una cuenta comprometida o un script no la use para vaciar la tabla ni para llenarla. Por instancia y en memoria (basta: el tope por consulta es el límite duro).
/// </summary>
internal sealed class AuditExportThrottle(IClock clock)
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(15);

    private const int MaxTracked = 1000;

    private readonly Dictionary<Guid, DateTimeOffset> _last = [];
    private readonly object _gate = new();

    /// <summary>Devuelve <c>null</c> si puede exportar (y lo registra) o los segundos que debe esperar.</summary>
    public int? TryAcquire(Guid userId)
    {
        var now = clock.UtcNow;
        lock (_gate)
        {
            if (_last.TryGetValue(userId, out var previous) && now - previous < MinInterval)
            {
                return (int)Math.Ceiling((MinInterval - (now - previous)).TotalSeconds);
            }

            if (_last.Count >= MaxTracked)
            {
                foreach (var stale in _last.Where(x => now - x.Value >= MinInterval).Select(x => x.Key).ToList())
                {
                    _last.Remove(stale);
                }
            }

            _last[userId] = now;
            return null;
        }
    }
}
