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

internal sealed record ResearchBriefInput(string? Name, string? Topics, int? Count, string? DateRange, string? Delivered, string? Kind);

internal sealed record BriefQuery(string? Kind);

internal sealed record ResearchBriefDto(Guid Id, string Kind, string Name, string Topics, int Count, string? DateRange, string? Delivered, DateTimeOffset UpdatedAt);

internal sealed record CatalogTopicDto(string Name, string? Description);

/// <summary><c>Topic</c> es el tema que más usan sus piezas; <c>NextOrder</c>, el número que sigue dentro de la serie.</summary>
internal sealed record CatalogSeriesDto(string Name, string? Description, string? Topic, int Pieces, int NextOrder);

internal sealed record ImportCatalogDto(IReadOnlyList<CatalogTopicDto> Topics, IReadOnlyList<CatalogSeriesDto> Series);

/// <summary>
/// Apoyo de las pestañas «Importar» (<c>agora.content.import</c>): las instrucciones guardadas para la IA (de investigación o de noticias,
/// según <c>kind</c>; sin él, de investigación) y el catálogo de temas y series que ya existen, que se agrega al prompt para que la IA
/// los reutilice en vez de crear otros.
/// </summary>
internal static class ResearchBriefEndpoints
{
    public const int MaxBriefs = 200;
    public const int MaxCount = 10;
    public const int MaxNewsCount = 30;

    public static void Map(IEndpointRouteBuilder editorial)
    {
        editorial.MapGet("/research-briefs", ListAsync).RequirePermission(AgoraPermissions.ContentImport);
        editorial.MapPost("/research-briefs", CreateAsync).RequirePermission(AgoraPermissions.ContentImport);
        editorial.MapPut("/research-briefs/{id:guid}", UpdateAsync).RequirePermission(AgoraPermissions.ContentImport);
        editorial.MapDelete("/research-briefs/{id:guid}", DeleteAsync).RequirePermission(AgoraPermissions.ContentImport);
        editorial.MapGet("/import/catalog", CatalogAsync).RequirePermission(AgoraPermissions.ContentImport);
    }

    private static ResearchBriefDto ToDto(ResearchBrief b) => new(b.Id, b.Kind, b.Name, b.Topics, b.Count, b.DateRange, b.Delivered, b.UpdatedAt);

    private static string? OrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>El tipo pedido; sin indicarlo, de investigación (así siguen funcionando los clientes anteriores). <c>null</c>: no es válido.</summary>
    private static string? KindOf(string? kind) => string.IsNullOrWhiteSpace(kind) ? BriefKinds.Research : BriefKinds.IsValid(kind.Trim()) ? kind.Trim() : null;

    private static Error? Validate(
        ResearchBriefInput input, string kind, out string name, out string topics, out int count, out string? dateRange, out string? delivered)
    {
        var news = kind == BriefKinds.News;
        name = (input.Name ?? string.Empty).Trim();
        topics = (input.Topics ?? string.Empty).Trim();
        count = input.Count ?? (news ? 10 : 5);
        dateRange = OrNull(input.DateRange);
        // En noticias lo ya registrado lo agrega el sistema solo: no hay titulares que entregar a mano.
        delivered = news ? null : OrNull(input.Delivered);

        var errors = new FieldErrors();
        if (name.Length is < 2 or > 80)
        {
            errors.Add("name", "El nombre debe tener entre 2 y 80 caracteres.");
        }

        if (news ? topics.Length > 2000 : topics.Length is < 3 or > 2000)
        {
            errors.Add("topics", news ? "Lo que se pide seguir admite hasta 2000 caracteres." : "Indique qué investigar en esta sesión (3 a 2000 caracteres).");
        }

        var max = news ? MaxNewsCount : MaxCount;
        if (count < 1 || count > max)
        {
            errors.Add("count", $"La cantidad de {(news ? "noticias" : "investigaciones")} va de 1 a {max}.");
        }

        if (dateRange is { Length: > 200 })
        {
            errors.Add("dateRange", "El rango de fechas admite hasta 200 caracteres.");
        }

        if (delivered is { Length: > 4000 })
        {
            errors.Add("delivered", "Los titulares ya entregados admiten hasta 4000 caracteres.");
        }

        return errors.Any ? errors.ToError("agora.research_brief.invalid") : null;
    }

    internal static async Task<IResult> ListAsync([AsParameters] BriefQuery query, AgoraDbContext db, HttpContext http, CancellationToken cancellationToken)
    {
        if (KindOf(query.Kind) is not { } kind)
        {
            return PastelProblem.From(new FieldErrors().Add("kind", "El tipo de instrucciones no es válido.").ToError("agora.research_brief.invalid"), http);
        }

        var briefs = await db.ResearchBriefs.AsNoTracking()
            .Where(b => b.Kind == kind)
            .OrderByDescending(b => b.UpdatedAt).ThenBy(b => b.Name)
            .Take(MaxBriefs)
            .ToListAsync(cancellationToken);
        return Results.Json(briefs.Select(ToDto).ToList());
    }

