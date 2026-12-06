using System.Collections.Concurrent;
using Pastel.Platform.Observability;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Security;

/// <summary>
/// Límite de solicitudes de recuperación por correo (además del límite por IP de Platform): evita usar la función para llenar de
/// correos la bandeja de otra persona. Las claves son HMAC opacos; se pide a lo sumo <see cref="MaxPerWindow"/> veces por hora y,
/// si se excede, la respuesta es la misma pero no se envía nada.
/// </summary>
internal sealed class PasswordResetRequestLimiter(LogHasher logHasher, IClock clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private const int MaxPerWindow = 3;
    private const int MaxTracked = 10_000;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public bool TryAcquire(string normalizedEmail)
    {
        var now = clock.UtcNow;
        if (_entries.Count >= MaxTracked)
        {
            foreach (var pair in _entries)
            {
                if (now - pair.Value.StartedAt >= Window)
                {
                    _entries.TryRemove(pair.Key, out _);
                }
            }
        }

        var key = logHasher.Hash(normalizedEmail);
        var entry = _entries.GetOrAdd(key, _ => new Entry(now));
        lock (entry)
        {
            if (now < entry.StartedAt || now - entry.StartedAt >= Window)
            {
                entry.StartedAt = now;
                entry.Count = 0;
            }

            entry.Count++;
            return entry.Count <= MaxPerWindow;
        }
    }

    private sealed class Entry(DateTimeOffset startedAt)
    {
        public DateTimeOffset StartedAt = startedAt;
        public int Count;
    }
}
