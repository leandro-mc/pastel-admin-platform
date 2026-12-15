using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pastel.Modules.Agora.Common;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Features.Interaction;
using Pastel.Modules.Agora.Persistence;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Agora.Features.Editorial;

internal sealed record EditorialListQuery(string? Status, string? Q, int? Page, int? PageSize);

internal sealed record CorrectionRequest(string? Text);

/// <summary>Cuerpo de <c>PUT /articles/{id}/placement</c>: el tema y la serie de una pieza archivada. <c>Version</c> es obligatoria.</summary>
internal sealed record PlacementInput(Guid? CategoryId, Guid? SeriesId, int? SeriesOrder, long? Version);

/// <summary>
/// Piezas del panel editorial (<c>agora.content.manage</c>): crear, editar, publicar, despublicar, archivar y corregir; eliminar es
/// aparte y exige <c>agora.content.delete</c> (<see cref="DeleteAsync"/>). Publicar exige
/// al menos 2 fuentes, tipo y resumen (AG-EDI-01). Si el contenido sustantivo cambia, la versión sube y el sello lo refleja; quien
/// edita contenido sustantivo queda como colaborador y por eso no puede verificar la pieza.
/// </summary>
internal static class ArticleEditorialEndpoints
{
    public const int MinSourcesToPublish = 2;
    public const int MaxSeriesOrder = 9999;
    public const int MinCorrectionLength = 10;
    public const int MaxCorrectionLength = 600;

    public static void Map(IEndpointRouteBuilder editorial)
    {
        EditorialSupport.Manage(editorial.MapGet("/articles", ListAsync));
        EditorialSupport.Manage(editorial.MapGet("/articles/{id:guid}", GetAsync));
        EditorialSupport.Manage(editorial.MapPost("/articles", CreateAsync));
        EditorialSupport.Manage(editorial.MapPut("/articles/{id:guid}", UpdateAsync));
        EditorialSupport.Manage(editorial.MapPut("/articles/{id:guid}/placement", PlaceArchivedAsync));
        EditorialSupport.Manage(editorial.MapPost("/articles/{id:guid}/publish", PublishAsync));
        EditorialSupport.Manage(editorial.MapPost("/articles/{id:guid}/unpublish", UnpublishAsync));
        EditorialSupport.Manage(editorial.MapPost("/articles/{id:guid}/archive", ArchiveAsync));
        EditorialSupport.Manage(editorial.MapPost("/articles/{id:guid}/corrections", AddCorrectionAsync));
        editorial.MapDelete("/articles/{id:guid}", DeleteAsync).RequirePermission(AgoraPermissions.ContentDelete);
    }

