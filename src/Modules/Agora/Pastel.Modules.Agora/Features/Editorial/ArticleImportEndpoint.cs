using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Agora.Common;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Features.Interaction;
using Pastel.Modules.Agora.Persistence;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Agora.Features.Editorial;

/// <summary>
/// Cuerpo de <c>POST /api/agora/editorial/import</c>. Cada elemento de <c>Items</c> se lee por separado para que uno mal formado no tumbe al resto.
/// Con <c>Publish</c> las piezas que cumplen lo mínimo para publicar se publican al importar; por defecto todas entran como borrador.
/// </summary>
internal sealed record ImportRequest(JsonElement[]? Items, bool? DryRun, bool? Publish);

/// <summary>
/// Una investigación completa tal como la entrega una IA de investigación. Es la entrada de la pieza más el <c>Topic</c> y la
/// <c>Series</c> por nombre (se crean si no existen), una descripción opcional de cada uno (solo si se crean) y la fecha de publicación.
/// </summary>
internal sealed record ImportItem(
    string? Title,
    string? Summary,
    string? ContentType,
    string? KnownText,
    string? UnknownText,
    string? WhyItMatters,
    string? Body,
    string? Topic,
    string? TopicDescription,
    string? Series,
    string? SeriesDescription,
    int? SeriesOrder,
    string? PeriodLabel,
    string[]? Tags,
    SourceInput[]? Sources,
    VideoInput? Video,
    FactInput[]? Facts,
    string? PublishedAt);

internal sealed record ImportItemResult(
    int Index,
    string Title,
    string Status,
    Guid? ArticleId,
    string? Slug,
    string? Topic,
    bool TopicCreated,
    string? Series,
    bool SeriesCreated,
    int? SeriesOrder,
    DateTimeOffset? PublishedAt,
    bool Published,
    string? DateNote,
    IReadOnlyDictionary<string, string[]>? Errors,
    IReadOnlyList<string> Warnings);

internal sealed record ImportResult(
    bool DryRun,
    int Imported,
    int Invalid,
    int Duplicates,
    int Published,
    IReadOnlyList<string> NewTopics,
    IReadOnlyList<string> NewSeries,
    IReadOnlyList<ImportItemResult> Items);

/// <summary>
/// Importación de investigaciones (<c>agora.content.import</c>, solo administración): cada elemento válido entra como <b>borrador</b>,
/// con su tema y su serie (se crean antes si no existen, por nombre) y, si trae una fecha de publicación válida
/// (<see cref="ImportPublishDate"/>), guardada para cuando se publique; si no, tomará la hora en que se publique. Los inválidos y los
/// repetidos (mismo titular) se informan y se omiten sin afectar al resto. Con <c>DryRun</c> hace todo igual y deshace al final.
/// Con <c>Publish</c> (además exige <c>agora.content.manage</c>) las que cumplen lo mínimo para publicar salen publicadas, con la
/// fecha indicada o la hora de la importación; las demás quedan como borrador y se avisa.
/// </summary>
internal static class ArticleImportEndpoint
{
    public const int MaxItems = 30;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static void Map(IEndpointRouteBuilder editorial) =>
        editorial.MapPost("/import", ImportAsync).RequirePermission(AgoraPermissions.ContentImport);

    private sealed record Context(AgoraDbContext Db, Guid UserId, string AuthorName, DateTimeOffset Now, bool DryRun, bool Publish);

    internal static async Task<IResult> ImportAsync(
        ImportRequest request,
        AgoraDbContext db,
        ICurrentUser user,
        IClock clock,
        IAuditTrail audit,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!InteractionSupport.TryGetUser(user, http, out var userId, out var failure))
        {
            return failure!;
        }

        var elements = request.Items ?? [];
        if (elements.Length is 0 or > MaxItems)
        {
            var message = elements.Length == 0 ? "Incluya al menos una investigación." : $"Importe hasta {MaxItems} investigaciones por vez.";
            return PastelProblem.From(new FieldErrors().Add("items", message).ToError("agora.import.invalid"), http);
        }

        // Publicar es lo que hace el autor con «Publicar»: quien solo importa no lo obtiene por este camino.
        var publish = request.Publish ?? false;
        if (publish && !await user.HasPermissionAsync(AgoraPermissions.ContentManage, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.ImportPublishForbidden, http);
        }

        var context = new Context(db, userId, user.DisplayName ?? EditorialSupport.UnknownAuthorName, clock.UtcNow, request.DryRun ?? false, publish);

        // Todo en una transacción: con DryRun se deshace y el resultado es exactamente el que tendría la importación real.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var items = new List<ImportItemResult>(elements.Length);
        for (var index = 0; index < elements.Length; index++)
        {
            items.Add(await ImportOneAsync(index, elements[index], context, cancellationToken));
        }

