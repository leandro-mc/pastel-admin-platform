namespace Pastel.Agents;

/// <summary>Configuración (sección <c>Agents</c>). Los valores por omisión son los recomendados.</summary>
public sealed class AgentOptions
{
    public const string SectionName = "Agents";

    /// <summary>Vida del token de acceso. Corta: el agente lo renueva sin intervención de la persona.</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Vida del token de renovación (se rota en cada uso; un uso repetido revoca la concesión).</summary>
    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>Vida máxima de una concesión; pasada, la persona debe aprobar de nuevo.</summary>
    public int GrantMaxDays { get; set; } = 180;

    /// <summary>Vida del código de autorización (un solo uso).</summary>
    public int CodeSeconds { get; set; } = 60;

    /// <summary>Peticiones MCP por minuto y por concesión.</summary>
    public int RequestsPerMinute { get; set; } = 120;

    /// <summary>Herramientas «pesadas» (las que gastan la IA del propietario) por minuto y por concesión.</summary>
    public int HeavyCallsPerMinute { get; set; } = 10;

    /// <summary>
    /// Orígenes de navegador con permiso para llamar a los endpoints de agentes (CORS y validación de <c>Origin</c>, como exige
    /// la especificación). El origen público de Pastel y <c>localhost</c> siempre se aceptan. Las peticiones sin <c>Origin</c>
    /// (la mayoría de los clientes) no se ven afectadas.
    /// </summary>
    public string[] AllowedOrigins { get; set; } = ["https://claude.ai", "https://claude.com"];
}
