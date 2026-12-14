using System.Collections.Concurrent;

namespace Pastel.Modules.Asistente.Security;

internal enum LimitKind
{
    /// <summary>Mensajes (turnos del chat) por minuto.</summary>
    Message,

    /// <summary>Herramientas «pesadas» (las que gastan la IA de Huella).</summary>
    HeavyCall,

    /// <summary>Llamadas directas al proveedor desde ajustes (probar la clave, listar modelos).</summary>
    ProviderCall,
}

/// <summary>Límites por persona, en memoria y de ventana deslizante de un minuto (mismo estilo que <c>GrantCallLimiter</c> de Agents).</summary>
internal sealed class AssistantLimiter
{
    private readonly ConcurrentDictionary<(Guid Owner, LimitKind Kind), Queue<DateTimeOffset>> _calls = new();

    public bool TryAcquire(Guid ownerId, LimitKind kind, int perMinute, DateTimeOffset now)
    {
        if (_calls.Count > 5000)
        {
            _calls.Clear();
        }

        var queue = _calls.GetOrAdd((ownerId, kind), _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= TimeSpan.FromMinutes(1))
            {
                queue.Dequeue();
            }

            if (queue.Count >= perMinute)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
