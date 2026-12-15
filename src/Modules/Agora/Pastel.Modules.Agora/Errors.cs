using Pastel.SharedKernel;

namespace Pastel.Modules.Agora;

/// <summary>
/// Códigos de error de Ágora: <c>agora.&lt;recurso&gt;.&lt;motivo&gt;</c>, mensajes en español de Costa Rica (trato de usted).
/// Cada código nuevo también se documenta en <c>MODULE.md</c> (ver <c>docs/ERROR_HANDLING_AND_LOGGING.md</c>).
/// </summary>
internal static class AgoraErrors
{
    public static readonly Error NotFound = Error.NotFound("agora.resource.not_found", "No encontramos lo que busca.");

    public static readonly Error ArticleNotFound = Error.NotFound("agora.article.not_found", "No encontramos esa pieza.");
    public static readonly Error CategoryNotFound = Error.NotFound("agora.category.not_found", "No encontramos esa categoría.");
    public static readonly Error SeriesNotFound = Error.NotFound("agora.series.not_found", "No encontramos esa serie.");
    public static readonly Error NewsNotFound = Error.NotFound("agora.news.not_found", "No encontramos ese enlace de actualidad.");
    public static readonly Error ResearchBriefNotFound = Error.NotFound("agora.research_brief.not_found", "No encontramos esas instrucciones.");
    public static readonly Error ReportNotFound = Error.NotFound("agora.error_report.not_found", "No encontramos ese aviso.");
    public static readonly Error VerificationNotFound = Error.NotFound("agora.verification.not_found", "No encontramos esa verificación.");

    public static readonly Error SelfVerification = Error.Forbidden(
        "agora.verification.self",
        "Usted escribió o editó esta pieza, así que no puede verificarla. La verificación la hace otra persona revisora.");

    public static readonly Error VerificationNotPublished = Error.Conflict(
        "agora.verification.not_published", "Solo se pueden verificar piezas publicadas.");

    public static readonly Error VerificationDuplicate = Error.Conflict(
        "agora.verification.duplicate", "Usted ya verificó esta versión de la pieza.");

    public static readonly Error VerificationAlreadyWithdrawn = Error.Conflict(
        "agora.verification.already_withdrawn", "Esa verificación ya estaba retirada.");

    public static readonly Error ArticleInvalidState = Error.Conflict(
        "agora.article.invalid_state", "La pieza no está en un estado que permita esta acción.");

    public static readonly Error ArticleDeletePublished = Error.Conflict(
        "agora.article.delete_published",
        "Una pieza publicada no se elimina directamente. Despublíquela o archívela primero; así deja de verse antes de borrarse para siempre.");

    public static readonly Error ArticleConcurrency = Error.Conflict(
        "agora.article.concurrency",
        "Otra persona editó esta pieza mientras usted la trabajaba. Recargue la página para ver los cambios y vuelva a intentar.");

    public static readonly Error ErrorReportClosed = Error.Conflict(
        "agora.error_report.already_closed", "Ese aviso ya fue atendido.");

    public static readonly Error DailyPickLimit = Error.Conflict(
        "agora.daily_pick.limit", "«Hoy en 5 minutos» admite hasta 5 piezas. Quite una antes de agregar otra.");

    public static readonly Error DailyPickNotPublished = Error.Conflict(
        "agora.daily_pick.not_published", "Solo las piezas publicadas pueden estar en «Hoy en 5 minutos».");

    public static readonly Error TaxonomyNameTaken = Error.Conflict(
        "agora.taxonomy.name_taken", "Ya existe un elemento con ese nombre. Use otro nombre.");

    public static readonly Error ResearchBriefNameTaken = Error.Conflict(
        "agora.research_brief.name_taken", "Ya hay unas instrucciones con ese nombre. Use otro nombre.");

    public static readonly Error ResearchBriefLimit = Error.Conflict(
        "agora.research_brief.limit", "Ya hay demasiadas instrucciones guardadas. Elimine las que no use antes de crear otras.");

    public static readonly Error NewsImportForbidden = Error.Forbidden(
        "agora.news_import.manage_required",
        "Importar noticias las publica de inmediato, así que exige también el permiso para gestionar contenido.");

    public static readonly Error ImportPublishForbidden = Error.Forbidden(
        "agora.import.publish_forbidden",
        "Publicar al importar exige también el permiso para gestionar contenido. Importe como borrador y pida a una persona autora que publique.");

    public static readonly Error CategoryInUse = Error.Conflict(
        "agora.category.in_use",
        "No se puede eliminar este tema porque todavía tiene piezas (también cuentan los borradores y las archivadas). Cámbieles el tema primero.");

    public static readonly Error SeriesInUse = Error.Conflict(
        "agora.series.in_use",
        "No se puede eliminar esta serie porque todavía tiene piezas (también cuentan los borradores y las archivadas). Quíteles la serie primero.");

    public static readonly Error Unauthenticated = Error.Unauthorized(
        "agora.session.required", "Inicie sesión para continuar.");

    public static readonly Error ErrorReportLimit = Error.Conflict(
        "agora.error_report.limit",
        "Ya nos avisó de varios errores en esta pieza. Los estamos revisando; gracias por su ayuda.");

    public static readonly Error ShareCardUnavailable = Error.NotFound(
        "agora.share_card.unavailable", "La tarjeta para compartir todavía no está disponible.");
}
