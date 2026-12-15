namespace Pastel.Modules.Identity.Security;

/// <summary>Cuánto merece mirarse un evento de auditoría. Solo orienta a quien administra; no cambia nada del evento.</summary>
internal enum AuditSeverity
{
    /// <summary>Rutina: renovaciones de sesión, ingresos y cierres normales.</summary>
    Low = 0,

    /// <summary>Un cambio administrativo o una denegación que conviene conocer.</summary>
    Medium = 1,

    /// <summary>Un cambio de privilegios o un intento por encima de ellos.</summary>
    High = 2,

    /// <summary>Posible robo de sesión o restauración de la cuenta de arranque.</summary>
    Critical = 3,
}

/// <summary>
/// Catálogo de acciones de auditoría de Workspace: su gravedad y sus categorías de filtro. Una acción desconocida es de gravedad baja
/// y no tiene categoría (no se oculta: sale en «Todos»). Las categorías agrupan por prefijo para que un evento nuevo caiga donde corresponde.
/// </summary>
internal static class AuditActions
{
    public const string LoginFailed = "auth.login.failed";
    public const string LoginDenied = "auth.login.denied";
    public const string RefreshReuseDetected = "auth.refresh.reuse-detected";
    public const string AgentReuseDetected = "agent.grant.reuse_detected";
    public const string PrivilegeDenied = "identity.privilege.denied";
    public const string AccessDenied = "auth.access.denied";
    public const string SessionRevoked = "admin.session.revoked";
    public const string SessionsRevokedAll = "admin.session.revoked-all";
    public const string AgentRevokedByAdmin = "admin.agent.revoked";
    public const string PasswordChangeRequired = "admin.user.password-change-required";
    public const string AuditExported = "admin.audit.exported";

    /// <summary>Eventos que se repiten solos, sin que nadie haga nada: ocultarlos deja ver lo importante.</summary>
    public static IReadOnlyList<string> Routine { get; } = ["auth.refresh.succeeded", "auth.refresh.grace-reused"];

    public const string CategoryAccess = "access";
    public const string CategorySession = "session";
    public const string CategoryAdmin = "admin";
    public const string CategoryPrivilege = "privilege";
    public const string CategoryAgents = "agents";

    public static IReadOnlyList<string> Categories { get; } =
        [CategoryAccess, CategorySession, CategoryAdmin, CategoryPrivilege, CategoryAgents];

    /// <summary>Prefijos de acción de cada categoría. Se comparan con <c>StartsWith</c> en la base.</summary>
    public static IReadOnlyList<string>? PrefixesOf(string category) => category switch
    {
        CategoryAccess => ["auth.login.", "auth.logout", "auth.google.", "auth.register", "auth.password-reset.", "auth.app.", "user.password."],
        CategorySession => ["auth.refresh."],
        CategoryAdmin => ["admin."],
        CategoryPrivilege => ["identity.privilege.", "identity.bootstrap.", "auth.access.denied"],
        CategoryAgents => ["agent."],
        _ => null,
    };

    private static readonly Dictionary<string, AuditSeverity> Known = new(StringComparer.Ordinal)
    {
        [RefreshReuseDetected] = AuditSeverity.Critical,
        [AgentReuseDetected] = AuditSeverity.Critical,
        ["identity.bootstrap.admin_restored"] = AuditSeverity.Critical,
        ["identity.bootstrap.owner_restored"] = AuditSeverity.Critical,

        [PrivilegeDenied] = AuditSeverity.High,
        ["identity.bootstrap.admin_lockout_cleared"] = AuditSeverity.High,
        ["identity.bootstrap.admin_created"] = AuditSeverity.High,
        ["admin.user.roles-updated"] = AuditSeverity.High,
        ["admin.user.permissions-updated"] = AuditSeverity.High,
        ["admin.user.app-roles-updated"] = AuditSeverity.High,
        ["admin.user.password-reset"] = AuditSeverity.High,
        ["admin.user.blocked"] = AuditSeverity.High,
        ["admin.role.permissions-updated"] = AuditSeverity.High,
        ["admin.module.disabled"] = AuditSeverity.High,
        [SessionsRevokedAll] = AuditSeverity.High,

        ["admin.user.created"] = AuditSeverity.Medium,
        ["admin.user.unblocked"] = AuditSeverity.Medium,
        ["admin.role.created"] = AuditSeverity.Medium,
        ["admin.module.enabled"] = AuditSeverity.Medium,
        [SessionRevoked] = AuditSeverity.Medium,
        [AgentRevokedByAdmin] = AuditSeverity.Medium,
        [PasswordChangeRequired] = AuditSeverity.Medium,
        [AuditExported] = AuditSeverity.Medium,
        ["agent.authorize.denied"] = AuditSeverity.Medium,
        ["auth.google.linked"] = AuditSeverity.Medium,
        ["auth.google.denied"] = AuditSeverity.Medium,
        ["auth.password-reset.completed"] = AuditSeverity.Medium,
    };

    public static AuditSeverity SeverityOf(string action) =>
        Known.TryGetValue(action, out var severity) ? severity : AuditSeverity.Low;

    /// <summary>Acciones de gravedad media o mayor: lo que el panel muestra como «eventos de seguridad recientes».</summary>
    public static IReadOnlyList<string> Notable { get; } =
        [.. Known.Where(x => x.Value >= AuditSeverity.Medium).Select(x => x.Key).Order(StringComparer.Ordinal)];

    /// <summary>Acciones conocidas con al menos esa gravedad.</summary>
    public static IEnumerable<string> AtLeast(AuditSeverity minimum) =>
        Known.Where(x => x.Value >= minimum).Select(x => x.Key);

    public static string SeverityName(AuditSeverity severity) => severity switch
    {
        AuditSeverity.Critical => "critical",
        AuditSeverity.High => "high",
        AuditSeverity.Medium => "medium",
        _ => "low",
    };
}
