using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Agora.Common;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;

namespace Pastel.Modules.Agora.Features.Editorial;

internal sealed record TaxonomyInput(string? Name, string? Description, int? SortOrder);

/// <summary>
/// Categoría o serie para el panel: lleva el <c>id</c> que necesita el editor de piezas. <c>ArticleCount</c> cuenta las piezas de
/// cualquier estado (decide si se puede eliminar) y <c>PublishedCount</c> solo las publicadas (decide si se ve en lo público).
/// </summary>
internal sealed record TaxonomyItemDto(Guid Id, string Slug, string Name, string? Description, int SortOrder, int ArticleCount, int PublishedCount);

internal sealed record EditorialTaxonomyDto(IReadOnlyList<TaxonomyItemDto> Categories, IReadOnlyList<TaxonomyItemDto> Series);

/// <summary>
/// Categorías y series (<c>agora.content.manage</c>). El <c>slug</c> sale del nombre al crear y no cambia al renombrar, para no
/// romper enlaces. Solo se eliminan las que no tienen ninguna pieza, de cualquier estado. Lo público solo muestra las que tienen
/// al menos una pieza publicada (<see cref="ArticleProjection.CategoriesAsync"/>); este panel las lista todas.
/// </summary>
internal static class TaxonomyEditorialEndpoints
{
    private sealed record Counts(int Total, int Published);

    public static void Map(IEndpointRouteBuilder editorial)
    {
        EditorialSupport.Manage(editorial.MapGet("/taxonomy", ListAsync));
        EditorialSupport.Manage(editorial.MapPost("/categories", CreateCategoryAsync));
        EditorialSupport.Manage(editorial.MapPut("/categories/{id:guid}", UpdateCategoryAsync));
        EditorialSupport.Manage(editorial.MapDelete("/categories/{id:guid}", DeleteCategoryAsync));
        EditorialSupport.Manage(editorial.MapPost("/series", CreateSeriesAsync));
        EditorialSupport.Manage(editorial.MapPut("/series/{id:guid}", UpdateSeriesAsync));
        EditorialSupport.Manage(editorial.MapDelete("/series/{id:guid}", DeleteSeriesAsync));
    }

    internal static async Task<IResult> ListAsync(AgoraDbContext db, CancellationToken cancellationToken)
    {
        var categoryCounts = await db.Articles.AsNoTracking()
            .GroupBy(a => a.CategoryId)
            .Select(g => new { g.Key, Total = g.Count(), Published = g.Count(a => a.Status == ArticleStatus.Published) })
            .ToDictionaryAsync(x => x.Key, x => new Counts(x.Total, x.Published), cancellationToken);
        var seriesCounts = await db.Articles.AsNoTracking()
            .Where(a => a.SeriesId != null)
            .GroupBy(a => a.SeriesId!.Value)
            .Select(g => new { g.Key, Total = g.Count(), Published = g.Count(a => a.Status == ArticleStatus.Published) })
            .ToDictionaryAsync(x => x.Key, x => new Counts(x.Total, x.Published), cancellationToken);
        var categories = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
        var series = await db.Series.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(cancellationToken);

        var empty = new Counts(0, 0);
        var dto = new EditorialTaxonomyDto(
            categories.Select(c => Item(c, categoryCounts.GetValueOrDefault(c.Id, empty))).ToList(),
            series.Select(s => Item(s, seriesCounts.GetValueOrDefault(s.Id, empty))).ToList());
        return Results.Json(dto);
    }

    private static TaxonomyItemDto Item(Category c, Counts counts) =>
        new(c.Id, c.Slug, c.Name, c.Description, c.SortOrder, counts.Total, counts.Published);

    private static TaxonomyItemDto Item(Series s, Counts counts) =>
        new(s.Id, s.Slug, s.Name, s.Description, s.SortOrder, counts.Total, counts.Published);

    private static async Task<Counts> CategoryCountsAsync(AgoraDbContext db, Guid id, CancellationToken cancellationToken) => new(
        await db.Articles.CountAsync(a => a.CategoryId == id, cancellationToken),
        await db.Articles.CountAsync(a => a.CategoryId == id && a.Status == ArticleStatus.Published, cancellationToken));

    private static async Task<Counts> SeriesCountsAsync(AgoraDbContext db, Guid id, CancellationToken cancellationToken) => new(
        await db.Articles.CountAsync(a => a.SeriesId == id, cancellationToken),
        await db.Articles.CountAsync(a => a.SeriesId == id && a.Status == ArticleStatus.Published, cancellationToken));

    private static Pastel.SharedKernel.Error? Validate(TaxonomyInput input, int maxName, out string name, out string? description)
    {
        name = (input.Name ?? string.Empty).Trim();
        description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        var errors = new FieldErrors();
        if (name.Length < 2 || name.Length > maxName)
        {
            errors.Add("name", $"El nombre debe tener entre 2 y {maxName} caracteres.");
        }

        if (description is { Length: > 300 })
        {
            errors.Add("description", "La descripción admite hasta 300 caracteres.");
        }

        return errors.Any ? errors.ToError("agora.taxonomy.invalid") : null;
    }

