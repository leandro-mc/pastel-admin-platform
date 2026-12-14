using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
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

/// <summary>Cuerpo de <c>POST /api/agora/editorial/news/import</c>. Cada elemento se lee por separado para que uno mal formado no tumbe al resto.</summary>
internal sealed record NewsImportRequest(JsonElement[]? Items, bool? DryRun);

/// <summary>Una noticia tal como la entrega la IA: la misma de la actualidad enlazada, con la fecha como texto <c>AAAA-MM-DD</c> y el tema obligatorio.</summary>
internal sealed record NewsImportItem(string? Headline, string? Outlet, string? PublishedOn, string? Url, string? ContextNote, string? Topic);

internal sealed record NewsImportItemResult(
    int Index,
    string Headline,
    string Status,
    Guid? NewsId,
    string? Outlet,
    string? Host,
    string? SourceKind,
    string? Url,
    string? Topic,
    bool TopicCreated,
    DateOnly? PublishedOn,
    IReadOnlyDictionary<string, string[]>? Errors,
    IReadOnlyList<string> Warnings);

internal sealed record NewsImportResult(
    bool DryRun,
    int Imported,
    int Invalid,
    int Duplicates,
    IReadOnlyList<string> NewTopics,
    IReadOnlyList<NewsImportItemResult> Items);

internal sealed record NewsRecentDto(string Headline, string Outlet, DateOnly PublishedOn);

/// <summary>Un tema de actualidad en seguimiento: cuántas noticias tiene, la fecha de la última y los titulares más recientes.</summary>
internal sealed record NewsTopicDto(string Name, int Count, DateOnly LastPublishedOn, IReadOnlyList<NewsRecentDto> Recent);

/// <summary>
/// <c>Today</c> es la fecha de hoy en Costa Rica; <c>OfficialHosts</c> y <c>PressHosts</c>, lo que el servidor acepta como fuente
/// oficial y como prensa confiable.
/// </summary>
internal sealed record NewsImportCatalogDto(
    string Today,
    IReadOnlyList<string> OfficialHosts,
    IReadOnlyList<string> PressHosts,
    int Total,
    IReadOnlyList<NewsTopicDto> Topics,
    IReadOnlyList<NewsRecentDto> Untopiced);

/// <summary>
/// Importación de noticias de actualidad (<c>agora.content.import</c>, y además <c>agora.content.manage</c> porque las noticias no tienen
/// borrador: quedan visibles al importarlas). Cada elemento pasa las mismas reglas que una noticia escrita a mano y, además, su enlace
/// debe ser de una <b>fuente oficial de Costa Rica o de un medio de prensa costarricense autorizado</b> (<see cref="NewsSources"/>), la fecha no puede ser futura ni de hace más de
/// un año, el tema es obligatorio y no puede repetirse ni el titular ni el enlace de una noticia ya registrada. Los inválidos y los
/// repetidos se informan y se omiten sin afectar al resto. Con <c>DryRun</c> hace todo igual y no guarda nada.
/// <para>
/// Además entrega el catálogo para el prompt: los temas de actualidad en seguimiento, con su última fecha y sus últimos titulares, para
/// que la IA busque lo más reciente de cada uno que todavía no esté registrado.
/// </para>
/// </summary>
internal static class NewsImportEndpoint
{
    public const int MaxItems = 30;
    public const int MaxTopicsInCatalog = 40;
    public const int RecentPerTopic = 3;

    /// <summary>Más viejo que esto no es actualidad: se rechaza. Más viejo que <see cref="StaleDays"/> solo se avisa.</summary>
    private const int MaxAgeDays = 365;
    private const int StaleDays = 30;
    private const int KnownNewsLimit = 5000;
    private const int CatalogSample = 600;

    private static readonly TimeSpan CostaRica = TimeSpan.FromHours(-6);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static void Map(IEndpointRouteBuilder editorial)
    {
        editorial.MapPost("/news/import", ImportAsync).RequirePermission(AgoraPermissions.ContentImport);
        editorial.MapGet("/news/import/catalog", CatalogAsync).RequirePermission(AgoraPermissions.ContentImport);
    }

    private static DateOnly TodayInCostaRica(IClock clock) => DateOnly.FromDateTime(clock.UtcNow.ToOffset(CostaRica).DateTime);

    private sealed record Known(HashSet<string> Headlines, HashSet<string> Urls, Dictionary<string, string> Topics);

    internal static async Task<IResult> ImportAsync(
        NewsImportRequest request,
        AgoraDbContext db,
        ICurrentUser user,
        IClock clock,
        IAuditTrail audit,
        IOptions<AgoraOptions> options,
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
            var message = elements.Length == 0 ? "Incluya al menos una noticia." : $"Importe hasta {MaxItems} noticias por vez.";
            return PastelProblem.From(new FieldErrors().Add("items", message).ToError("agora.news_import.invalid"), http);
        }

