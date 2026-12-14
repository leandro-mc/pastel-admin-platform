using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Agents;
using Pastel.Modules.Asistente.Domain;

namespace Pastel.Modules.Asistente.Chat;

internal sealed record TextPartView(string Text)
{
    public string Type => "text";
}

internal sealed record ToolPartView(
    string ToolCallId, string Name, string Label, string Module, string Scope, JsonNode? Arguments,
    string Status, string? Summary, Guid? ActionId, bool UndoAvailable, DateTimeOffset? ExpiresAt = null)
{
    public string Type => "tool";
}

internal sealed record MessageView(Guid Id, string Role, DateTimeOffset CreatedAt, IReadOnlyList<object> Parts);

/// <summary>Una confirmación pendiente tal como la ve la persona (mismo cuerpo que el evento <c>confirmation_required</c>).</summary>
internal sealed record PendingActionView(
    Guid ActionId, string ToolCallId, string Name, string Label, string Module, string Scope, JsonNode? Arguments, DateTimeOffset ExpiresAt);

/// <summary>
/// Convierte las filas del historial en los mensajes que ve la persona: la fila del usuario es un mensaje; todas las filas
/// <c>assistant</c> y <c>tool</c> seguidas forman UN mensaje del asistente (id = el de su primera fila) cuyas partes son el texto y las
/// herramientas con su estado. El estado de cada llamada sale de su fila <c>tool</c> o, si espera confirmación, de su acción pendiente.
/// </summary>
internal static class ConversationViewBuilder
{
    public static IReadOnlyList<MessageView> Build(
        IReadOnlyList<StoredMessage> rows,
        IReadOnlyList<PendingAction> actions,
        Func<string, AssistantToolInfo?> find,
        DateTimeOffset now)
    {
        var results = rows.Where(r => r.Role == MessageRoles.Tool && r.ToolCallId is not null)
            .GroupBy(r => r.ToolCallId!)
            .ToDictionary(g => g.Key, g => g.First());
        var byCall = actions.GroupBy(a => a.ToolCallId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.CreatedAt).Last());

        var views = new List<MessageView>();
        MessageView? open = null;
        List<object>? openParts = null;

        foreach (var row in rows)
        {
            if (row.Role == MessageRoles.User)
            {
                open = null;
                views.Add(new MessageView(row.Id, MessageRoles.User, row.CreatedAt, UserParts(row)));
                continue;
            }

            if (open is null)
            {
                openParts = [];
                open = new MessageView(row.Id, MessageRoles.Assistant, row.CreatedAt, openParts);
                views.Add(open);
            }

            if (row.Role != MessageRoles.Assistant)
            {
                continue;
            }

            foreach (var content in MessageContent.Deserialize(row.ContentJson))
            {
                switch (content)
                {
                    case TextContent { Text.Length: > 0 } text:
                        AddText(openParts!, text.Text);
                        break;
                    case FunctionCallContent call:
                        openParts!.Add(ToolPart(call, results, byCall, find, now));
                        break;
                }
            }
        }

        return views.Where(v => v.Parts.Count > 0).ToList();
    }

    /// <summary>Id del mensaje que ve la persona para la fila <paramref name="rowId"/>: el de la primera fila de su tramo (desde el último mensaje de la persona).</summary>
    public static Guid MessageIdOf(IReadOnlyList<StoredMessage> rows, Guid rowId)
    {
        var index = -1;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Id == rowId)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return rowId;
        }

        while (index > 0 && rows[index - 1].Role != MessageRoles.User)
        {
            index--;
        }

        return rows[index].Id;
    }

    /// <summary>Confirmaciones que la persona todavía puede resolver (pendientes y sin vencer).</summary>
    public static IReadOnlyList<PendingActionView> PendingViews(
        IReadOnlyList<PendingAction> actions, Func<string, AssistantToolInfo?> find, DateTimeOffset now) =>
        actions.Where(a => a.Status == ActionStatuses.Pending && a.ExpiresAt > now)
            .OrderBy(a => a.CreatedAt)
            .Select(a =>
            {
                var tool = ToolDescriptors.Describe(a.ToolName, a.ArgumentsJson, find);
                return new PendingActionView(a.Id, a.ToolCallId, a.ToolName, tool.Label, tool.Module, tool.Scope, ArgumentsDisplay.From(a.ArgumentsJson), a.ExpiresAt);
            })
            .ToList();

    private static List<object> UserParts(StoredMessage row) =>
        MessageContent.Deserialize(row.ContentJson).OfType<TextContent>().Select(t => (object)new TextPartView(t.Text)).ToList();

    private static void AddText(List<object> parts, string text)
    {
        if (parts.Count > 0 && parts[^1] is TextPartView previous)
        {
            parts[^1] = previous with { Text = previous.Text + text };
        }
        else
        {
            parts.Add(new TextPartView(text));
        }
    }

    private static ToolPartView ToolPart(
        FunctionCallContent call,
        Dictionary<string, StoredMessage> results,
        Dictionary<string, PendingAction> actions,
        Func<string, AssistantToolInfo?> find,
        DateTimeOffset now)
    {
        var argumentsJson = ToolDescriptors.ArgumentsJson(call);
        var tool = ToolDescriptors.Describe(call.Name, argumentsJson, find);
        var display = ArgumentsDisplay.From(argumentsJson);
        actions.TryGetValue(call.CallId, out var action);

        if (results.TryGetValue(call.CallId, out var row) && ToolMeta.Parse(row.MetaJson) is { } meta)
        {
            var undo = meta.Status == ToolStatus.Ok && meta.UndoId is not null && tool.UndoTool is not null && row.UndoUsedAt is null;
            return new ToolPartView(call.CallId, call.Name, tool.Label, tool.Module, tool.Scope, display, meta.Status, meta.Summary, meta.ActionId ?? action?.Id, undo);
        }

        var status = action switch
        {
            { Status: ActionStatuses.Pending } when action.ExpiresAt > now => ToolStatus.PendingConfirmation,
            { Status: ActionStatuses.Pending or ActionStatuses.Expired } => ToolStatus.Expired,
            { Status: ActionStatuses.Rejected } => ToolStatus.Rejected,
            _ => ToolStatus.Interrupted,
        };
        return new ToolPartView(
            call.CallId, call.Name, tool.Label, tool.Module, tool.Scope, display, status, null, action?.Id, false,
            status == ToolStatus.PendingConfirmation ? action?.ExpiresAt : null);
    }
}
