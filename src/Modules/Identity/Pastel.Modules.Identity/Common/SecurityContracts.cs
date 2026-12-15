namespace Pastel.Modules.Identity.Common;

// Contratos JSON del panel y de Seguridad de Workspace. Solo agregados y datos que la pantalla necesita: sin hashes, tokens ni claves.

/// <summary>
/// Respuesta de <c>GET /api/admin/overview</c>. Cada sección llega solo si quien consulta tiene el permiso de su fuente
/// (personas: <c>settings.users.read</c>; seguridad, agentes y postura: <c>settings.security.read</c>; eventos: <c>settings.audit.read</c>);
/// si no, es <c>null</c>. La salud del sistema sale con solo el permiso del panel.
/// </summary>
internal sealed record OverviewResponse(
    DateTimeOffset GeneratedAt,
    OverviewPeople? People,
    OverviewSecurity? Security,
    OverviewAgents? Agents,
    PostureSummary? Posture,
    IReadOnlyList<OverviewEvent>? Events,
    OverviewHealth Health);

internal sealed record OverviewPeople(
    int Total, int Active, int Blocked, int LockedNow, int MustChangePassword, int WithoutRoles, int WithGoogle,
    int NewLast7Days, int NewLast30Days, int Owners, int Administrators, int OtherPrivileged);

internal sealed record DayCount(DateTimeOffset From, int Count);

internal sealed record OverviewSecurity(
    int ActiveSessions, int PeopleWithSessions, int FailedLogins24h, int FailedLogins7d, IReadOnlyList<DayCount> FailedLoginsByDay,
    int LockedAccounts, int RefreshReuse7d, int PrivilegeDenied7d);

internal sealed record OverviewAgents(int ActiveGrants, int ActiveClients, DateTimeOffset? LastUsedAt, int Calls7d, int Failed7d);

internal sealed record PostureSummary(int Critical, int High, int Medium, int Low, int Ok, int Info);

/// <summary>Un evento de auditoría reciente y de gravedad media o mayor. El correo de quien actuó es el de la cuenta, no del detalle.</summary>
internal sealed record OverviewEvent(long Id, string Action, string Severity, string? ActorEmail, string? Target, DateTimeOffset At);

internal sealed record OverviewModuleHealth(
    string Code, string Name, bool Enabled, int? AppliedMigrations, int? PendingMigrations, string? LastMigration, string Status);

/// <summary>Estado del sistema: <c>ok</c> si cada módulo responde y no tiene migraciones pendientes; <c>degraded</c> en otro caso.</summary>
internal sealed record OverviewHealth(
    string Status, string Version, string? Revision, string Environment, DateTimeOffset StartedAt, string Runtime,
    IReadOnlyList<OverviewModuleHealth> Modules);

// Postura

internal sealed record PostureCheckView(
    string Id, string Area, string Outcome, string Severity, string Title, string Detail, string? Action, string? Link);

internal sealed record PostureResponse(DateTimeOffset GeneratedAt, PostureSummary Summary, IReadOnlyList<PostureCheckView> Checks);

// Sesiones

/// <summary>Una sesión activa. <c>Id</c> es el de la sesión (no un secreto); <c>IsCurrent</c> es la sesión de quien consulta.</summary>
internal sealed record SecuritySession(
    Guid Id, Guid UserId, string DisplayName, string Email, IReadOnlyList<string> Roles, DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt, string? Ip, bool IsCurrent, int PersonSessions);

internal sealed record RevokeSessionsResponse(int SessionsClosed, int AgentConnectionsRevoked);

// Agentes

internal sealed record SecurityAgent(
    Guid Id, string ClientName, string? Host, string Module, IReadOnlyList<string> Scopes, Guid UserId, string DisplayName, string Email,
    DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, string? RevokedReason,
    string Status, int Calls7d, int Failed7d);

// Cuentas

internal sealed record SecurityAccount(
    Guid Id, string DisplayName, string Email, bool IsActive, IReadOnlyList<string> Roles, bool IsOwner, bool IsAdministrator,
    int DirectGrants, bool MustChangePassword, bool HasPassword, DateTimeOffset? LockoutEnd, DateTimeOffset? LastActivityAt,
    DateTimeOffset CreatedAt, int ActiveSessions, bool Inactive);

// Auditoría

internal sealed record AuditStatsResponse(int RetentionDays, DateTimeOffset? OldestEventAt, int ExportLimit);
