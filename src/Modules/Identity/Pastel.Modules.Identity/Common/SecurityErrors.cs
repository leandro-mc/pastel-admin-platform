using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Common;

/// <summary>Errores esperables de la administración de seguridad de Workspace. Códigos <c>identity.security.*</c> e <c>identity.audit.*</c>.</summary>
internal static class SecurityErrors
{
    public static readonly Error SessionNotFound = Error.NotFound(
        "identity.security.session_not_found", "No se encontró la sesión, o ya estaba cerrada.");

    public static readonly Error CurrentSession = Error.Conflict(
        "identity.security.current_session", "Esta es su sesión actual. Para cerrarla use «Cerrar sesión» en el menú de su cuenta.");

    public static readonly Error CurrentSessionUnknown = Error.Conflict(
        "identity.security.current_session_unknown",
        "No se pudo identificar su sesión actual para conservarla. Vuelva a ingresar e inténtelo otra vez.");

    public static readonly Error AgentNotFound = Error.NotFound(
        "identity.security.agent_not_found", "No se encontró la conexión del agente, o ya estaba revocada.");

    public static readonly Error NoPassword = Error.Conflict(
        "identity.security.no_password", "La cuenta ingresa solo con Google y no tiene una contraseña que cambiar.");

    public static readonly Error SelfPasswordChange = Error.Conflict(
        "identity.security.self_password_change", "No puede pedirse a sí mismo el cambio de contraseña. Hágalo desde «Mi cuenta».");

    public static readonly Error UserInactive = Error.Conflict(
        "identity.security.user_inactive", "La cuenta está bloqueada. Desbloquéela antes de pedir el cambio de contraseña.");

    public static Error ExportRateLimited(int retryAfterSeconds) => Error.TooManyRequests(
        "identity.audit.export_rate_limited", "Exportó la auditoría hace muy poco. Espere un momento e inténtelo de nuevo.", retryAfterSeconds);
}
