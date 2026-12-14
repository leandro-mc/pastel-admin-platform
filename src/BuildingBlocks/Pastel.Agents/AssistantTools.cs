using System.Text.Json;

namespace Pastel.Agents;

/// <summary>
/// Una herramienta de una app tal como la ve el asistente integrado de Pastel (el chat dentro de la plataforma). Es la misma
/// herramienta que se sirve por MCP: mismo manejador, mismas validaciones y mismo aislamiento por persona; cambia solo la puerta.
/// </summary>
/// <param name="Name">Nombre único y estable, p. ej. <c>brisa_create_task</c> (solo letras, dígitos, <c>_</c> y <c>-</c>; ≤ 64).</param>
/// <param name="Description">Descripción para el modelo, tal como la declara la herramienta.</param>
/// <param name="Module">Código de la app (<c>brisa</c>).</param>
/// <param name="Scope">Nivel: <see cref="AgentScope.Read"/>, <see cref="AgentScope.Write"/> o <see cref="AgentScope.Delete"/>.</param>
/// <param name="Heavy">Gasta una cuota externa (p. ej. la IA propia de Huella): límite de frecuencia más estricto.</param>
/// <param name="RequiresConfirmation">Verdadero si <see cref="Scope"/> es «eliminar» o la herramienta es de alto impacto: nunca se ejecuta sin confirmación.</param>
/// <param name="Permission">Permiso funcional exacto que exige (además del acceso a la app), si lo declara.</param>
/// <param name="UndoTool">Herramienta que la revierte (recibe <c>undoId</c>), si existe.</param>
/// <param name="InputSchema">Esquema JSON de los argumentos.</param>
public sealed record AssistantToolInfo(
    string Name,
    string Description,
    string Module,
    string Scope,
    bool Heavy,
    bool RequiresConfirmation,
    string? Permission,
    string? UndoTool,
    JsonElement InputSchema);

public enum AssistantToolOutcome
{
    /// <summary>La herramienta se ejecutó y respondió sin error.</summary>
    Ok,

    /// <summary>La herramienta se ejecutó y devolvió un error de negocio (el modelo puede leerlo y corregir).</summary>
    Error,

    /// <summary>No se ejecutó: falta permiso o confirmación, o la herramienta no está disponible para esta persona.</summary>
    Denied,

    /// <summary>No existe una herramienta con ese nombre.</summary>
    Unknown,
}

/// <param name="Text">Texto que se devuelve al modelo (JSON de la herramienta o mensaje de error); nunca una pila ni detalles internos.</param>
/// <param name="ErrorCode">Código estable (<c>agents.permission.missing</c>, <c>assistant.confirmation_required</c>, <c>brisa.task.not_found</c>…), si hubo error o negación.</param>
public sealed record AssistantToolResult(AssistantToolOutcome Outcome, string Text, string? ErrorCode = null);

/// <summary>
/// Catálogo de herramientas de agente para uso <b>dentro del proceso</b> (el asistente integrado), con la sesión de la persona
/// que escribe en el chat. Lo implementa <c>Pastel.Agents</c> a partir de las clases registradas con <c>AddAgentTools</c>; el módulo
/// Asistente solo lo consume. Deniega por defecto y vuelve a comprobar el permiso en cada llamada (como <c>AgentGateway</c>).
/// </summary>
public interface IAssistantToolCatalog
{
    /// <summary>Apps con herramientas registradas en este proceso (puede faltar alguna si se despliega un subconjunto de módulos).</summary>
    IReadOnlyList<AgentModuleDefinition> Modules { get; }

    /// <summary>Apps de <see cref="Modules"/> a las que la persona tiene acceso ahora (permiso de acceso vigente).</summary>
    Task<IReadOnlyList<AgentModuleDefinition>> AccessibleModulesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Herramientas de las apps indicadas que la persona puede ejecutar ahora (acceso a la app y permiso exacto de la herramienta).
    /// Una app sin acceso no aporta nada; un código desconocido se ignora.
    /// </summary>
    Task<IReadOnlyList<AssistantToolInfo>> VisibleToolsAsync(
        Guid userId, IReadOnlyCollection<string> modules, CancellationToken cancellationToken);

    /// <summary>Metadatos de una herramienta por nombre (sin comprobar permisos), o <see langword="null"/>.</summary>
    AssistantToolInfo? Find(string name);

    /// <summary>
    /// Ejecuta una herramienta como la persona <paramref name="userId"/>, que debe ser la misma de <c>ICurrentUser</c> en
    /// <paramref name="requestServices"/> (si no, se niega). Se niega sin ejecutar si falta el permiso vigente o si la herramienta
    /// exige confirmación y <paramref name="confirmed"/> es falso. Los errores internos no se propagan: vuelven como
    /// <see cref="AssistantToolOutcome.Error"/> con un mensaje genérico.
    /// </summary>
    Task<AssistantToolResult> InvokeAsync(
        Guid userId,
        string name,
        JsonElement arguments,
        bool confirmed,
        IServiceProvider requestServices,
        CancellationToken cancellationToken);
}