    internal static async Task<IResult> CreateAsync(
        ResearchBriefInput input, AgoraDbContext db, ICurrentUser user, IClock clock, HttpContext http, CancellationToken cancellationToken)
    {
        if (!InteractionSupport.TryGetUser(user, http, out var userId, out var failure))
        {
            return failure!;
        }

        if (KindOf(input.Kind) is not { } kind)
        {
            return PastelProblem.From(new FieldErrors().Add("kind", "El tipo de instrucciones no es válido.").ToError("agora.research_brief.invalid"), http);
        }

        if (Validate(input, kind, out var name, out var topics, out var count, out var dateRange, out var delivered) is { } invalid)
        {
            return PastelProblem.From(invalid, http);
        }

        if (await db.ResearchBriefs.CountAsync(b => b.Kind == kind, cancellationToken) >= MaxBriefs)
        {
            return PastelProblem.From(AgoraErrors.ResearchBriefLimit, http);
        }

        if (await NameTakenAsync(db, kind, name, null, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.ResearchBriefNameTaken, http);
        }

        var now = clock.UtcNow;
        var brief = new ResearchBrief
        {
            Kind = kind,
            Name = name,
            Topics = topics,
            Count = count,
            DateRange = dateRange,
            Delivered = delivered,
            CreatedAt = now,
            CreatedByUserId = userId,
            UpdatedAt = now,
        };
        db.ResearchBriefs.Add(brief);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(ToDto(brief), statusCode: StatusCodes.Status201Created);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id, ResearchBriefInput input, AgoraDbContext db, IClock clock, HttpContext http, CancellationToken cancellationToken)
    {
        var brief = await db.ResearchBriefs.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (brief is null)
        {
            return PastelProblem.From(AgoraErrors.ResearchBriefNotFound, http);
        }

        // El tipo no se cambia al editar: unas instrucciones de noticias siguen siéndolo.
        if (Validate(input, brief.Kind, out var name, out var topics, out var count, out var dateRange, out var delivered) is { } invalid)
        {
            return PastelProblem.From(invalid, http);
        }

        if (await NameTakenAsync(db, brief.Kind, name, id, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.ResearchBriefNameTaken, http);
        }

        brief.Name = name;
        brief.Topics = topics;
        brief.Count = count;
        brief.DateRange = dateRange;
        brief.Delivered = delivered;
        brief.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(ToDto(brief));
    }

    internal static async Task<IResult> DeleteAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IAuditTrail audit, HttpContext http, CancellationToken cancellationToken)
    {
        var brief = await db.ResearchBriefs.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (brief is null)
        {
            return PastelProblem.From(AgoraErrors.ResearchBriefNotFound, http);
        }

        if (await db.ResearchBriefs.Where(b => b.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return PastelProblem.From(AgoraErrors.ResearchBriefNotFound, http); // otra persona las eliminó a la vez
        }

        await EditorialSupport.AuditAsync(audit, user, "agora.research_brief.deleted", brief.Id.ToString(), new { brief.Name }, cancellationToken);
        return Results.NoContent();
    }

    /// <summary>El nombre se compara sin distinguir mayúsculas, para no tener dos «Historia» y «historia» en la lista.</summary>
    private static Task<bool> NameTakenAsync(AgoraDbContext db, string kind, string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var lower = name.ToLowerInvariant();
        return db.ResearchBriefs.AnyAsync(b => b.Kind == kind && b.Name.ToLower() == lower && b.Id != exceptId, cancellationToken);
    }

    private sealed record SeriesUse(Guid SeriesId, Guid CategoryId, int Pieces, int? LastOrder);

    internal static async Task<IResult> CatalogAsync(AgoraDbContext db, CancellationToken cancellationToken)
    {
        var categories = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
        var series = await db.Series.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(cancellationToken);
        var uses = await db.Articles.AsNoTracking()
            .Where(a => a.SeriesId != null)
            .GroupBy(a => new { SeriesId = a.SeriesId!.Value, a.CategoryId })
            .Select(g => new SeriesUse(g.Key.SeriesId, g.Key.CategoryId, g.Count(), g.Max(a => a.SeriesOrder)))
            .ToListAsync(cancellationToken);

        var topicNames = categories.ToDictionary(c => c.Id, c => c.Name);
        var seriesDtos = series.Select(s =>
        {
            var own = uses.Where(u => u.SeriesId == s.Id).ToList();
            var mainTopic = own.OrderByDescending(u => u.Pieces).Select(u => (Guid?)u.CategoryId).FirstOrDefault();
            var next = own.Count == 0 ? 1 : own.Max(u => u.LastOrder ?? 0) + 1;
            return new CatalogSeriesDto(
                s.Name, s.Description, mainTopic is { } topicId ? topicNames.GetValueOrDefault(topicId) : null, own.Sum(u => u.Pieces), next);
        }).ToList();

        return Results.Json(new ImportCatalogDto(categories.Select(c => new CatalogTopicDto(c.Name, c.Description)).ToList(), seriesDtos));
    }
}
