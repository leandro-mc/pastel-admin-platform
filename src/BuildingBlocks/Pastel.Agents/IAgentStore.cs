namespace Pastel.Agents;

/// <summary>Cliente OAuth registrado dinámicamente (público: sin secreto; la seguridad la da PKCE y la aprobación de la persona).</summary>
public sealed record AgentClientInfo(string ClientId, string Name, IReadOnlyList<string> RedirectUris);

/// <summary>Lo que la persona aprobó, a la espera de canjearse por tokens.</summary>
public sealed record AgentCodeRequest(
    string ClientId, Guid UserId, string Module, IReadOnlyList<string> Scopes, string RedirectUri, string CodeChallenge, string Resource);

public sealed record AgentCodeData(
    Guid CodeId, string ClientId, Guid UserId, string Module, IReadOnlyList<string> Scopes, string RedirectUri, string CodeChallenge, string Resource);

public enum AgentCodeStatus
{
    Ok,
    Unknown,
    Expired,

    /// <summary>Ya se había canjeado: se revoca la concesión que salió de él.</summary>
    Replayed,
}

public sealed record AgentCodeConsumption(AgentCodeStatus Status, AgentCodeData? Data);

/// <summary>Par de tokens recién emitido. Solo viajan los hashes: el servicio de datos nunca ve un token en claro.</summary>
public sealed record AgentTokenSet(byte[] AccessHash, DateTimeOffset AccessExpiresAt, byte[] RefreshHash, DateTimeOffset RefreshExpiresAt);

public enum AgentRefreshStatus
{
    Ok,
    Invalid,

    /// <summary>Un token ya rotado volvió a usarse (posible robo): la concesión queda revocada.</summary>
    Reused,

    /// <summary>El cliente pidió un alcance mayor al concedido o un recurso distinto; el token no se gastó.</summary>
    ScopeNotGranted,
}

public sealed record AgentRefreshOutcome(AgentRefreshStatus Status, IReadOnlyList<string> Scopes, string Module);

/// <summary>
/// Agente autenticado por un token de acceso vigente, con la concesión y la cuenta válidas. <paramref name="TimeZoneId"/> es la zona IANA
/// que la persona dueña de la concesión eligió en «Mi cuenta», ya validada por quien la entrega (nula si no eligió una o no sirve); solo
/// se usa para formatear fechas («hoy»), nunca para autorizar.
/// </summary>
public sealed record AgentIdentity(
    Guid GrantId, Guid UserId, string UserName, string ClientId, string ClientName, string Module, IReadOnlyList<string> Scopes,
    string? TimeZoneId = null);

public sealed record AgentGrantView(
    Guid Id,
    string ClientName,
    string RedirectHost,
    string Module,
    IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset ExpiresAt,
    string Status,
    DateTimeOffset? RevokedAt,
    string? RevokedReason);

public sealed record AgentActivityEntry(Guid GrantId, string Tool, string Scope, string Outcome, string? ErrorCode, int DurationMs, string? Ip);

public sealed record AgentActivityView(DateTimeOffset At, string Tool, string Scope, string Outcome, string? ErrorCode, int DurationMs);

/// <summary>
/// Puerto de datos del acceso de agentes: lo implementa Identity (cuentas, tablas y auditoría). Pastel.Agents decide el
/// protocolo (PKCE, redirecciones, formatos, límites); este contrato solo guarda y consulta. Recibe hashes, nunca secretos.
/// </summary>
public interface IAgentStore
{
    Task<AgentClientInfo?> FindClientAsync(string clientId, CancellationToken cancellationToken);

    /// <summary>Registra un cliente; nulo si se alcanzó el tope de clientes sin usar.</summary>
    Task<AgentClientInfo?> RegisterClientAsync(string name, IReadOnlyList<string> redirectUris, CancellationToken cancellationToken);

    Task CreateCodeAsync(AgentCodeRequest request, byte[] codeHash, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    /// <summary>Marca el código como usado de forma atómica. Un código ya usado devuelve <see cref="AgentCodeStatus.Replayed"/> y revoca su concesión.</summary>
    Task<AgentCodeConsumption> ConsumeCodeAsync(byte[] codeHash, CancellationToken cancellationToken);

    /// <summary>Crea la concesión (reemplaza la vigente del mismo cliente, aplicación y persona) y sus primeros tokens; falso si la cuenta ya no está activa.</summary>
    Task<bool> IssueGrantAsync(AgentCodeData data, AgentTokenSet tokens, DateTimeOffset grantExpiresAt, CancellationToken cancellationToken);

    /// <summary>
    /// Rota el token de renovación. <paramref name="scopesAcceptable"/> recibe la aplicación y los niveles concedidos y se evalúa
    /// <b>antes</b> de gastar el token: pedir más de lo concedido o otro recurso no debe dejar al cliente sin su cadena de renovación.
    /// </summary>
    Task<AgentRefreshOutcome> RotateRefreshAsync(
        byte[] refreshHash, string clientId, AgentTokenSet tokens, Func<string, IReadOnlyList<string>, bool>? scopesAcceptable,
        CancellationToken cancellationToken);

    /// <summary>Revoca la concesión del token (de acceso o de renovación). Idempotente y sin revelar si existía.</summary>
    Task RevokeByTokenAsync(byte[] tokenHash, CancellationToken cancellationToken);

    /// <summary>Cuenta activa, concesión vigente y no revocada, cliente conocido y token vigente; si algo falla, nulo.</summary>
    Task<AgentIdentity?> AuthenticateAsync(byte[] accessHash, CancellationToken cancellationToken);

    Task RecordActivityAsync(AgentActivityEntry entry, CancellationToken cancellationToken);

    // Administración por la persona dueña: todo se filtra por su cuenta; lo ajeno responde como inexistente.
    Task<IReadOnlyList<AgentGrantView>> ListGrantsAsync(Guid userId, CancellationToken cancellationToken);

    Task<AgentGrantView?> UpdateScopesAsync(Guid userId, Guid grantId, IReadOnlyList<string> scopes, CancellationToken cancellationToken);

    Task<bool> RevokeGrantAsync(Guid userId, Guid grantId, CancellationToken cancellationToken);

    /// <summary>Actividad más reciente primero; nulo si la concesión no es de la persona.</summary>
    Task<IReadOnlyList<AgentActivityView>?> ListActivityAsync(Guid userId, Guid grantId, int limit, CancellationToken cancellationToken);
}