    internal static async Task<IResult> CreateCategoryAsync(TaxonomyInput input, AgoraDbContext db, HttpContext http, CancellationToken cancellationToken)
    {
        if (Validate(input, 80, out var name, out var description) is { } invalid)
        {
            return PastelProblem.From(invalid, http);
        }

        var slug = Slugs.From(name, 80);
        if (await db.Categories.AnyAsync(c => c.Slug == slug, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.TaxonomyNameTaken, http);
        }

        var category = new Category { Slug = slug, Name = name, Description = description, SortOrder = input.SortOrder ?? 0 };
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(Item(category, new Counts(0, 0)), statusCode: StatusCodes.Status201Created);
    }

    internal static async Task<IResult> UpdateCategoryAsync(Guid id, TaxonomyInput input, AgoraDbContext db, HttpContext http, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return PastelProblem.From(AgoraErrors.CategoryNotFound, http);
        }

        if (Validate(input, 80, out var name, out var description) is { } invalid)
        {
            return PastelProblem.From(invalid, http);
        }

        var slug = Slugs.From(name, 80);
        if (await db.Categories.AnyAsync(c => c.Slug == slug && c.Id != id, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.TaxonomyNameTaken, http);
        }

        category.Name = name;
        category.Description = description;
        category.SortOrder = input.SortOrder ?? category.SortOrder;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(Item(category, await CategoryCountsAsync(db, id, cancellationToken)));
    }

    /// <summary>
    /// Elimina un tema vacío. La base lo respalda: la clave foránea de las piezas es <c>Restrict</c>, así que una pieza creada
    /// justo en ese instante también impide el borrado. Quienes seguían el tema dejan de seguirlo (cascada).
    /// </summary>
    internal static async Task<IResult> DeleteCategoryAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IAuditTrail audit, HttpContext http, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return PastelProblem.From(AgoraErrors.CategoryNotFound, http);
        }

        if (await db.Articles.AnyAsync(a => a.CategoryId == id, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.CategoryInUse, http);
        }

        db.Categories.Remove(category);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return PastelProblem.From(AgoraErrors.CategoryNotFound, http); // otra persona lo eliminó a la vez
        }
        catch (DbUpdateException)
        {
            return PastelProblem.From(AgoraErrors.CategoryInUse, http); // una pieza lo tomó justo ahora
        }

        await EditorialSupport.AuditAsync(audit, user, "agora.category.deleted", category.Slug, new { category.Name }, cancellationToken);
        return Results.NoContent();
    }

    internal static async Task<IResult> CreateSeriesAsync(TaxonomyInput input, AgoraDbContext db, HttpContext http, CancellationToken cancellationToken)
    {
        if (Validate(input, 100, out var name, out var description) is { } invalid)
        {
            return PastelProblem.From(invalid, http);
        }

        var slug = Slugs.From(name, 80);
        if (await db.Series.AnyAsync(s => s.Slug == slug, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.TaxonomyNameTaken, http);
        }

        var series = new Series { Slug = slug, Name = name, Description = description, SortOrder = input.SortOrder ?? 0 };
        db.Series.Add(series);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(Item(series, new Counts(0, 0)), statusCode: StatusCodes.Status201Created);
    }

    internal static async Task<IResult> UpdateSeriesAsync(Guid id, TaxonomyInput input, AgoraDbContext db, HttpContext http, CancellationToken cancellationToken)
    {
        var series = await db.Series.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (series is null)
        {
            return PastelProblem.From(AgoraErrors.SeriesNotFound, http);
        }

        if (Validate(input, 100, out var name, out var description) is { } invalid)
        {
            return PastelProblem.From(invalid, http);
        }

        var slug = Slugs.From(name, 80);
        if (await db.Series.AnyAsync(s => s.Slug == slug && s.Id != id, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.TaxonomyNameTaken, http);
        }

        series.Name = name;
        series.Description = description;
        series.SortOrder = input.SortOrder ?? series.SortOrder;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(Item(series, await SeriesCountsAsync(db, id, cancellationToken)));
    }

    /// <summary>Elimina una serie vacía (sin piezas de ningún estado). Una serie con piezas se rechaza con 409.</summary>
    internal static async Task<IResult> DeleteSeriesAsync(
        Guid id, AgoraDbContext db, ICurrentUser user, IAuditTrail audit, HttpContext http, CancellationToken cancellationToken)
    {
        var series = await db.Series.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (series is null)
        {
            return PastelProblem.From(AgoraErrors.SeriesNotFound, http);
        }

        if (await db.Articles.AnyAsync(a => a.SeriesId == id, cancellationToken))
        {
            return PastelProblem.From(AgoraErrors.SeriesInUse, http);
        }

        db.Series.Remove(series);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return PastelProblem.From(AgoraErrors.SeriesNotFound, http); // otra persona la eliminó a la vez
        }

        await EditorialSupport.AuditAsync(audit, user, "agora.series.deleted", series.Slug, new { series.Name }, cancellationToken);
        return Results.NoContent();
    }
}
