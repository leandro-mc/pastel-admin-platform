using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace Pastel.Modules.Identity.Security;

/// <summary>
/// Caché corta (30 s) de los agregados del panel y de la postura de seguridad. Guarda solo resultados ya calculados (registros simples,
/// nunca entidades ni secretos) y se vacía entera cuando una acción de seguridad escribe, para que quien administra vea su propio cambio.
/// Es por instancia: con varias réplicas cada una calcula el suyo, sin que eso afecte la corrección.
/// </summary>
internal sealed class SecuritySnapshotCache(IMemoryCache cache)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private CancellationTokenSource _generation = new();

    public async Task<T> GetAsync<T>(string key, Func<Task<T>> factory)
    {
        var generation = Volatile.Read(ref _generation);
        var cached = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Ttl;
            entry.AddExpirationToken(new CancellationChangeToken(generation.Token));
            return await factory();
        });
        return cached!;
    }

    /// <summary>Descarta todo lo guardado. Lo llaman las escrituras de seguridad y las pruebas.</summary>
    public void Invalidate()
    {
        var previous = Interlocked.Exchange(ref _generation, new CancellationTokenSource());
        previous.Cancel();
        previous.Dispose();
    }
}
