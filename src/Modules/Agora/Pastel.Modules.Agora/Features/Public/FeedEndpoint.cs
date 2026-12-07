using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pastel.Modules.Agora.Common;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Agora.Features.Public;

/// <summary>Filtros de <c>GET /api/agora/feed</c> (los mismos de <c>/articles</c>), el cursor que devolvió la página anterior y el tamaño.</summary>
internal sealed record FeedQuery(
    string? Category, string? Series, string? Tag, string? Q, string? Cursor, int? Limit, string? Order, uint? Seed, string? Topics);

/// <summary>
/// Una tanda del flujo. <c>NextCursor</c> pide la siguiente (<c>null</c>: no hay más). <c>TotalCount</c> solo viene en la primera tanda:
/// contar en cada una sería trabajo repetido para la base.
/// </summary>
internal sealed record FeedPageDto(IReadOnlyList<ArticleCardDto> Items, string? NextCursor, int? TotalCount);

/// <summary>
/// <c>GET /api/agora/feed</c>: el flujo de Inicio y Explorar por tandas, con <b>paginación por cursor</b> (keyset). Cada tanda continúa
/// exactamente donde terminó la anterior según el orden (fecha de publicación e identificador; en una serie, su número), así que no se
/// repiten ni se saltan piezas aunque se publiquen otras mientras se lee, y la base no recorre ni cuenta lo ya enviado (a diferencia de
/// <c>OFFSET</c>). Solo publicadas.
/// <para>
/// Con <c>order=mixed</c> y sin filtros (el inicio), el orden es el de <see cref="FeedRanking"/>: lo nuevo primero pero mezclado, sin
/// repetir arriba lo que la persona ya leyó. La semilla la elige el navegador al cargar la página; el cursor guarda semilla, instante y
/// posición, así que las tandas siguientes no cambian aunque se publique o se lea algo mientras tanto.
/// </para>
/// </summary>
internal static class FeedEndpoint
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 30;

    /// <summary>Piezas que se ordenan en el inicio mezclado (las más recientes). Lo anterior se encuentra en Explorar.</summary>
    public const int MaxCandidates = 2000;

    private const int MaxTopics = 20;

    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/feed", HandleAsync).AllowAnonymousExplicit().RequireRateLimiting(AgoraRateLimits.Public);

    private static async Task<IResult> HandleAsync(
        [AsParameters] FeedQuery query, AgoraDbContext db, IOptions<AgoraOptions> options, ICurrentUser user, IClock clock, HttpContext http,
        CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(query.Limit ?? DefaultLimit, 1, MaxLimit);
        var filtered = !string.IsNullOrWhiteSpace(query.Category) || !string.IsNullOrWhiteSpace(query.Series)
            || !string.IsNullOrWhiteSpace(query.Tag) || !string.IsNullOrWhiteSpace(query.Q);
        if (string.Equals(query.Order, "mixed", StringComparison.Ordinal) && !filtered)
        {
            return await MixedAsync(query, limit, db, options.Value, user, clock, http, cancellationToken);
        }

        var bySeries = !string.IsNullOrWhiteSpace(query.Series);
        FeedCursor? cursor = null;
        if (!string.IsNullOrEmpty(query.Cursor) && !FeedCursor.TryParse(query.Cursor, out cursor))
        {
            return PastelProblem.From(new FieldErrors().Add("cursor", "El cursor no es válido. Vuelva a cargar el flujo desde el inicio.").ToError("agora.feed.invalid"), http);
        }

        var articles = ArticlesEndpoints.Filter(db, query.Category, query.Series, query.Tag, query.Q);
        int? total = cursor is null ? await articles.CountAsync(cancellationToken) : null;

        IQueryable<Article> page;
        if (bySeries)
        {
            // En una serie: por su número (las piezas sin número al final), luego por fecha y por identificador.
            if (cursor is { } after)
            {
                var (order, at, id) = (after.Order, after.PublishedAt, after.Id);
                articles = articles.Where(a =>
                    (a.SeriesOrder ?? int.MaxValue) > order
                    || ((a.SeriesOrder ?? int.MaxValue) == order
                        && (a.PublishedAt > at || (a.PublishedAt == at && a.Id.CompareTo(id) > 0))));
            }

            page = articles.OrderBy(a => a.SeriesOrder ?? int.MaxValue).ThenBy(a => a.PublishedAt).ThenBy(a => a.Id);
        }
        else
        {
            // Lo más nuevo primero; el identificador desempata piezas publicadas en el mismo instante (una importación, por ejemplo).
            if (cursor is { } after)
            {
                var (at, id) = (after.PublishedAt, after.Id);
                articles = articles.Where(a => a.PublishedAt < at || (a.PublishedAt == at && a.Id.CompareTo(id) < 0));
            }

            page = articles.OrderByDescending(a => a.PublishedAt).ThenByDescending(a => a.Id);
        }

        // Se pide una de más para saber si hay otra tanda sin contar.
        var rows = await page.Take(limit + 1).ToListAsync(cancellationToken);
        var more = rows.Count > limit;
        if (more)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var cards = await ArticleProjection.CardsAsync(db, options.Value, rows, cancellationToken);
        var next = more ? FeedCursor.After(rows[^1]).ToString() : null;
        return Results.Json(new FeedPageDto(cards, next, total));
    }

    /// <summary>
    /// Inicio mezclado. Se leen solo los datos de orden de las piezas (no su texto), se ordenan en memoria y se cargan las tarjetas de
    /// la tanda pedida. Con sesión, lo que la persona leyó, guardó o marcó baja al final; sin sesión, nada se guarda ni se envía.
    /// </summary>
    private static async Task<IResult> MixedAsync(
        FeedQuery query, int limit, AgoraDbContext db, AgoraOptions options, ICurrentUser user, IClock clock, HttpContext http,
        CancellationToken cancellationToken)
    {
        MixedCursor position;
        if (string.IsNullOrEmpty(query.Cursor))
        {
            position = new MixedCursor(query.Seed ?? (uint)Random.Shared.Next(), TrimToMicroseconds(clock.UtcNow), 0);
        }
        else if (!MixedCursor.TryParse(query.Cursor, out var parsed))
        {
            return PastelProblem.From(new FieldErrors().Add("cursor", "El cursor no es válido. Vuelva a cargar el flujo desde el inicio.").ToError("agora.feed.invalid"), http);
        }
        else
        {
            position = parsed!;
        }

        var asOf = position.AsOf;
        var candidates = await ArticlesEndpoints.Published(db)
            .Where(a => a.PublishedAt != null && a.PublishedAt <= asOf)
            .OrderByDescending(a => a.PublishedAt)
            .ThenByDescending(a => a.Id)
            .Take(MaxCandidates)
            .Select(a => new FeedCandidate(a.Id, a.PublishedAt!.Value, a.CategoryId, a.SeriesId, a.SeriesOrder))
            .ToListAsync(cancellationToken);

        var seen = new Dictionary<Guid, DateTimeOffset>();
        var followed = new HashSet<Guid>();
        if (user.UserId is { } userId)
        {
            var since = asOf - FeedRanking.SeenWindow;
            var marks = await db.ArticleViews.AsNoTracking()
                .Where(v => v.UserId == userId && v.SeenAt >= since && v.SeenAt <= asOf)
                .Select(v => new { v.ArticleId, At = v.SeenAt })
                .Concat(db.SavedArticles.AsNoTracking()
                    .Where(s => s.UserId == userId && s.SavedAt >= since && s.SavedAt <= asOf)
                    .Select(s => new { s.ArticleId, At = s.SavedAt }))
                .Concat(db.Reactions.AsNoTracking()
                    .Where(r => r.UserId == userId && r.CreatedAt >= since && r.CreatedAt <= asOf)
                    .Select(r => new { r.ArticleId, At = r.CreatedAt }))
                .ToListAsync(cancellationToken);
            foreach (var mark in marks)
            {
                seen[mark.ArticleId] = seen.TryGetValue(mark.ArticleId, out var at) && at > mark.At ? at : mark.At;
            }

            followed = (await db.FollowedCategories.AsNoTracking()
                .Where(f => f.UserId == userId)
                .Select(f => f.CategoryId)
                .ToListAsync(cancellationToken)).ToHashSet();
        }
        else if (!string.IsNullOrWhiteSpace(query.Topics))
        {
            // Temas seguidos en este navegador (sin sesión): solo slugs públicos, acotados.
            var slugs = query.Topics.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length <= 80)
                .Distinct(StringComparer.Ordinal)
                .Take(MaxTopics)
                .ToList();
            followed = (await db.Categories.AsNoTracking()
                .Where(c => slugs.Contains(c.Slug))
                .Select(c => c.Id)
                .ToListAsync(cancellationToken)).ToHashSet();
        }

        var ordered = FeedRanking.Order(candidates, position.Seed, asOf, seen, followed);
        var pageIds = ordered.Skip(position.Offset).Take(limit).ToList();
        var rows = await db.Articles.AsNoTracking().Where(a => pageIds.Contains(a.Id)).ToListAsync(cancellationToken);
        var byId = rows.ToDictionary(a => a.Id);
        var page = pageIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();

        var cards = await ArticleProjection.CardsAsync(db, options, page, cancellationToken);
        var nextOffset = position.Offset + pageIds.Count;
        var next = nextOffset < ordered.Count ? (position with { Offset = nextOffset }).ToString() : null;
        return Results.Json(new FeedPageDto(cards, next, position.Offset == 0 ? ordered.Count : null));
    }

    /// <summary>PostgreSQL guarda microsegundos: el instante del cursor se recorta igual para que vuelva idéntico.</summary>
    private static DateTimeOffset TrimToMicroseconds(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);
}

