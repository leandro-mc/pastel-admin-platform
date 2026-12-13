namespace Pastel.Modules.Identity.Domain;

/// <summary>Cliente OAuth (un agente o su aplicación) registrado dinámicamente. Público: sin secreto.</summary>
internal sealed class AgentClient
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Identificador público que el cliente presenta (<c>pastel_…</c>).</summary>
    public required string ClientId { get; set; }

    public required string Name { get; set; }
    public required string[] RedirectUris { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Primera vez que una persona llegó a aprobarlo. Los registros que nunca se usan se borran al día siguiente.</summary>
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>Aprobación de una persona esperando su canje. Vive segundos; solo guarda el hash del código.</summary>
internal sealed class AgentAuthCode
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required byte[] CodeHash { get; set; }
    public Guid ClientRowId { get; set; }
    public AgentClient Client { get; set; } = null!;
    public Guid UserId { get; set; }
    public required string Module { get; set; }
    public required string[] Scopes { get; set; }
    public required string RedirectUri { get; set; }
    public required string CodeChallenge { get; set; }
    public required string Resource { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }

    /// <summary>Concesión que salió de este código: si el código se repite, se revoca.</summary>
    public Guid? GrantId { get; set; }
}

/// <summary>Lo que una persona autorizó a un agente en una aplicación: niveles, vigencia y estado.</summary>
internal sealed class AgentGrant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ClientRowId { get; set; }
    public AgentClient Client { get; set; } = null!;
    public required string Module { get; set; }
    public required string[] Scopes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
    public List<AgentToken> Tokens { get; set; } = [];
}

/// <summary>Token de acceso (<see cref="AgentTokenKinds.Access"/>) o de renovación (<see cref="AgentTokenKinds.Refresh"/>). Solo su hash.</summary>
internal sealed class AgentToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid GrantId { get; set; }
    public AgentGrant Grant { get; set; } = null!;
    public required string Kind { get; set; }
    public required byte[] TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Renovación ya consumida (rotada). Si vuelve a presentarse, se sospecha robo.</summary>
    public DateTimeOffset? UsedAt { get; set; }
}

internal static class AgentTokenKinds
{
    public const string Access = "A";
    public const string Refresh = "R";
}

/// <summary>Una llamada de un agente (herramienta, nivel y resultado). No guarda el contenido de lo leído ni lo escrito.</summary>
internal sealed class AgentActivity
{
    public long Id { get; set; }
    public Guid GrantId { get; set; }
    public AgentGrant Grant { get; set; } = null!;
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public required string Tool { get; set; }
    public required string Scope { get; set; }
    public required string Outcome { get; set; }
    public string? ErrorCode { get; set; }
    public int DurationMs { get; set; }
    public string? Ip { get; set; }
}
