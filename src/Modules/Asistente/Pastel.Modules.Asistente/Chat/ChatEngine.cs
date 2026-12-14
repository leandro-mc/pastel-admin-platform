using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Agents;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Providers;
using Pastel.Modules.Asistente.Security;
using Pastel.Platform.Errors;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Estado mutable de un turno (puede abarcar varios pasos y, con confirmaciones, varias peticiones).</summary>
internal sealed class TurnState(Guid messageId, bool reuseMessageIdForNextRow, IEnumerable<string> activeModules, IEnumerable<string> usedCallIds)
{
    private bool _reuse = reuseMessageIdForNextRow;

    /// <summary>Id del mensaje del asistente que ve la persona (el de la primera fila de su tramo).</summary>
    public Guid MessageId { get; } = messageId;

    public HashSet<string> Active { get; } = [.. activeModules];

    public HashSet<string> UsedCallIds { get; } = [.. usedCallIds];

    public long InputTokens { get; set; }

    public long OutputTokens { get; set; }

    public int Requests { get; set; }

    public int ToolCalls { get; set; }

    public Guid NextAssistantRowId()
    {
        if (_reuse)
        {
            _reuse = false;
            return MessageId;
        }

        return Guid.CreateVersion7();
    }
}

/// <summary>
/// Bucle del agente (<c>MODULE.md</c> «Bucle del agente»): por pasos con tope, una llamada a la vez y en orden, confirmaciones impuestas por el
/// servidor, resultados tratados como datos, y todo lo completo se guarda aunque la persona cierre la conexión.
/// </summary>
internal sealed class ChatEngine(
    IChatStore store, ToolRunner tools, IClock clock, IOptions<AsistenteOptions> options, ILogger<ChatEngine> logger)
{
    private const int TitleChars = 60;
    private static readonly TimeZoneInfo CostaRica = ResolveZone();

    // ───────────────────────────── Turno nuevo ─────────────────────────────

    public async Task RunTurnAsync(TurnContext ctx, string userText, IChatEventSink sink, CancellationToken cancellationToken)
    {
        var rows = await store.GetMessagesAsync(ctx.OwnerId, ctx.Conversation.Id, CancellationToken.None);
        var state = NewState(ctx, Guid.CreateVersion7(), reuse: true, rows);
        await sink.SendAsync("turn_start", new { conversationId = ctx.Conversation.Id, messageId = state.MessageId });

        await FinishAsync(ctx, state, sink, async () =>
        {
            await ResolveActionsAsync(ctx, sink, includeOpen: true);
            await store.AppendAsync(
                ctx.OwnerId, ctx.Conversation.Id,
                [new StoredMessage { Role = MessageRoles.User, ContentJson = MessageContent.Text(userText) }],
                clock.UtcNow, CancellationToken.None);
            if (ctx.Conversation.Title.Length == 0)
            {
                var title = Title(userText);
                await store.SetTitleAsync(ctx.OwnerId, ctx.Conversation.Id, title, CancellationToken.None);
                await sink.SendAsync("title", new { title });
            }

            return await RunLoopAsync(ctx, state, sink, cancellationToken);
        });
    }

    // ───────────────────────────── Continuación tras decidir ─────────────────────────────

    /// <summary>
    /// Tras una decisión: ejecuta (aprobada) o cancela la acción, cierra las que vencieron y, si ya no queda ninguna pendiente, el turno
    /// sigue en este mismo flujo. <paramref name="messageId"/> es el id del mensaje del asistente al que pertenece la llamada.
    /// </summary>
    public async Task RunDecisionAsync(
        TurnContext ctx, PendingAction action, bool approve, Guid messageId, IChatEventSink sink, CancellationToken cancellationToken)
    {
        var rows = await store.GetMessagesAsync(ctx.OwnerId, ctx.Conversation.Id, CancellationToken.None);
        var state = NewState(ctx, messageId, reuse: false, rows);
        await sink.SendAsync("turn_start", new { conversationId = ctx.Conversation.Id, messageId });

        await FinishAsync(ctx, state, sink, async () =>
        {
            await ApplyDecisionAsync(ctx, state, action, approve, sink);
            await ResolveActionsAsync(ctx, sink, includeOpen: false);
            var open = await OpenActionsAsync(ctx);
            return open > 0 ? "pending_confirmation" : await RunLoopAsync(ctx, state, sink, cancellationToken);
        });
    }

    // ───────────────────────────── Bucle ─────────────────────────────

    private async Task<string> RunLoopAsync(TurnContext ctx, TurnState state, IChatEventSink sink, CancellationToken ct)
    {
        var max = options.Value.MaxToolStepsPerTurn;
        for (var step = 1; step <= max; step++)
        {
            ct.ThrowIfCancellationRequested();
            await using var lease = ctx.Catalogs.Begin();
            var plan = await ToolPlanner.PlanAsync(lease.Catalog, ctx.OwnerId, ctx.Conversation.Scope, state.Active, ct);
            var history = HistoryBuilder.Build(
                await store.GetMessagesAsync(ctx.OwnerId, ctx.Conversation.Id, ct), HistoryBuilder.BudgetChars(options.Value.HistoryTokenBudget));
            var chatOptions = new ChatOptions
            {
                Instructions = SystemPrompt.Build(PromptFor(ctx, plan)),
                Tools = [.. plan.Declarations],
                MaxOutputTokens = options.Value.MaxOutputTokens,
            };

            var step_ = new StepAccumulator(state.UsedCallIds);
            state.Requests++;
            try
            {
                await foreach (var update in ctx.Client.GetStreamingResponseAsync(history, chatOptions, ct))
                {
                    foreach (var content in update.Contents)
                    {
                        var delta = step_.Add(content);
                        if (delta.Length > 0)
                        {
                            await sink.SendAsync("text_delta", new { messageId = state.MessageId, text = delta });
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Lo que se alcanzó a escribir queda guardado (sin llamadas: una llamada de un paso fallido no se ejecuta ni se guarda).
                await SavePartialTextAsync(ctx, state, step_);
                state.InputTokens += step_.InputTokens;
                state.OutputTokens += step_.OutputTokens;
                throw;
            }

            state.InputTokens += step_.InputTokens;
            state.OutputTokens += step_.OutputTokens;
            if (step_.Contents.Count == 0)
            {
                return "end";
            }

            var assistantId = state.NextAssistantRowId();
            await store.AppendAsync(
                ctx.OwnerId, ctx.Conversation.Id,
                [new StoredMessage { Id = assistantId, Role = MessageRoles.Assistant, ContentJson = MessageContent.Serialize(step_.Contents) }],
                clock.UtcNow, CancellationToken.None);
            if (step_.Calls.Count == 0)
            {
                return "end";
            }

            var pending = 0;
            for (var i = 0; i < step_.Calls.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    await InterruptAsync(ctx, step_.Calls.Skip(i), sink);
                    return "cancelled";
                }

                if (await ProcessCallAsync(ctx, state, lease.Catalog, assistantId, plan, step_.Calls[i], sink) == ToolStatus.PendingConfirmation)
                {
                    pending++;
                }
            }

            if (pending > 0)
            {
                return "pending_confirmation";
            }

            if (step == max)
            {
                var notice = $"Llegué al límite de {max} pasos con herramientas en este turno y me detuve. Dime si quieres que continúe.";
                await sink.SendAsync("text_delta", new { messageId = state.MessageId, text = notice });
                await store.AppendAsync(
                    ctx.OwnerId, ctx.Conversation.Id,
                    [new StoredMessage { Role = MessageRoles.Assistant, ContentJson = MessageContent.Text(notice) }],
                    clock.UtcNow, CancellationToken.None);
                return "step_limit";
            }
        }

        return "end";
    }

    private async Task<string> ProcessCallAsync(
        TurnContext ctx, TurnState state, IAssistantToolCatalog catalog, Guid assistantRowId, StepPlan plan, FunctionCallContent call, IChatEventSink sink)
    {
        var argumentsJson = ToolDescriptors.ArgumentsJson(call);
        var tool = ToolDescriptors.Describe(call.Name, argumentsJson, catalog.Find);
        state.ToolCalls++;
        await sink.SendAsync("tool_call", new
        {
            toolCallId = call.CallId,
            name = call.Name,
            label = tool.Label,
            module = tool.Module,
            scope = tool.Scope,
            arguments = ArgumentsDisplay.From(argumentsJson),
        });

        ToolRun run;
        if (call.Name == InternalTools.LoadApp)
        {
            run = await LoadAppAsync(ctx, state, catalog, plan, argumentsJson);
        }
        else if (plan.Visible.All(t => t.Name != call.Name))
        {
            // El nombre no está en lo que la persona puede usar ahora: se niega sin ejecutar (el modelo pudo inventarlo o haber perdido el permiso).
            const string text = "Esta herramienta no está disponible en esta conversación o la persona no tiene permiso para usarla. No la vuelvas a intentar.";
            run = new ToolRun(ToolStatus.Denied, text, text, null, "assistant.tool.not_available");
            await tools.AuditDeniedAsync(ctx, call.Name, tool, run.ErrorCode!);
        }
        else if (tool.RequiresConfirmation)
        {
            return await CreatePendingAsync(ctx, assistantRowId, call, tool, argumentsJson, sink);
        }
        else
        {
            run = await tools.RunAsync(ctx, tool, call.Name, argumentsJson, confirmed: false);
            if (run.NeedsConfirmation)
            {
                // El catálogo exige confirmar aunque la lista no lo marcara: manda el catálogo.
                return await CreatePendingAsync(ctx, assistantRowId, call, tool, argumentsJson, sink);
            }
        }

        await SaveResultAsync(ctx, call.CallId, call.Name, run, null);
        await sink.SendAsync("tool_result", new { toolCallId = call.CallId, outcome = run.Status, summary = run.Summary, undoAvailable = run.UndoId is not null });
        return run.Status;
    }

    private async Task<ToolRun> LoadAppAsync(TurnContext ctx, TurnState state, IAssistantToolCatalog catalog, StepPlan plan, string argumentsJson)
    {
        string? code = null;
        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            code = document.RootElement.TryGetProperty("app", out var app) && app.ValueKind == JsonValueKind.String ? app.GetString() : null;
        }
        catch (JsonException)
        {
        }

        if (!plan.CanLoadApps || code is null || plan.Accessible.FirstOrDefault(m => m.Code == code) is not { } module)
        {
            const string denied = "Esa app no existe o la persona no tiene acceso a ella. Usa solo los códigos de la lista de apps disponibles.";
            return new ToolRun(ToolStatus.Denied, denied, denied, null, "assistant.app.not_available");
        }

        if (state.Active.Add(code))
        {
            await store.SetActiveModulesAsync(ctx.OwnerId, ctx.Conversation.Id, JsonSerializer.Serialize(state.Active.Order()), CancellationToken.None);
        }

        var available = await catalog.VisibleToolsAsync(ctx.OwnerId, [code], CancellationToken.None);
        var text = $"App «{module.Name}» activada. Herramientas disponibles desde el próximo paso: {string.Join(", ", available.Select(t => t.Name))}.";
        return new ToolRun(ToolStatus.Ok, text, $"Se activó la app {module.Name}.", null, null);
    }

    // ───────────────────────────── Confirmaciones ─────────────────────────────

    private async Task<string> CreatePendingAsync(
        TurnContext ctx, Guid assistantRowId, FunctionCallContent call, ToolDescriptor tool, string argumentsJson, IChatEventSink sink)
    {
        var now = clock.UtcNow;
        var action = new PendingAction
        {
            OwnerId = ctx.OwnerId,
            ConversationId = ctx.Conversation.Id,
            MessageId = assistantRowId,
            ToolCallId = call.CallId,
            ToolName = call.Name,
            ArgumentsJson = argumentsJson,
            ArgumentsHash = Hash(argumentsJson),
            Status = ActionStatuses.Pending,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(options.Value.PendingActionMinutes),
        };
        await store.AddActionAsync(action, CancellationToken.None);
        await sink.SendAsync("confirmation_required", new
        {
            actionId = action.Id,
            toolCallId = call.CallId,
            name = call.Name,
            label = tool.Label,
            module = tool.Module,
            scope = tool.Scope,
            arguments = ArgumentsDisplay.From(argumentsJson),
            expiresAt = action.ExpiresAt,
        });
        return ToolStatus.PendingConfirmation;
    }

    private async Task ApplyDecisionAsync(TurnContext ctx, TurnState state, PendingAction action, bool approve, IChatEventSink sink)
    {
        await using var lease = ctx.Catalogs.Begin();
        var tool = ToolDescriptors.Describe(action.ToolName, action.ArgumentsJson, lease.Catalog.Find);
        ToolRun run;
        if (!approve)
        {
            const string text = "La persona canceló esta acción. No se ejecutó.";
            run = new ToolRun(ToolStatus.Rejected, text, "Cancelaste esta acción.", null, null);
            await tools.AuditAsync(AssistantAudit.Rejected, ctx, action.ToolName, tool, ToolStatus.Rejected, null);
        }
        else if (!tool.Known || !string.Equals(Hash(action.ArgumentsJson), action.ArgumentsHash, StringComparison.Ordinal))
        {
            // Herramienta que ya no existe o argumentos que no son los guardados: no se ejecuta nada.
            const string text = "Esta acción ya no se puede ejecutar. No se hizo ningún cambio.";
            run = new ToolRun(ToolStatus.Denied, text, text, null, "assistant.action.integrity");
            await tools.AuditDeniedAsync(ctx, action.ToolName, tool, run.ErrorCode!);
        }
        else
        {
            state.ToolCalls++;
            run = await tools.RunAsync(ctx, tool, action.ToolName, action.ArgumentsJson, confirmed: true);
            await store.SetActionStatusAsync(
                ctx.OwnerId, action.Id, run.Status == ToolStatus.Denied ? ActionStatuses.Approved : ActionStatuses.Executed, CancellationToken.None);
        }

        await SaveResultAsync(ctx, action.ToolCallId, action.ToolName, run, action.Id);
        if (approve)
        {
            await sink.SendAsync("tool_result", new { toolCallId = action.ToolCallId, outcome = run.Status, summary = run.Summary, undoAvailable = run.UndoId is not null });
        }

        await sink.SendAsync("action_resolved", new { actionId = action.Id, decision = approve ? "approve" : "reject", outcome = approve ? run.Status : (string?)null });
    }

    /// <summary>
    /// Cierra con un resultado explícito las acciones que ya no se pueden confirmar: las vencidas siempre y, si la persona siguió con otro
    /// mensaje, también las que esperaban (se cancelan: nada se ejecuta sin un clic).
    /// </summary>
    private async Task ResolveActionsAsync(TurnContext ctx, IChatEventSink sink, bool includeOpen)
    {
        var now = clock.UtcNow;
        var due = (await store.GetActionsAsync(ctx.OwnerId, ctx.Conversation.Id, CancellationToken.None))
            .Where(a => a.Status == ActionStatuses.Pending && (includeOpen || a.ExpiresAt <= now))
            .ToList();
        if (due.Count == 0)
        {
            return;
        }

        await using var lease = ctx.Catalogs.Begin();
        foreach (var action in due)
        {
            var expired = action.ExpiresAt <= now;
            if (!await store.TryTransitionAsync(ctx.OwnerId, action.Id, ActionStatuses.Pending, expired ? ActionStatuses.Expired : ActionStatuses.Rejected, now, CancellationToken.None))
            {
                continue;
            }

            var tool = ToolDescriptors.Describe(action.ToolName, action.ArgumentsJson, lease.Catalog.Find);
            var text = expired
                ? "La confirmación venció sin respuesta de la persona. No se ejecutó."
                : "La persona siguió con otro mensaje sin confirmar esta acción. No se ejecutó.";
            var run = new ToolRun(expired ? ToolStatus.Expired : ToolStatus.Rejected, text, expired ? "La confirmación venció." : "No se confirmó.", null, null);
            await SaveResultAsync(ctx, action.ToolCallId, action.ToolName, run, action.Id);
            if (!expired)
            {
                await tools.AuditAsync(AssistantAudit.Rejected, ctx, action.ToolName, tool, ToolStatus.Rejected, null);
            }

            await sink.SendAsync("action_resolved", new { actionId = action.Id, decision = expired ? "expired" : "reject" });
        }
    }

    private async Task<int> OpenActionsAsync(TurnContext ctx)
    {
        var now = clock.UtcNow;
        return (await store.GetActionsAsync(ctx.OwnerId, ctx.Conversation.Id, CancellationToken.None))
            .Count(a => a.Status == ActionStatuses.Pending && a.ExpiresAt > now);
    }

    // ───────────────────────────── Cierre ─────────────────────────────

    private async Task FinishAsync(TurnContext ctx, TurnState state, IChatEventSink sink, Func<Task<string>> body)
    {
        string stop;
        try
        {
            stop = await body();
        }
        catch (OperationCanceledException)
        {
            stop = "cancelled";
        }
        catch (ProviderException ex)
        {
            await sink.SendAsync("error", new { code = ProviderCode(ex.Code), message = ex.Message, retryAfterSeconds = ex.RetryAfterSeconds });
            stop = "error";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló un turno del asistente");
            await sink.SendAsync("error", new { code = PlatformErrors.Unexpected.Code, message = PlatformErrors.Unexpected.Message });
            stop = "error";
        }

        if (state.InputTokens > 0 || state.OutputTokens > 0)
        {
            await sink.SendAsync("usage", new { inputTokens = state.InputTokens, outputTokens = state.OutputTokens });
        }

        await RecordUsageAsync(ctx, state);

        var pending = 0;
        try
        {
            pending = await OpenActionsAsync(ctx);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo contar las acciones pendientes");
        }

        await sink.SendAsync("done", new { stopReason = stop, pendingActions = pending });
    }

    /// <summary>Suma lo del turno al consumo del día (UTC) de la persona; es informativo, así que un fallo se registra y no afecta al turno.</summary>
    private async Task RecordUsageAsync(TurnContext ctx, TurnState state)
    {
        if (state.Requests == 0 && state.ToolCalls == 0)
        {
            return;
        }

        try
        {
            await store.AddUsageAsync(
                ctx.OwnerId, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime), state.InputTokens, state.OutputTokens, state.Requests, state.ToolCalls, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo registrar el consumo del día del asistente");
        }
    }

    private async Task SavePartialTextAsync(TurnContext ctx, TurnState state, StepAccumulator step)
    {
        var text = step.Contents.OfType<TextContent>().Where(t => t.Text.Length > 0).ToList();
        if (text.Count == 0)
        {
            return;
        }

        await store.AppendAsync(
            ctx.OwnerId, ctx.Conversation.Id,
            [new StoredMessage { Id = state.NextAssistantRowId(), Role = MessageRoles.Assistant, ContentJson = MessageContent.Serialize(text) }],
            clock.UtcNow, CancellationToken.None);
    }

    private async Task InterruptAsync(TurnContext ctx, IEnumerable<FunctionCallContent> calls, IChatEventSink sink)
    {
        foreach (var call in calls)
        {
            var run = new ToolRun(ToolStatus.Interrupted, HistoryBuilder.InterruptedResult, "Se interrumpió antes de ejecutarse.", null, null);
            await SaveResultAsync(ctx, call.CallId, call.Name, run, null);
            await sink.SendAsync("tool_result", new { toolCallId = call.CallId, outcome = ToolStatus.Error, summary = run.Summary, undoAvailable = false });
        }
    }

    private Task SaveResultAsync(TurnContext ctx, string callId, string name, ToolRun run, Guid? actionId)
    {
        var result = run.Status == ToolStatus.Ok
            ? new FunctionResultContent(callId, run.ModelText)
            : HistoryBuilder.ErrorResult(callId, run.ModelText);
        var row = new StoredMessage
        {
            Role = MessageRoles.Tool,
            ToolCallId = callId,
            ContentJson = MessageContent.Serialize([result]),
            MetaJson = new ToolMeta(run.Status, run.Summary, run.UndoId, actionId, name).ToJson(),
        };
        return store.AppendAsync(ctx.OwnerId, ctx.Conversation.Id, [row], clock.UtcNow, CancellationToken.None);
    }

    // ───────────────────────────── Utilidades ─────────────────────────────

    private TurnState NewState(TurnContext ctx, Guid messageId, bool reuse, IReadOnlyList<StoredMessage> rows)
    {
        var active = ParseModules(ctx.Conversation.ActiveModulesJson);
        var used = rows.Where(r => r.ToolCallId is not null).Select(r => r.ToolCallId!);
        return new TurnState(messageId, reuse, active, used);
    }

    private PromptInput PromptFor(TurnContext ctx, StepPlan plan)
    {
        var local = TimeZoneInfo.ConvertTime(clock.UtcNow, CostaRica);
        return new PromptInput(ctx.PersonName, local, "America/Costa_Rica", ctx.Conversation.Scope, plan.Accessible, plan.Active, plan.CanLoadApps);
    }

    public static string Hash(string argumentsJson) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(argumentsJson)));

    private static string ProviderCode(string code) =>
        string.IsNullOrWhiteSpace(code) ? AsistenteErrors.ProviderCodePrefix + "bad_response" : code;

    private static string Title(string text)
    {
        var compact = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return compact.Length <= TitleChars ? compact : compact[..(char.IsHighSurrogate(compact[TitleChars - 1]) ? TitleChars - 1 : TitleChars)];
    }

    private static string[] ParseModules(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static TimeZoneInfo ResolveZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Costa_Rica");
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("America/Costa_Rica", TimeSpan.FromHours(-6), "Costa Rica", "Costa Rica");
        }
    }
}