    internal static async Task<IResult> ListAsync(
        [AsParameters] EditorialListQuery query, AgoraDbContext db, IOptions<AgoraOptions> options, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Normalize(query.Page, query.PageSize);
        var articles = db.Articles.AsNoTracking();
        if (Wire.TryParse<ArticleStatus>(query.Status, out var status))
        {
            articles = articles.Where(a => a.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var pattern = LikePattern.Contains(query.Q);
            articles = articles.Where(a => EF.Functions.ILike(a.Title, pattern, LikePattern.EscapeCharacter));
        }

        var total = await articles.CountAsync(cancellationToken);
        var page = await articles.OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id)
            .Skip(paging.Skip).Take(paging.PageSize).ToListAsync(cancellationToken);
        var cards = await ArticleProjection.CardsAsync(db, options.Value, page, cancellationToken);

        var ids = page.Select(a => a.Id).ToList();
        var openReports = await db.ErrorReports.AsNoTracking()
            .Where(r => ids.Contains(r.ArticleId) && r.Status == ErrorReportStatus.Received)
            .GroupBy(r => r.ArticleId)
            .Select(g => new { ArticleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ArticleId, x => x.Count, cancellationToken);

        var items = new List<EditorialListItemDto>(page.Count);
        for (var i = 0; i < page.Count; i++)
        {
            var article = page[i];
            items.Add(new EditorialListItemDto(
                cards[i], Wire.Of(article.Status), article.UpdatedAt, article.DailyPickOrder, openReports.GetValueOrDefault(article.Id)));
        }

        return Results.Json(new PagedResult<EditorialListItemDto>(items, paging.Page, paging.PageSize, total));
    }

    internal static async Task<IResult> GetAsync(
        Guid id, AgoraDbContext db, IOptions<AgoraOptions> options, HttpContext http, CancellationToken cancellationToken)
    {
        var article = await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        return article is null
            ? PastelProblem.From(AgoraErrors.ArticleNotFound, http)
            : Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken));
    }

    internal static async Task<IResult> CreateAsync(
        ArticleInput input,
        AgoraDbContext db,
        ICurrentUser user,
        IClock clock,
        IOptions<AgoraOptions> options,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!InteractionSupport.TryGetUser(user, http, out var userId, out var failure))
        {
            return failure!;
        }

        var validation = await ArticleInputValidator.ValidateAsync(db, input, cancellationToken);
        if (validation.IsFailure)
        {
            return PastelProblem.From(validation.Error, http);
        }

        var valid = validation.Value;
        var now = clock.UtcNow;
        var article = new Article
        {
            Slug = await EditorialSupport.UniqueSlugAsync(db, valid.Title, cancellationToken),
            Title = valid.Title,
            Summary = valid.Summary,
            AuthorUserId = userId,
            AuthorName = user.DisplayName ?? EditorialSupport.UnknownAuthorName,
            CreatedAt = now,
            UpdatedAt = now,
        };
        EditorialSupport.ApplyContent(article, valid);
        db.Articles.Add(article);
        db.ArticleContributors.Add(new ArticleContributor { ArticleId = article.Id, UserId = userId });
        await EditorialSupport.ReplaceRelatedAsync(db, article.Id, valid, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken), statusCode: StatusCodes.Status201Created);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id,
        ArticleInput input,
        AgoraDbContext db,
        ICurrentUser user,
        IClock clock,
        IOptions<AgoraOptions> options,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!InteractionSupport.TryGetUser(user, http, out var userId, out var failure))
        {
            return failure!;
        }

        var article = await db.Articles.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status == ArticleStatus.Archived)
        {
            return PastelProblem.From(AgoraErrors.ArticleInvalidState, http);
        }

        if (input.Version is not { } version)
        {
            var errors = new FieldErrors().Add("version", "Falta la versión de la pieza. Recargue la página e intente de nuevo.");
            return PastelProblem.From(errors.ToError("agora.article.invalid"), http);
        }

        var validation = await ArticleInputValidator.ValidateAsync(db, input, cancellationToken);
        if (validation.IsFailure)
        {
            return PastelProblem.From(validation.Error, http);
        }

        var valid = validation.Value;
        var oldSources = await db.Sources.AsNoTracking()
            .Where(s => s.ArticleId == id).OrderBy(s => s.Position).ToListAsync(cancellationToken);
        var oldFacts = await db.ArticleFacts.AsNoTracking()
            .Where(f => f.ArticleId == id).OrderBy(f => f.Position).ToListAsync(cancellationToken);
        var before = new SubstantiveContent(
            article.Title, article.Summary, article.ContentType, article.KnownText, article.UnknownText, article.WhyItMatters, article.Body,
            oldSources.Select(s => new SourceContent(s.Title, s.Url, s.Kind, s.Author, s.PublishedOn, s.ContextNote)).ToList(),
            oldFacts.Select(f => new FactContent(f.Label, f.Text)).ToList());
        var substantive = before.Fingerprint() != valid.Substantive().Fingerprint();

        EditorialSupport.ApplyContent(article, valid);
        article.UpdatedAt = clock.UtcNow;
        if (substantive)
        {
            article.SubstantiveVersion++;
            if (!await db.ArticleContributors.AnyAsync(c => c.ArticleId == id && c.UserId == userId, cancellationToken))
            {
                db.ArticleContributors.Add(new ArticleContributor { ArticleId = id, UserId = userId });
            }
        }

        await EditorialSupport.ReplaceRelatedAsync(db, id, valid, cancellationToken);
        EditorialSupport.ExpectVersion(db, article, version);
        if (await EditorialSupport.TrySaveAsync(db, cancellationToken) is { } conflict)
        {
            return PastelProblem.From(conflict, http);
        }

        return Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken));
    }

    /// <summary>
    /// Cambia solo el tema y la serie de una pieza <b>archivada</b>, que por lo demás no se edita. Sirve para liberar un tema o una serie
    /// que ya no se usa (solo se eliminan vacíos). No toca el contenido sustantivo: el sello y las verificaciones siguen igual.
    /// </summary>
    internal static async Task<IResult> PlaceArchivedAsync(
        Guid id,
        PlacementInput input,
        AgoraDbContext db,
        IClock clock,
        IOptions<AgoraOptions> options,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var article = await db.Articles.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status != ArticleStatus.Archived)
        {
            return PastelProblem.From(AgoraErrors.ArticleInvalidState, http);
        }

        var errors = new FieldErrors();
        if (input.Version is null)
        {
            errors.Add("version", "Falta la versión de la pieza. Recargue la página e intente de nuevo.");
        }

        var seriesId = await ArticleInputValidator.CheckPlacementAsync(db, input.CategoryId, input.SeriesId, errors, cancellationToken);
        if (seriesId is not null && input.SeriesOrder is < 1 or > MaxSeriesOrder)
        {
            errors.Add("seriesOrder", $"El número dentro de la serie va de 1 a {MaxSeriesOrder}.");
        }

        if (errors.Any)
        {
            return PastelProblem.From(errors.ToError("agora.article.invalid"), http);
        }

        article.CategoryId = input.CategoryId!.Value;
        article.SeriesId = seriesId;
        article.SeriesOrder = seriesId is null ? null : input.SeriesOrder;
        article.UpdatedAt = clock.UtcNow;
        EditorialSupport.ExpectVersion(db, article, input.Version!.Value);
        if (await EditorialSupport.TrySaveAsync(db, cancellationToken) is { } conflict)
        {
            return PastelProblem.From(conflict, http);
        }

        return Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken));
    }

    internal static async Task<IResult> PublishAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IClock clock, IAuditTrail audit, IOptions<AgoraOptions> options, HttpContext http, CancellationToken cancellationToken)
    {
        var article = await db.Articles.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status != ArticleStatus.Published)
        {
            var sourceCount = await db.Sources.CountAsync(s => s.ArticleId == id, cancellationToken);
            var errors = new FieldErrors();
            if (sourceCount < MinSourcesToPublish)
            {
                errors.Add("sources", $"Agregue al menos {MinSourcesToPublish} fuentes para publicar.");
            }

            if (string.IsNullOrWhiteSpace(article.Body))
            {
                errors.Add("body", "Escriba el cuerpo de la pieza para publicar.");
            }

            if (errors.Any)
            {
                return PastelProblem.From(errors.ToError("agora.article.not_ready", "La pieza todavía no está lista para publicar."), http);
            }

            var now = clock.UtcNow;
            article.Status = ArticleStatus.Published;
            article.PublishedAt ??= now;
            article.UpdatedAt = now;
            if (await EditorialSupport.TrySaveAsync(db, cancellationToken) is { } conflict)
            {
                return PastelProblem.From(conflict, http);
            }

            await EditorialSupport.AuditAsync(audit, user, "agora.article.published", article.Slug, new { article.Title }, cancellationToken);
        }

        return Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken));
    }

    internal static async Task<IResult> UnpublishAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IClock clock, IAuditTrail audit, IOptions<AgoraOptions> options, HttpContext http, CancellationToken cancellationToken)
    {
        var article = await db.Articles.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status != ArticleStatus.Draft)
        {
            article.Status = ArticleStatus.Draft;
            article.DailyPickOrder = null;
            article.UpdatedAt = clock.UtcNow;
            if (await EditorialSupport.TrySaveAsync(db, cancellationToken) is { } conflict)
            {
                return PastelProblem.From(conflict, http);
            }

            await EditorialSupport.AuditAsync(audit, user, "agora.article.unpublished", article.Slug, new { article.Title }, cancellationToken);
        }

        return Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken));
    }

    internal static async Task<IResult> ArchiveAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IClock clock, IAuditTrail audit, IOptions<AgoraOptions> options, HttpContext http, CancellationToken cancellationToken)
    {
        var article = await db.Articles.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status != ArticleStatus.Archived)
        {
            article.Status = ArticleStatus.Archived;
            article.DailyPickOrder = null;
            article.UpdatedAt = clock.UtcNow;
            if (await EditorialSupport.TrySaveAsync(db, cancellationToken) is { } conflict)
            {
                return PastelProblem.From(conflict, http);
            }

            await EditorialSupport.AuditAsync(audit, user, "agora.article.archived", article.Slug, new { article.Title }, cancellationToken);
        }

        return Results.Json(await EditorialSupport.ToDtoAsync(db, options, article, cancellationToken));
    }

    /// <summary>
    /// Elimina para siempre una pieza que <b>no está publicada</b> (borrador o archivada). Una publicada se despublica o archiva antes,
    /// así que nada visible desaparece de golpe. La base borra en cascada, dentro del esquema <c>agora</c>, todo lo que cuelga de la
    /// pieza (fuentes, datos clave, etiquetas, video, correcciones, verificaciones, guardados, lecturas, reacciones y avisos de
    /// error), sin dejar huérfanos; los temas, series y etiquetas se conservan. El borrado lleva la condición de estado dentro de la
    /// misma instrucción, así que una publicación concurrente no se lleva por delante una pieza que ya salió a la luz.
    /// </summary>
    internal static async Task<IResult> DeleteAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IAuditTrail audit, HttpContext http, CancellationToken cancellationToken)
    {
        var article = await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status == ArticleStatus.Published)
        {
            return PastelProblem.From(AgoraErrors.ArticleDeletePublished, http);
        }

        // Lo que se pierde, para el registro de auditoría (la pieza ya no existirá para consultarlo).
        var related = new
        {
            sources = await db.Sources.CountAsync(x => x.ArticleId == id, cancellationToken),
            corrections = await db.Corrections.CountAsync(x => x.ArticleId == id, cancellationToken),
            verifications = await db.Verifications.CountAsync(x => x.ArticleId == id, cancellationToken),
            savedBy = await db.SavedArticles.CountAsync(x => x.ArticleId == id, cancellationToken),
            reactions = await db.Reactions.CountAsync(x => x.ArticleId == id, cancellationToken),
            errorReports = await db.ErrorReports.CountAsync(x => x.ArticleId == id, cancellationToken),
        };

        var deleted = await db.Articles
            .Where(a => a.Id == id && a.Status != ArticleStatus.Published)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            // Otra persona la publicó o la eliminó entre la lectura y el borrado.
            var stillThere = await db.Articles.AsNoTracking().AnyAsync(a => a.Id == id, cancellationToken);
            return PastelProblem.From(stillThere ? AgoraErrors.ArticleDeletePublished : AgoraErrors.ArticleNotFound, http);
        }

        await audit.WriteAsync(
            new AuditRecord(
                "agora.article.deleted",
                AgoraPermissions.Code,
                user.UserId,
                null,
                article.Slug,
                Before: new { article.Id, article.Title, Status = Wire.Of(article.Status), article.CreatedAt, article.PublishedAt, related }),
            cancellationToken);
        return Results.NoContent();
    }

    internal static async Task<IResult> AddCorrectionAsync(
        Guid id, CorrectionRequest request, AgoraDbContext db, ICurrentUser user, IClock clock, IAuditTrail audit, HttpContext http, CancellationToken cancellationToken)
    {
        if (!InteractionSupport.TryGetUser(user, http, out var userId, out var failure))
        {
            return failure!;
        }

        var article = await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (article is null)
        {
            return PastelProblem.From(AgoraErrors.ArticleNotFound, http);
        }

        if (article.Status != ArticleStatus.Published)
        {
            return PastelProblem.From(AgoraErrors.ArticleInvalidState, http);
        }

        var text = (request.Text ?? string.Empty).Trim();
        if (text.Length < MinCorrectionLength || text.Length > MaxCorrectionLength)
        {
            var errors = new FieldErrors().Add("text", $"Explique la corrección en {MinCorrectionLength} a {MaxCorrectionLength} caracteres.");
            return PastelProblem.From(errors.ToError("agora.correction.invalid"), http);
        }

        var correction = new Correction { ArticleId = id, CorrectedAt = clock.UtcNow, Text = text, CreatedByUserId = userId };
        db.Corrections.Add(correction);
        await db.SaveChangesAsync(cancellationToken);
        await EditorialSupport.AuditAsync(audit, user, "agora.article.corrected", article.Slug, new { text }, cancellationToken);
        return Results.Json(new CorrectionDto(correction.Id, correction.CorrectedAt, correction.Text), statusCode: StatusCodes.Status201Created);
    }
}
