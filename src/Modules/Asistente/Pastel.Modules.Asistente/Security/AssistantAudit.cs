using Microsoft.Extensions.Logging;
using Pastel.Platform.Auditing;

namespace Pastel.Modules.Asistente.Security;

/// <summary>
/// Auditoría del asistente (<c>assistant.tool.executed|denied|confirmed|rejected</c>): quién, qué herramienta, de qué app, a qué nivel y con
/// qué resultado. <b>Nunca</b> argumentos ni contenido (lo que la persona escribió o lo que devolvió la herramienta). Un fallo al auditar
/// no interrumpe el turno (ya se registra en el log técnico), igual que la actividad de los agentes MCP.
/// </summary>
internal sealed class AssistantAudit(IAuditTrail audit, ILogger<AssistantAudit> logger)
{
    public const string Executed = "assistant.tool.executed";
    public const string Denied = "assistant.tool.denied";
    public const string Confirmed = "assistant.tool.confirmed";
    public const string Rejected = "assistant.tool.rejected";

    public async Task RecordAsync(string action, Guid ownerId, string tool, string? app, string? scope, string outcome, string? errorCode)
    {
        try
        {
            await audit.WriteAsync(
                new AuditRecord(
                    action,
                    AsistentePermissions.Code,
                    ownerId,
                    Target: tool,
                    After: new { tool, app, scope, outcome, errorCode }),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo registrar la auditoría {Action} de la herramienta {Tool}", action, tool);
        }
    }
}
