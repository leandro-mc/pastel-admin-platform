using System.Text.Json;
using Pastel.Modules.Huella.Features.PublicContent;

namespace Pastel.Modules.Huella.Features.StudioBackup;

// ── Respaldo de ofertas y documentos: documento portable (JSON), aparte del respaldo del banco ──

/// <summary>
/// Lo que se descarga: las ofertas con su estado y seguimiento, los CV, las cartas, los correos y el contenido del perfil
/// público (español e inglés), tal como están guardados. No incluye claves de IA, el enlace público ni las publicaciones
/// (se vuelven a publicar), ni el banco (tiene su propio respaldo).
/// </summary>
internal sealed record StudioBackupExport(
    string Format,
    int Version,
    DateTimeOffset ExportedAt,
    IReadOnlyList<BackupOffer> Offers,
    IReadOnlyList<BackupCv> CvVersions,
    IReadOnlyList<BackupText> Letters,
    IReadOnlyList<BackupText> Emails,
    ContentView PublicContent);

/// <summary>Lo que se importa (todo opcional: el servidor valida y dice qué falta). Ver <see cref="StudioBackupRules"/>.</summary>
internal sealed record StudioBackupFile(
    string? Format,
    int? Version,
    DateTimeOffset? ExportedAt,
    IReadOnlyList<BackupOffer>? Offers,
    IReadOnlyList<BackupCv>? CvVersions,
    IReadOnlyList<BackupText>? Letters,
    IReadOnlyList<BackupText>? Emails,
    BackupPublicContent? PublicContent);

/// <summary>Una oferta con su seguimiento. El análisis no viaja: se recalcula con el banco de hoy.</summary>
internal sealed record BackupOffer(
    Guid? Id,
    string? Title,
    string? Company,
    string? SourceUrl,
    string? RawText,
    string? Status,
    DateTimeOffset? StatusUpdatedAt,
    DateTimeOffset? AppliedAt,
    DateOnly? FollowUpAt,
    string? Notes,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>Un CV: el documento (<c>Content</c>) y su reporte van como JSON; las páginas y líneas se recalculan al importar.</summary>
internal sealed record BackupCv(
    Guid? Id,
    Guid? OfferId,
    string? Name,
    string? Level,
    string? Paper,
    string? Language,
    string? Mode,
    string? Format,
    string? Focus,
    string? Source,
    bool? IsPublic,
    DateTimeOffset? SentAt,
    Guid? PairId,
    JsonElement? PairPending,
    JsonElement? Content,
    JsonElement? Report,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>Una carta o un correo (comparten forma): el documento va como JSON (<c>LetterDoc</c> o <c>EmailDoc</c>).</summary>
internal sealed record BackupText(
    Guid? Id,
    Guid? OfferId,
    string? Name,
    string? Language,
    string? Tone,
    string? Source,
    DateTimeOffset? SentAt,
    Guid? PairId,
    JsonElement? PairPending,
    JsonElement? Content,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>Contenido del perfil público tal como lo devuelve <c>GET /profile/content</c> (<c>sections</c> dice qué inglés estaba al día).</summary>
internal sealed record BackupPublicContent(ContentDoc? Es, ContentDoc? En, IReadOnlyList<SectionStatus>? Sections);

/// <summary>Qué pasó con una sección: filas nuevas, actualizadas, iguales y las que el servidor ya tenía y el archivo no trae (se conservan).</summary>
internal sealed record SectionOutcome(int Created, int Updated, int Unchanged, int Kept);

/// <summary>Resultado de importar (o de simularlo con <c>DryRun</c>): la interfaz lo muestra como resumen.</summary>
internal sealed record StudioImportView(
    bool DryRun,
    SectionOutcome Offers,
    SectionOutcome CvVersions,
    SectionOutcome Letters,
    SectionOutcome Emails,
    int PublicContentSections,
    IReadOnlyList<string> SkippedPublicContent);
