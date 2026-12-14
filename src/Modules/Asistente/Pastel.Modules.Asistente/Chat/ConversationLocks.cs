namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// Un turno por conversación a la vez (en este proceso; el despliegue es de un solo nodo). Dos mensajes o decisiones simultáneos
/// intercalarían filas del historial y podrían ejecutar dos veces lo mismo: el segundo se rechaza con 409.
/// </summary>
internal sealed class ConversationLocks
{
    private readonly HashSet<Guid> _busy = [];

    /// <summary>Intenta tomar la conversación sin esperar; devuelve <see langword="null"/> si ya hay un turno en curso.</summary>
    public IDisposable? TryEnter(Guid conversationId)
    {
        lock (_busy)
        {
            return _busy.Add(conversationId) ? new Release(this, conversationId) : null;
        }
    }

    private sealed class Release(ConversationLocks owner, Guid id) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                lock (owner._busy)
                {
                    owner._busy.Remove(id);
                }
            }
        }
    }
}
