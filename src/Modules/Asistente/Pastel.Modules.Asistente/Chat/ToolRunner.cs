using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Agents;
using Pastel.Modules.Asistente.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Resultado de ejecutar (o negar) una llamada: lo que ve el modelo, lo que ve la persona y el rastro.</summary>
internal sealed record ToolRun(string Status, string ModelText, string Summary, string? UndoId, string? ErrorCode, bool NeedsConfirmation = false);

/// <summary>
/// Contexto de un turno: la persona, la conversación y lo que el turno puede usar. El motor no toca HTTP.
/// <paramref name="TimeZoneId"/> es la zona que la persona eligió en «Mi cuenta» (nulo o inválida: Costa Rica); define su «hoy».
/// </summary>
internal sealed record TurnContext(
    Guid OwnerId, Domain.Conversation Conversation, string PersonName, Microsoft.Extensions.AI.IChatClient Client,
    ICatalogSource Catalogs, string? TimeZoneId = null);

/// <summary>
/// Ejecuta UNA llamada contra el catálogo: límite de herramientas pesadas, tiempo máximo (no atado a la desconexión: una escritura a medias es
/// peor que una terminada), recorte del resultado con aviso, resumen para la persona, <c>undoId</c> y auditoría sin contenido.
/// </summary>
internal sealed class ToolRunner(
    AssistantAudit audit, AssistantLimiter limiter, IClock clock, IOptions<AsistenteOptions> options, ILogger<ToolRunner> logger)
{
    public const string ConfirmationRequiredCode = "assistant.confirmation_required";
    private const int SummaryChars = 300;
    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(90);

    public Task<ToolRun> RunAsync(TurnContext ctx, ToolDescriptor tool, string name, string argumentsJson, bool confirmed) =>
        RunAsync(ctx.OwnerId, ctx.Catalogs, tool, name, argumentsJson, confirmed);

    public async Task<ToolRun> RunAsync(Guid ownerId, ICatalogSource catalogs, ToolDescriptor tool, string name, string argumentsJson, bool confirmed)
    {
        if (tool.Heavy && !limiter.TryAcquire(ownerId, LimitKind.HeavyCall, options.Value.HeavyCallsPerMinute, clock.UtcNow))
        {
            const string text = "Se alcanzó el límite por minuto de herramientas que consumen IA. Espera un momento antes de volver a intentarlo.";
            await audit.RecordAsync(AssistantAudit.Denied, ownerId, name, tool.Module, tool.Scope, ToolStatus.Denied, AsistenteErrors.RateLimited.Code);
            return new ToolRun(ToolStatus.Denied, text, text, null, AsistenteErrors.RateLimited.Code);
        }

        AssistantToolResult result;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            using var timeout = new CancellationTokenSource(ToolTimeout);
            await using var lease = catalogs.Begin();
            result = await lease.Catalog.InvokeAsync(ownerId, name, document.RootElement.Clone(), confirmed, lease.Services, timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló la herramienta {Tool} del asistente", name);
            result = new AssistantToolResult(
                AssistantToolOutcome.Error, "La herramienta falló. Inténtalo de nuevo; si persiste, dile a la persona que no pudo completarse.", "agents.tool.failed");
        }

        if (!confirmed && result.Outcome == AssistantToolOutcome.Denied && result.ErrorCode == ConfirmationRequiredCode)
        {
            return new ToolRun(ToolStatus.PendingConfirmation, string.Empty, string.Empty, null, result.ErrorCode, NeedsConfirmation: true);
        }

        var status = result.Outcome switch
        {
            AssistantToolOutcome.Ok => ToolStatus.Ok,
            AssistantToolOutcome.Error => ToolStatus.Error,
            _ => ToolStatus.Denied,
        };
        var undoId = status == ToolStatus.Ok && tool.UndoTool is not null ? ToolDescriptors.FindUndoId(result.Text) : null;
        var action = status == ToolStatus.Denied ? AssistantAudit.Denied : confirmed ? AssistantAudit.Confirmed : AssistantAudit.Executed;
        await audit.RecordAsync(action, ownerId, name, tool.Module, tool.Scope, status, result.ErrorCode);
        return new ToolRun(status, Truncate(result.Text, options.Value.MaxToolResultChars), Summarize(result), undoId, result.ErrorCode);
    }

    public Task AuditAsync(string action, TurnContext ctx, string name, ToolDescriptor tool, string outcome, string? errorCode) =>
        audit.RecordAsync(action, ctx.OwnerId, name, tool.Module, tool.Scope, outcome, errorCode);

    public Task AuditDeniedAsync(TurnContext ctx, string name, ToolDescriptor tool, string errorCode) =>
        AuditAsync(AssistantAudit.Denied, ctx, name, tool, ToolStatus.Denied, errorCode);

    /// <summary>Recorta lo que ve el modelo con un aviso explícito de que faltó información.</summary>
    public static string Truncate(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var cut = max > 0 && char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..cut]
            + $"\n\n[Resultado recortado: se muestran los primeros {cut} de {text.Length} caracteres. Pide menos datos (filtros o una página más pequeña) para ver el resto.]";
    }

    /// <summary>Resumen para la persona (≤ 300 caracteres): el mensaje del error si falló; si no, el comienzo del resultado.</summary>
    public static string Summarize(AssistantToolResult result)
    {
        var text = result.Text;
        if (result.Outcome != AssistantToolOutcome.Ok)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
                    && error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                {
                    text = message.GetString() ?? text;
                }
            }
            catch (JsonException)
            {
            }
        }

        var compact = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return compact.Length <= SummaryChars ? compact : compact[..(char.IsHighSurrogate(compact[SummaryChars - 2]) ? SummaryChars - 2 : SummaryChars - 1)] + "…";
    }
}
