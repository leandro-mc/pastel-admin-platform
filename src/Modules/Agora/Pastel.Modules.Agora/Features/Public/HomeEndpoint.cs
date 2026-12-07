using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pastel.Modules.Agora.Common;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Pastel.Platform.Security;

namespace Pastel.Modules.Agora.Features.Public;

/// <summary>
/// <c>GET /api/agora/home</c>: lo fijo del inicio. «Hoy en 5 minutos» son las piezas que eligió el equipo editorial (hasta 5), más series,
/// temas y actualidad. Las publicaciones del flujo llegan aparte y por tandas (<see cref="FeedEndpoint"/>), sin ranking algorítmico.
/// </summary>
internal static class HomeEndpoint
{
    public const int MaxDailyPicks = 5;
    private const int NewsLimit = 5;

    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/home", HandleAsync).AllowAnonymousExplicit().RequireRateLimiting(AgoraRateLimits.Public);

    private static async Task<IResult> HandleAsync(AgoraDbContext db, IOptions<AgoraOptions> options, CancellationToken cancellationToken)
    {
        var picks = await db.Articles.AsNoTracking()
            .Where(a => a.Status == ArticleStatus.Published && a.DailyPickOrder != null)
            .OrderBy(a => a.DailyPickOrder)
            .Take(MaxDailyPicks)
            .ToListAsync(cancellationToken);
        var pickCards = await ArticleProjection.CardsAsync(db, options.Value, picks, cancellationToken);
        var news = await db.NewsLinks.AsNoTracking()
            .OrderByDescending(n => n.IsFeatured)
            .ThenByDescending(n => n.PublishedOn)
            .ThenByDescending(n => n.CreatedAt)
            .Take(NewsLimit)
            .ToListAsync(cancellationToken);

        var home = new HomeDto(
            pickCards,
            picks.Sum(a => a.ReadingMinutes),
            await ArticleProjection.SeriesAsync(db, cancellationToken),
            await ArticleProjection.CategoriesAsync(db, cancellationToken),
            news.Select(n => ArticleProjection.ToDto(n)).ToList());
        return Results.Json(home);
    }
}