        // Las noticias no tienen borrador: importar es publicar, y publicar contenido es de quien lo gestiona.
        if (!await user.HasPermissionAsync(AgoraPermissions.ContentManage, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.NewsImportForbidden, http);
        }

        var dryRun = request.DryRun ?? false;
        var now = clock.UtcNow;
        var today = TodayInCostaRica(clock);
        var known = await LoadKnownAsync(db, cancellationToken);
        var news = options.Value.News;

        var results = new List<NewsImportItemResult>(elements.Length);
        var toAdd = new List<NewsLink>();
        for (var index = 0; index < elements.Length; index++)
        {
            results.Add(ReadOne(index, elements[index], dryRun, today, news, known, userId, now, toAdd));
        }

        if (!dryRun && toAdd.Count > 0)
        {
            db.NewsLinks.AddRange(toAdd);
            await db.SaveChangesAsync(cancellationToken);
            foreach (var added in toAdd)
            {
                await EditorialSupport.AuditAsync(
                    audit, user, "agora.news.imported", added.Id.ToString(), new { added.Headline, added.Outlet, added.Topic, added.PublishedOn }, cancellationToken);
            }
        }

        var ok = results.Where(i => i.Status is "created" or "ready").ToList();
        return Results.Json(new NewsImportResult(
            dryRun,
            ok.Count,
            results.Count(i => i.Status == "invalid"),
            results.Count(i => i.Status == "duplicate"),
            ok.Where(i => i.TopicCreated).Select(i => i.Topic!).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            results));
    }

    /// <summary>Lo ya registrado, para no repetir un titular o un enlace y para reutilizar el nombre de un tema con su ortografía.</summary>
    private static async Task<Known> LoadKnownAsync(AgoraDbContext db, CancellationToken cancellationToken)
    {
        var rows = await db.NewsLinks.AsNoTracking()
            .OrderByDescending(n => n.CreatedAt)
            .Take(KnownNewsLimit)
            .Select(n => new { n.Headline, n.Url, n.Topic })
            .ToListAsync(cancellationToken);
        var topics = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows.Where(r => !string.IsNullOrWhiteSpace(r.Topic)))
        {
            topics.TryAdd(Slugs.From(row.Topic, 80), row.Topic!);
        }

        return new Known(
            rows.Select(r => HeadlineKey(r.Headline)).ToHashSet(StringComparer.Ordinal),
            rows.Select(r => NewsSources.Key(r.Url)).ToHashSet(StringComparer.Ordinal),
            topics);
    }

    private static string HeadlineKey(string headline) => headline.Trim().ToLower(CultureInfo.InvariantCulture);

    private static NewsImportItemResult ReadOne(
        int index, JsonElement element, bool dryRun, DateOnly today, NewsOptions sources, Known known, Guid userId, DateTimeOffset now, List<NewsLink> toAdd)
    {
        NewsImportItem? item;
        try
        {
            item = element.Deserialize<NewsImportItem>(JsonOptions);
        }
        catch (JsonException exception)
        {
            var where = string.IsNullOrEmpty(exception.Path) || exception.Path == "$" ? "la noticia" : exception.Path;
            return Rejected(index, null, "invalid", new FieldErrors().Add("item", $"Formato incorrecto en {where}: revise que cada campo sea texto."));
        }

        if (item is null)
        {
            return Rejected(index, null, "invalid", new FieldErrors().Add("item", "Cada noticia debe ser un objeto con sus campos."));
        }

        var errors = new FieldErrors();
        DateOnly? publishedOn = null;
        var dateText = (item.PublishedOn ?? string.Empty).Trim();
        if (DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
        {
            publishedOn = parsedDate;
        }
        else
        {
            errors.Add("publishedOn", "Escriba la fecha de publicación como AAAA-MM-DD, por ejemplo 2026-12-03.");
        }

        var url = NewsSources.Clean(item.Url);
        var valid = NewsEditorialEndpoints.ParseFields(new NewsInput(item.Headline, item.Outlet, publishedOn, url, item.ContextNote, item.Topic, false), errors);

        var warnings = new List<string>();
        var host = string.Empty;
        var sourceKind = NewsSourceKind.Official;
        if (!errors.Has("url") && !NewsSources.TryClassify(url, sources.ExtraOfficialHosts, sources.ExtraPressHosts, out sourceKind, out host))
        {
            errors.Add("url", "El enlace no es de una fuente permitida. Solo se aceptan direcciones https de instituciones oficiales de Costa Rica (.go.cr, .ac.cr y las autorizadas) y de los medios de prensa costarricenses autorizados.");
        }

        if (valid.Topic is null or { Length: < 2 })
        {
            errors.Add("topic", "El tema es obligatorio (entre 2 y 80 caracteres): es lo que permite darle seguimiento.");
        }

        if (publishedOn is { } date)
        {
            var age = today.DayNumber - date.DayNumber;
            if (age < 0)
            {
                errors.Add("publishedOn", "La fecha de publicación no puede ser futura.");
            }
            else if (age > MaxAgeDays)
            {
                errors.Add("publishedOn", "Tiene más de un año: no es actualidad. Si es un hecho histórico, escríbalo como pieza.");
            }
            else if (age > StaleDays)
            {
                warnings.Add($"Tiene {age} días: confirme que sigue siendo actualidad.");
            }
        }

        if (errors.Any)
        {
            return Rejected(index, valid.Headline, "invalid", errors);
        }

        var headlineKey = HeadlineKey(valid.Headline);
        var urlKey = NewsSources.Key(valid.Url);
        if (known.Headlines.Contains(headlineKey) || known.Urls.Contains(urlKey))
        {
            var field = known.Urls.Contains(urlKey) ? "url" : "headline";
            var message = field == "url" ? "Esa noticia ya está registrada (mismo enlace); no se importó de nuevo." : "Ya hay una noticia con ese titular; no se importó de nuevo.";
            return Rejected(index, valid.Headline, "duplicate", new FieldErrors().Add(field, message));
        }

        // El tema se reutiliza por nombre (sin distinguir tildes ni mayúsculas) y conserva la ortografía con que ya existe.
        var slug = Slugs.From(valid.Topic, 80);
        var topicCreated = !known.Topics.TryGetValue(slug, out var topicName);
        topicName ??= valid.Topic!;
        known.Topics[slug] = topicName;
        known.Headlines.Add(headlineKey);
        known.Urls.Add(urlKey);

        var link = new NewsLink
        {
            Headline = valid.Headline,
            Outlet = valid.Outlet,
            PublishedOn = publishedOn!.Value,
            Url = valid.Url,
            ContextNote = valid.Context,
            Topic = topicName,
            IsFeatured = false,
            CreatedAt = now,
            CreatedByUserId = userId,
        };
        toAdd.Add(link);
        var kindName = sourceKind == NewsSourceKind.Press ? "press" : "official";
        return new NewsImportItemResult(index, valid.Headline, dryRun ? "ready" : "created", dryRun ? null : link.Id, valid.Outlet, host, kindName, valid.Url, topicName, topicCreated, publishedOn, null, warnings);
    }

    private static NewsImportItemResult Rejected(int index, string? headline, string status, FieldErrors errors) =>
        new(index, headline ?? string.Empty, status, null, null, null, null, null, null, false, null, errors.ToDictionary(), []);

    internal static async Task<IResult> CatalogAsync(
        AgoraDbContext db, IClock clock, IOptions<AgoraOptions> options, CancellationToken cancellationToken)
    {
        var sample = await db.NewsLinks.AsNoTracking()
            .OrderByDescending(n => n.PublishedOn).ThenByDescending(n => n.CreatedAt)
            .Take(CatalogSample)
            .Select(n => new { n.Headline, n.Outlet, n.PublishedOn, n.Topic })
            .ToListAsync(cancellationToken);
        var counts = await db.NewsLinks.AsNoTracking()
            .Where(n => n.Topic != null)
            .GroupBy(n => n.Topic!)
            .Select(g => new { Topic = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var total = await db.NewsLinks.CountAsync(cancellationToken);

        var countBySlug = counts.GroupBy(c => Slugs.From(c.Topic, 80)).ToDictionary(g => g.Key, g => g.Sum(c => c.Count));
        var topics = sample
            .Where(n => !string.IsNullOrWhiteSpace(n.Topic))
            .GroupBy(n => Slugs.From(n.Topic, 80))
            .Select(g => new NewsTopicDto(
                g.First().Topic!,
                countBySlug.GetValueOrDefault(g.Key, g.Count()),
                g.Max(n => n.PublishedOn),
                g.Take(RecentPerTopic).Select(n => new NewsRecentDto(Short(n.Headline), n.Outlet, n.PublishedOn)).ToList()))
            .OrderByDescending(t => t.LastPublishedOn).ThenBy(t => t.Name)
            .Take(MaxTopicsInCatalog)
            .ToList();
        var untopiced = sample
            .Where(n => string.IsNullOrWhiteSpace(n.Topic))
            .Take(RecentPerTopic + 2)
            .Select(n => new NewsRecentDto(Short(n.Headline), n.Outlet, n.PublishedOn))
            .ToList();

        return Results.Json(new NewsImportCatalogDto(
            TodayInCostaRica(clock).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            NewsSources.Listing(options.Value.News.ExtraOfficialHosts),
            NewsSources.PressListing(options.Value.News.ExtraPressHosts),
            total,
            topics,
            untopiced));
    }

    private static string Short(string headline) => headline.Length <= 160 ? headline : headline[..159] + "…";
}
