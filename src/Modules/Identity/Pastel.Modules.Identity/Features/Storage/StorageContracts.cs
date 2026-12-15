using System.Text.Json;

namespace Pastel.Modules.Identity.Features.Storage;

/// <summary>
/// Configuración del panel de almacenamiento (<c>Identity:Storage</c>; en Render, variables <c>Identity__Storage__*</c>). No es secreta.
/// El límite por defecto es el del plan gratuito de Neon (0,5 GiB).
/// </summary>
internal sealed class StorageOptions
{
    public const string SectionName = "Identity:Storage";
    public const long DefaultLimitBytes = 536_870_912;
    public const long MinLimitBytes = 16L * 1024 * 1024;
    public const long MaxLimitBytes = 10L * 1024 * 1024 * 1024 * 1024;

    /// <summary>Tope de almacenamiento del plan, en bytes. Con él se calculan el porcentaje de uso, las alertas y la proyección.</summary>
    public long LimitBytes { get; init; } = DefaultLimitBytes;
}

/// <summary>Una relación del catálogo de PostgreSQL (tabla, tabla particionada o vista materializada) con su tamaño por componente.</summary>
internal sealed record StorageRelationRow(string Schema, string? Table, long EstimatedRows, long TableBytes, long IndexBytes, long ToastBytes);

/// <summary>
/// Lectura cruda del catálogo. Cada parte puede no estar disponible (<c>*Issue</c>): <c>permission</c> si el rol de la base no
/// tiene permiso de lectura y <c>unavailable</c> ante cualquier otro error de PostgreSQL. Nunca lleva el texto del error.
/// </summary>
internal sealed record StorageReading(
    long? DatabaseBytes, string? DatabaseIssue, IReadOnlyList<StorageRelationRow>? Relations, string? RelationsIssue);

internal static class StorageIssues
{
    public const string Permission = "permission";
    public const string Unavailable = "unavailable";
}

internal sealed record StorageTableView(string Name, long TotalBytes, long EstimatedRows);

/// <summary>Un esquema (sub-base) y su desglose. <c>Kind</c>: <c>app</c> (módulo de Pastel), <c>public</c> u <c>other</c>.</summary>
internal sealed record StorageSchemaView(
    string Schema,
    string Name,
    string Kind,
    long TotalBytes,
    long TableBytes,
    long IndexBytes,
    long ToastBytes,
    long EstimatedRows,
    int TableCount,
    double? SharePercent,
    long? GrowthBytes,
    IReadOnlyList<StorageTableView> TopTables);

internal sealed record StorageLimitView(long Bytes, bool IsDefault);

/// <summary>Crecimiento y proyección. <c>Trend</c>: <c>growing</c>, <c>stable</c>, <c>shrinking</c> o <c>insufficient</c> (faltan días de datos).</summary>
internal sealed record StorageGrowth(string Trend, int WindowDays, long? BytesPerDay, int? DaysToLimit, DateOnly? ProjectedFullOn);

internal sealed record StorageHistoryRow(DateOnly Date, long? Bytes);

/// <summary>Estado del panel. <c>Level</c>: <c>normal</c>, <c>warning</c> (≥ 80 %), <c>critical</c> (≥ 90 %) o <c>unknown</c>.</summary>
internal sealed record StorageResponse(
    DateTimeOffset GeneratedAt,
    StorageLimitView Limit,
    long? DatabaseBytes,
    double? UsagePercent,
    string Level,
    int WarningPercent,
    int CriticalPercent,
    string? DatabaseIssue,
    string? SchemasIssue,
    long? OtherBytes,
    IReadOnlyList<StorageSchemaView> Schemas,
    StorageGrowth Growth,
    IReadOnlyList<StorageHistoryRow> History);

/// <summary>Entrada del JSON de una instantánea por esquema.</summary>
internal sealed record StorageSchemaSnapshot(
    string Schema, long TotalBytes, long TableBytes, long IndexBytes, long ToastBytes, long EstimatedRows);

internal static class StorageJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
