using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente;

/// <summary>
/// Códigos de error del Asistente: <c>asistente.&lt;recurso&gt;.&lt;motivo&gt;</c>, con mensajes en español de Costa Rica con <b>tuteo</b>
/// (regla del módulo). Los de proveedor (<c>asistente.provider.*</c>) los define <c>Providers/</c>. Cada código nuevo se documenta en <c>MODULE.md</c>.
/// </summary>
internal static class AsistenteErrors
{
    public const string ProviderCodePrefix = "asistente.provider.";

    public static readonly Error ProviderInvalid = Error.Validation(
        "asistente.settings.provider_invalid", "Elige uno de los proveedores disponibles.");

    public static readonly Error ModelInvalid = Error.Validation(
        "asistente.settings.model_invalid", "Elige un modelo de la lista o escribe un nombre válido (solo letras, números, puntos, guiones y guiones bajos).");

    public static readonly Error KeyRequired = Error.Validation(
        "asistente.settings.key_required", "Escribe la clave completa de tu proveedor, sin espacios, para guardar la configuración.");

    public static readonly Error ScopeInvalid = Error.Validation(
        "asistente.scope.invalid", "Elige todas las apps o una app a la que tengas acceso.");

    public static readonly Error MessageEmpty = Error.Validation(
        "asistente.message.empty", "Escribe un mensaje para continuar.");

    public static Error MessageTooLong(int max) => Error.Validation(
        "asistente.message.too_long", $"Tu mensaje es muy largo. Acórtalo a {max} caracteres o menos.");

    public static readonly Error DecisionInvalid = Error.Validation(
        "asistente.action.decision_invalid", "La decisión debe ser aprobar o rechazar.");

    public static readonly Error TitleInvalid = Error.Validation(
        "asistente.conversation.title_invalid", "Escribe un título de 1 a 80 caracteres.");

    public static readonly Error ConversationNotFound = Error.NotFound(
        "asistente.conversation.not_found", "No encontramos esa conversación. Puede que ya no esté disponible.");

    public static readonly Error ActionNotFound = Error.NotFound(
        "asistente.action.not_found", "No encontramos esa acción pendiente.");

    public static readonly Error ToolCallNotFound = Error.NotFound(
        "asistente.tool_call.not_found", "No encontramos esa acción en la conversación.");

    public static readonly Error NotConfigured = Error.Conflict(
        "asistente.settings.not_configured", "Conecta tu proveedor de IA (proveedor, modelo y clave) antes de chatear.");

    public static readonly Error KeyUnreadable = Error.Conflict(
        "asistente.settings.key_unreadable", "No pudimos leer tu clave guardada. Escríbela de nuevo para continuar.");

    public static readonly Error ActionExpired = Error.Conflict(
        "asistente.action.expired", "La confirmación venció. Pídele al asistente que lo intente de nuevo.");

    public static readonly Error ActionAlreadyDecided = Error.Conflict(
        "asistente.action.already_decided", "Esta acción ya se resolvió.");

    public static readonly Error UndoUnavailable = Error.Conflict(
        "asistente.undo.unavailable", "Esta acción ya no se puede deshacer.");

    public static readonly Error UndoUsed = Error.Conflict(
        "asistente.undo.used", "Ya deshiciste esta acción.");

    public static Error TooManyConversations(int max) => Error.Conflict(
        "asistente.conversation.too_many", $"Llegaste al máximo de {max} conversaciones. Borra alguna para crear otra.");

    /// <summary>Un turno por conversación a la vez: dos mensajes o decisiones simultáneas se intercalarían en el historial.</summary>
    public static readonly Error ConversationBusy = Error.Conflict(
        "asistente.conversation.busy", "El asistente todavía está respondiendo en esta conversación. Espera a que termine e inténtalo de nuevo.");

    public static readonly Error RateLimited = Error.TooManyRequests(
        "asistente.rate_limited", "Estás enviando mensajes muy rápido. Espera un momento e inténtalo de nuevo.", 60);
}
