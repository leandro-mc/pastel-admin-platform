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

namespace Pastel.Modules.Agora.Features.Public;

/// <summary>Filtros de <c>GET /api/agora/feed</c> (los mismos de <c>/articles</c>), el cursor que devolvió la página anterior y el tamaño.</summary>
internal sealed record FeedQuery(string? Category, string? Series, string? Tag, string? Q, string? Cursor, int? Limit);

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
/// </summary>
internal static class FeedEndpoint
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 30;

    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/feed", HandleAsync).AllowAnonymousExplicit().RequireRateLimiting(AgoraRateLimits.Public);

    private static async Task<IResult> HandleAsync(
        [AsParameters] FeedQuery query, AgoraDbContext db, IOptions<AgoraOptions> options, HttpContext http, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(query.Limit ?? DefaultLimit, 1, MaxLimit);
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
