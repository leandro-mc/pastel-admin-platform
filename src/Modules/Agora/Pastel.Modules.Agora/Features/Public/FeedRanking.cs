namespace Pastel.Modules.Agora.Features.Public;

/// <summary>Lo mínimo de una pieza publicada para ordenarla en el inicio (sin cargar su texto).</summary>
internal sealed record FeedCandidate(Guid Id, DateTimeOffset PublishedAt, Guid CategoryId, Guid? SeriesId, int? SeriesOrder);

/// <summary>
/// Orden del inicio «mezclado». No es un ranking por popularidad ni por interacción ajena: solo usa la fecha, lo que la persona
/// eligió seguir y lo que ella misma ya leyó o guardó. Es <b>determinista</b> para una misma semilla y un mismo instante
/// (<c>asOf</c>), así que las tandas siguientes continúan el mismo orden; otra semilla (recargar la página) da otro.
/// <list type="number">
/// <item>Primero lo nuevo (publicado en las últimas <see cref="FreshWindow"/>) que no leyó, mezclado; luego lo anterior que no leyó;
/// al final lo que ya leyó o guardó en los últimos <see cref="SeenWindow"/>.</item>
/// <item>Dentro de cada grupo, sorteo ponderado (Efraimidis–Spirakis: clave <c>ln(u) / peso</c>): pesa más lo reciente (el peso cae a la
/// mitad a las <see cref="HalfLifeDays"/> días) y los temas que sigue (× <see cref="FollowedBoost"/>), pero todo puede salir.</item>
/// <item>Variedad: no van seguidas dos piezas del mismo tema ni de la misma serie, si hay otra cerca en el mismo grupo. El orden de
/// las partes de una serie no se fuerza aquí (una serie larga dejaría el inicio siempre igual): cada tarjeta dice qué parte es y la
/// serie completa, en orden, está en Explorar.</item>
/// </list>
/// </summary>
internal static class FeedRanking
{
    public static readonly TimeSpan FreshWindow = TimeSpan.FromHours(72);
    public static readonly TimeSpan SeenWindow = TimeSpan.FromDays(30);
    public const double HalfLifeDays = 14;
    public const double FollowedBoost = 2;

    /// <summary>Cuántas posiciones adelante se busca otra pieza para no repetir tema o serie seguidos (acota el costo: n × 50).</summary>
    private const int VarietyLookahead = 50;

    public static IReadOnlyList<Guid> Order(
        IReadOnlyList<FeedCandidate> candidates,
        uint seed,
        DateTimeOffset asOf,
        IReadOnlyDictionary<Guid, DateTimeOffset> seen,
        IReadOnlySet<Guid> followedCategories)
    {
        var ranked = candidates
            .Select(c => (Candidate: c, Group: GroupOf(c, asOf, seen), Key: KeyOf(c, seed, asOf, followedCategories)))
            .OrderBy(x => x.Group)
            .ThenByDescending(x => x.Key)
            .ThenBy(x => x.Candidate.Id)
            .ToList();

        AddVariety(ranked);
        return ranked.Select(x => x.Candidate.Id).ToList();
    }

    /// <summary>0: nuevo sin leer · 1: anterior sin leer · 2: ya leído o guardado (hace menos de <see cref="SeenWindow"/>).</summary>
    private static int GroupOf(FeedCandidate c, DateTimeOffset asOf, IReadOnlyDictionary<Guid, DateTimeOffset> seen)
    {
        if (seen.TryGetValue(c.Id, out var at) && asOf - at <= SeenWindow)
        {
            return 2;
        }

        return asOf - c.PublishedAt <= FreshWindow ? 0 : 1;
    }

    private static double KeyOf(FeedCandidate c, uint seed, DateTimeOffset asOf, IReadOnlySet<Guid> followed)
    {
        var ageDays = Math.Max(0, (asOf - c.PublishedAt).TotalDays);
        var weight = Math.Pow(0.5, ageDays / HalfLifeDays);
        if (followed.Contains(c.CategoryId))
        {
            weight *= FollowedBoost;
        }

        // ln(u) es negativo: a más peso, más cerca de 0 y más arriba. El piso evita dividir por cero con una pieza muy vieja.
        return Math.Log(UnitRandom(seed, c.Id)) / Math.Max(weight, 1e-6);
    }

    /// <summary>Número en (0, 1) que depende solo de la semilla y de la pieza (SplitMix64): mismo par, mismo número.</summary>
    internal static double UnitRandom(uint seed, Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        var x = BitConverter.ToUInt64(bytes[..8]) ^ (BitConverter.ToUInt64(bytes[8..]) * 0x9E3779B97F4A7C15UL) ^ Mix(seed);
        return ((Mix(x) >> 11) + 0.5) / (1UL << 53);
    }

    private static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static bool Clash(FeedCandidate a, FeedCandidate b) =>
        a.CategoryId == b.CategoryId || (a.SeriesId is not null && a.SeriesId == b.SeriesId);

    private static void AddVariety(List<(FeedCandidate Candidate, int Group, double Key)> ranked)
    {
        for (var i = 1; i < ranked.Count; i++)
        {
            var previous = ranked[i - 1].Candidate;
            if (!Clash(ranked[i].Candidate, previous))
            {
                continue;
            }

            for (var j = i + 1; j < ranked.Count && j <= i + VarietyLookahead && ranked[j].Group == ranked[i].Group; j++)
            {
                if (!Clash(ranked[j].Candidate, previous))
                {
                    var moved = ranked[j];
                    ranked.RemoveAt(j);
                    ranked.Insert(i, moved);
                    break;
                }
            }
        }
    }
}
