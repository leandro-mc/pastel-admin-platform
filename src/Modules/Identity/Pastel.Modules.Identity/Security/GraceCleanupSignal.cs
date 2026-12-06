namespace Pastel.Modules.Identity.Security;

/// <summary>
/// Avisa al servicio de limpieza de cuándo vence cada copia cifrada de la ventana de gracia, para que consulte la base
/// solo entonces y no por intervalo fijo (una base que duerme cuando no hay uso, como Neon, no se despertaría).
/// Los vencimientos viven en memoria: si el proceso se detiene antes, la limpieza inicial del servicio los recoge.
/// </summary>
internal sealed class GraceCleanupSignal
{
    private readonly object _gate = new();
    private readonly PriorityQueue<DateTimeOffset, DateTimeOffset> _due = new();
    private readonly SemaphoreSlim _wake = new(0);

    /// <summary>Registra un vencimiento y despierta al servicio para que recalcule su espera.</summary>
    public void Schedule(DateTimeOffset dueAt)
    {
        lock (_gate)
        {
            _due.Enqueue(dueAt, dueAt);
        }

        _wake.Release();
    }

    /// <summary>El vencimiento pendiente más próximo, o <c>null</c> si no hay ninguno.</summary>
    public DateTimeOffset? NextDue
    {
        get
        {
            lock (_gate)
            {
                return _due.TryPeek(out var next, out _) ? next : null;
            }
        }
    }

    /// <summary>Descarta los vencimientos ya cumplidos; devuelve cuántos eran.</summary>
    public int Consume(DateTimeOffset now)
    {
        lock (_gate)
        {
            var consumed = 0;
            while (_due.TryPeek(out var next, out _) && next <= now)
            {
                _due.Dequeue();
                consumed++;
            }

            return consumed;
        }
    }

    /// <summary>Espera un aviso nuevo o el tiempo dado; <c>null</c> espera sin límite. Devuelve <c>true</c> si hubo aviso.</summary>
    public Task<bool> WaitAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
        _wake.WaitAsync(timeout ?? Timeout.InfiniteTimeSpan, cancellationToken);
}