        if (context.DryRun)
        {
            await transaction.RollbackAsync(cancellationToken);
        }
        else
        {
            await transaction.CommitAsync(cancellationToken);
            foreach (var item in items.Where(i => i.Status == "created"))
            {
                await EditorialSupport.AuditAsync(
                    audit, user, "agora.article.imported", item.Slug!, new { item.Topic, item.Series, item.PublishedAt, item.Published }, cancellationToken);
                if (item.Published)
                {
                    await EditorialSupport.AuditAsync(audit, user, "agora.article.published", item.Slug!, new { item.Title }, cancellationToken);
                }
            }
        }

        var ok = items.Where(i => i.Status is "created" or "ready").ToList();
        return Results.Json(new ImportResult(
            context.DryRun,
            ok.Count,
            items.Count(i => i.Status == "invalid"),
            items.Count(i => i.Status == "duplicate"),
            ok.Count(i => i.Published),
            ok.Where(i => i.TopicCreated).Select(i => i.Topic!).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            ok.Where(i => i.SeriesCreated).Select(i => i.Series!).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            items));
    }

    private static async Task<ImportItemResult> ImportOneAsync(int index, JsonElement element, Context context, CancellationToken cancellationToken)
    {
        var db = context.Db;
        ImportItem? item;
        try
        {
            item = element.Deserialize<ImportItem>(JsonOptions);
        }
        catch (JsonException exception)
        {
            var where = string.IsNullOrEmpty(exception.Path) || exception.Path == "$" ? "la investigación" : exception.Path;
            return Rejected(index, null, "invalid", new FieldErrors().Add("item", $"Formato incorrecto en {where}: revise que cada campo tenga el tipo esperado."));
        }

        if (item is null)
        {
            return Rejected(index, null, "invalid", new FieldErrors().Add("item", "Cada investigación debe ser un objeto con sus campos."));
        }

        var errors = new FieldErrors();
        var sources = item.Sources ?? [];
        if (sources.Any(source => source is null))
        {
            errors.Add("sources", "Una de las fuentes está vacía.");
            sources = [];
        }

        var input = new ArticleInput(
            item.Title, item.Summary, ImportAliases.ContentType(item.ContentType), item.KnownText, item.UnknownText, item.WhyItMatters,
            item.Body, null, null, null, item.PeriodLabel, item.Tags,
            sources.Select(source => source with { Kind = ImportAliases.SourceKind(source.Kind) }).ToArray(), item.Video, null, item.Facts);
        var valid = ArticleInputValidator.ParseContent(input, errors);

        var topicName = (item.Topic ?? string.Empty).Trim();
        if (topicName.Length is < 2 or > 80)
        {
            errors.Add("topic", "El tema es obligatorio (entre 2 y 80 caracteres).");
        }

        var seriesName = (item.Series ?? string.Empty).Trim();
        if (seriesName.Length > 0 && (seriesName.Length < 2 || seriesName.Length > 100))
        {
            errors.Add("series", "El nombre de la serie debe tener entre 2 y 100 caracteres.");
        }

        if (seriesName.Length > 0 && item.SeriesOrder is < 1 or > ArticleEditorialEndpoints.MaxSeriesOrder)
        {
            errors.Add("seriesOrder", $"El número dentro de la serie va de 1 a {ArticleEditorialEndpoints.MaxSeriesOrder}.");
        }

        var topicDescription = Description(item.TopicDescription, "topicDescription", errors);
        var seriesDescription = Description(item.SeriesDescription, "seriesDescription", errors);
        if (errors.Any)
        {
            return Rejected(index, valid.Title, "invalid", errors);
        }

        var titleKey = valid.Title.ToLowerInvariant();
        if (await db.Articles.AnyAsync(a => a.Title.ToLower() == titleKey, cancellationToken))
        {
            return Rejected(index, valid.Title, "duplicate", new FieldErrors().Add("title", "Ya existe una pieza con ese titular; no se importó de nuevo."));
        }

        var publishedAt = ImportPublishDate.Parse(item.PublishedAt, context.Now, out var dateNote);

        // Con «publicar» solo salen publicadas las que cumplen lo mismo que exige publicar una pieza; las demás quedan como borrador.
        var publishNow = context.Publish && CanPublish(valid);
        publishedAt ??= publishNow ? context.Now : null;

        // Tema y serie: se reutilizan por nombre (sin distinguir tildes ni mayúsculas) y, si no existen, se crean antes de la pieza.
        var topicSlug = Slugs.From(topicName, 80);
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Slug == topicSlug, cancellationToken);
        var topicCreated = category is null;
        if (category is null)
        {
            category = new Category { Slug = topicSlug, Name = topicName, Description = topicDescription };
            db.Categories.Add(category);
        }

        Series? series = null;
        var seriesCreated = false;
        if (seriesName.Length > 0)
        {
            var seriesSlug = Slugs.From(seriesName, 80);
            series = await db.Series.FirstOrDefaultAsync(s => s.Slug == seriesSlug, cancellationToken);
            seriesCreated = series is null;
            if (series is null)
            {
                series = new Series { Slug = seriesSlug, Name = seriesName, Description = seriesDescription };
                db.Series.Add(series);
            }
        }

        if (topicCreated || seriesCreated)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        int? order = null;
        if (series is not null)
        {
            var seriesId = series.Id;
            order = item.SeriesOrder ?? ((await db.Articles.Where(a => a.SeriesId == seriesId).MaxAsync(a => a.SeriesOrder, cancellationToken)) ?? 0) + 1;
        }

        var article = new Article
        {
            Slug = await EditorialSupport.UniqueSlugAsync(db, valid.Title, cancellationToken),
            Title = valid.Title,
            Summary = valid.Summary,
            Status = publishNow ? ArticleStatus.Published : ArticleStatus.Draft,
            PublishedAt = publishedAt,
            AuthorUserId = context.UserId,
            AuthorName = context.AuthorName,
            CreatedAt = context.Now,
            UpdatedAt = context.Now,
        };
        var placed = valid with { CategoryId = category.Id, SeriesId = series?.Id, SeriesOrder = order };
        EditorialSupport.ApplyContent(article, placed);
        db.Articles.Add(article);
        db.ArticleContributors.Add(new ArticleContributor { ArticleId = article.Id, UserId = context.UserId });
        await EditorialSupport.ReplaceRelatedAsync(db, article.Id, placed, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return new ImportItemResult(
            index, valid.Title, context.DryRun ? "ready" : "created", context.DryRun ? null : article.Id, article.Slug,
            category.Name, topicCreated, series?.Name, seriesCreated, order, publishedAt, publishNow, dateNote, null, Warnings(placed, context.Publish && !publishNow));
    }

    /// <summary>Lo que no impide importar el borrador pero sí publicarlo (o lo deja pobre): se avisa para que se revise.</summary>
    private static List<string> Warnings(ValidArticle valid, bool notPublished)
    {
        var warnings = new List<string>();
        if (notPublished)
        {
            warnings.Add("No se publicó: quedó como borrador porque no cumple lo mínimo para publicar.");
        }

        if (valid.Sources.Count < ArticleEditorialEndpoints.MinSourcesToPublish)
        {
            warnings.Add($"Tiene menos de {ArticleEditorialEndpoints.MinSourcesToPublish} fuentes: agréguelas antes de publicar.");
        }

        if (string.IsNullOrWhiteSpace(valid.Body))
        {
            warnings.Add("No trae cuerpo: escríbalo antes de publicar.");
        }

        if (valid.Video is null)
        {
            warnings.Add("No trae video.");
        }

        return warnings;
    }

    /// <summary>Lo mismo que pide <c>POST /articles/{id}/publish</c>: fuentes suficientes y cuerpo.</summary>
    private static bool CanPublish(ValidArticle valid) =>
        valid.Sources.Count >= ArticleEditorialEndpoints.MinSourcesToPublish && !string.IsNullOrWhiteSpace(valid.Body);

    private static string? Description(string? value, string field, FieldErrors errors)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length > 300)
        {
            errors.Add(field, "La descripción admite hasta 300 caracteres.");
        }

        return text.Length == 0 ? null : text;
    }

    private static ImportItemResult Rejected(int index, string? title, string status, FieldErrors errors) =>
        new(index, title ?? string.Empty, status, null, null, null, false, null, false, null, null, false, null, errors.ToDictionary(), []);
}

/// <summary>Equivalencias en español para los valores cerrados, porque una IA puede escribir «hechos» o «oficial» en vez del código.</summary>
internal static class ImportAliases
{
    public static string? ContentType(string? value) => Normalize(value) switch
    {
        "hechos" or "hecho" => "facts",
        "analisis" => "analysis",
        "opinion" => "opinion",
        _ => value,
    };

    public static string? SourceKind(string? value) => Normalize(value) switch
    {
        "oficial" => "official",
        "prensa" or "periodistica" or "periodistico" => "press",
        "academica" or "academico" => "academic",
        "documento" => "document",
        "otra" or "otro" => "other",
        _ => value,
    };

    private static string Normalize(string? value) => Slugs.From(value, 40).Replace("-", string.Empty, StringComparison.Ordinal);
}
