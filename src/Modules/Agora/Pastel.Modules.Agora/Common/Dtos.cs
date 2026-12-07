namespace Pastel.Modules.Agora.Common;

internal sealed record SealVerifierDto(string Name, DateTimeOffset VerifiedAt);

/// <summary>Sello de una pieza: <c>state</c> es <c>pending</c>, <c>verified</c> o <c>modifiedAfterVerification</c>.</summary>
internal sealed record SealDto(string State, int ActiveReviews, int RequiredReviews, IReadOnlyList<SealVerifierDto> Verifiers);

internal sealed record ArticleCardDto(
    Guid Id,
    string Slug,
    string Title,
    string Summary,
    string ContentType,
    string CategorySlug,
    string CategoryName,
    string? SeriesSlug,
    string? SeriesName,
    int? SeriesOrder,
    DateTimeOffset? PublishedAt,
    string AuthorName,
    int ReadingMinutes,
    int SourceCount,
    SealDto Seal,
    CardVideoDto? Video = null,
    IReadOnlyList<FactDto>? Facts = null);

/// <summary>Dato clave de una pieza: un encabezado corto (fecha, cifra) y su explicación.</summary>
internal sealed record FactDto(string Label, string Text);

/// <summary>Video de una pieza en su tarjeta. <c>Provider</c>: <c>youTube</c>, <c>vimeo</c> o <c>tikTok</c>.</summary>
internal sealed record CardVideoDto(string Provider, string VideoId, string Title);

internal sealed record CategoryDto(string Slug, string Name, string? Description, int ArticleCount);

internal sealed record SeriesDto(string Slug, string Name, string? Description, int ArticleCount);

internal sealed record TagDto(string Slug, string Name, int ArticleCount);

internal sealed record SourceDto(string Title, string? Author, DateOnly? PublishedOn, string Url, string Kind, string? ContextNote);

internal sealed record VideoDto(string Provider, string VideoId, string Title, string? Note);

internal sealed record CorrectionDto(Guid Id, DateTimeOffset CorrectedAt, string Text);

/// <summary>Verificación vigente, con su alcance por escrito («Cómo sabemos esto»). <c>IsCurrent</c> es falso si avaló una versión anterior.</summary>
internal sealed record VerificationDto(Guid Id, string ReviewerName, DateTimeOffset VerifiedAt, string Scope, string? Note, bool IsCurrent);

internal sealed record ArticleDetailDto(
    ArticleCardDto Card,
    string? KnownText,
    string? UnknownText,
    string? WhyItMatters,
    string Body,
    string? PeriodLabel,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Tags,
    IReadOnlyList<SourceDto> Sources,
    VideoDto? Video,
    IReadOnlyList<CorrectionDto> Corrections,
    IReadOnlyList<VerificationDto> Verifications);

internal sealed record NewsDto(Guid Id, string Headline, string Outlet, DateOnly PublishedOn, string Url, string ContextNote, string? Topic, bool IsFeatured);

internal sealed record HomeDto(
    IReadOnlyList<ArticleCardDto> DailyPicks,
    int DailyPicksMinutes,
    IReadOnlyList<ArticleCardDto> Recent,
    IReadOnlyList<SeriesDto> Series,
    IReadOnlyList<CategoryDto> Categories,
    IReadOnlyList<NewsDto> News);

internal sealed record TaxonomyDto(IReadOnlyList<CategoryDto> Categories, IReadOnlyList<SeriesDto> Series, IReadOnlyList<TagDto> Tags);

internal sealed record EditorialListItemDto(ArticleCardDto Card, string Status, DateTimeOffset UpdatedAt, int? DailyPickOrder, int OpenErrorReports);

/// <summary>Pieza completa para el editor. <c>Version</c> es el token de concurrencia que se devuelve en el <c>PUT</c>.</summary>
internal sealed record EditorialArticleDto(
    ArticleDetailDto Detail, string Status, long Version, Guid CategoryId, Guid? SeriesId, int? DailyPickOrder, int SubstantiveVersion);