/// <summary>Posición en el inicio mezclado: semilla, instante del orden y cuántas piezas ya se enviaron. Opaca y validada.</summary>
internal sealed record MixedCursor(uint Seed, DateTimeOffset AsOf, int Offset)
{
    private const string Prefix = "m";

    public override string ToString() =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{Prefix}.{Seed}.{AsOf.UtcTicks}.{Offset}")));

    public static bool TryParse(string text, out MixedCursor? cursor)
    {
        cursor = null;
        if (text.Length > 120)
        {
            return false;
        }

        string raw;
        try
        {
            raw = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(text));
        }
        catch (FormatException)
        {
            return false;
        }

        var parts = raw.Split('.');
        if (parts.Length != 4
            || parts[0] != Prefix
            || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seed)
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
            || offset > FeedEndpoint.MaxCandidates)
        {
            return false;
        }

        cursor = new MixedCursor(seed, new DateTimeOffset(ticks, TimeSpan.Zero), offset);
        return true;
    }
}

/// <summary>
/// Posición en el flujo: la clave de orden de la última pieza enviada. Viaja opaca (base64url) y se valida al leerla; no da acceso a
/// nada: solo dice desde dónde seguir entre las piezas ya públicas.
/// </summary>
internal sealed record FeedCursor(DateTimeOffset PublishedAt, int Order, Guid Id)
{
    public static FeedCursor After(Article article) =>
        new(article.PublishedAt ?? DateTimeOffset.MinValue, article.SeriesOrder ?? int.MaxValue, article.Id);

    public override string ToString() =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{PublishedAt.UtcTicks}.{Order}.{Id:N}")));

    public static bool TryParse(string text, out FeedCursor? cursor)
    {
        cursor = null;
        if (text.Length > 120)
        {
            return false;
        }

        string raw;
        try
        {
            raw = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(text));
        }
        catch (FormatException)
        {
            return false;
        }

        var parts = raw.Split('.');
        if (parts.Length != 3
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var order)
            || !Guid.TryParseExact(parts[2], "N", out var id))
        {
            return false;
        }

        // PostgreSQL guarda microsegundos y Npgsql exige UTC: el valor vuelve tal cual salió de la base.
        cursor = new FeedCursor(new DateTimeOffset(ticks, TimeSpan.Zero), order, id);
        return true;
    }
}
