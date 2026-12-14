using Microsoft.Extensions.AI;

namespace Pastel.Modules.Asistente.Domain;

/// <summary>
/// Arma el historial que se envía al modelo a partir de las filas guardadas y lo recorta por presupuesto. Reglas: siempre arranca en un
/// turno completo (mensaje de la persona), nunca separa una llamada de su resultado, y toda llamada sin resultado recibe uno explícito de
/// «interrumpida» (así el proveedor nunca ve una llamada huérfana).
/// </summary>
internal static class HistoryBuilder
{
    public const double CharsPerToken = 3.5;
    public const string UndoneNote = "\n\n[La persona deshizo este cambio con el botón Deshacer: ya no está aplicado.]";
    public const string InterruptedResult = "La acción se interrumpió antes de terminar y no se ejecutó. No asumas que se hizo.";

    /// <summary>Resultado de error que se entrega al modelo (la marca <c>isError</c> es la que entienden los clientes de proveedores).</summary>
    public static FunctionResultContent ErrorResult(string callId, string text) =>
        new(callId, text) { AdditionalProperties = new AdditionalPropertiesDictionary { ["isError"] = true } };

    private static AIContent Interrupted(string callId) => ErrorResult(callId, InterruptedResult);

    public static int BudgetChars(int tokenBudget) => (int)(tokenBudget * CharsPerToken);

    public static List<ChatMessage> Build(IReadOnlyList<StoredMessage> rows, int budgetChars) =>
        Trim(ToMessages(rows), budgetChars);

    /// <summary>Filas → mensajes del modelo (sin recortar). Los resultados se enlazan por <c>CallId</c>, sin importar cuándo se guardaron.</summary>
    public static List<ChatMessage> ToMessages(IReadOnlyList<StoredMessage> rows)
    {
        var results = new Dictionary<string, FunctionResultContent>(StringComparer.Ordinal);
        foreach (var row in rows.Where(r => r.Role == MessageRoles.Tool))
        {
            foreach (var result in MessageContent.Deserialize(row.ContentJson).OfType<FunctionResultContent>())
            {
                var text = MessageContent.ResultText(result);
                if (row.UndoUsedAt is not null)
                {
                    // La persona usó «Deshacer»: el modelo debe saber que lo que hizo esta llamada ya no rige.
                    text += UndoneNote;
                }

                results.TryAdd(result.CallId, new FunctionResultContent(result.CallId, text) { AdditionalProperties = result.AdditionalProperties });
            }
        }

        var messages = new List<ChatMessage>();
        foreach (var row in rows)
        {
            switch (row.Role)
            {
                case MessageRoles.User:
                    var text = string.Concat(MessageContent.Deserialize(row.ContentJson).OfType<TextContent>().Select(t => t.Text));
                    if (messages.Count > 0 && messages[^1].Role == ChatRole.User)
                    {
                        // Dos mensajes seguidos (el primero no obtuvo respuesta): varios proveedores exigen alternar roles.
                        messages[^1] = new ChatMessage(ChatRole.User, messages[^1].Text + "\n\n" + text);
                    }
                    else if (text.Length > 0)
                    {
                        messages.Add(new ChatMessage(ChatRole.User, text));
                    }

                    break;
                case MessageRoles.Assistant:
                    var contents = MessageContent.Deserialize(row.ContentJson).Where(c => c is not UsageContent).ToList();
                    if (contents.Count == 0 || messages.Count == 0)
                    {
                        break;
                    }

                    messages.Add(new ChatMessage(ChatRole.Assistant, contents));
                    var calls = contents.OfType<FunctionCallContent>().ToList();
                    if (calls.Count > 0)
                    {
                        messages.Add(new ChatMessage(
                            ChatRole.Tool,
                            calls.Select(c => results.TryGetValue(c.CallId, out var found) ? (AIContent)found : Interrupted(c.CallId)).ToList()));
                    }

                    break;
            }
        }

        return messages;
    }

    /// <summary>Conserva los turnos más recientes que caben en el presupuesto (el último siempre se conserva).</summary>
    public static List<ChatMessage> Trim(List<ChatMessage> messages, int budgetChars)
    {
        var turns = new List<List<ChatMessage>>();
        foreach (var message in messages)
        {
            if (message.Role == ChatRole.User || turns.Count == 0)
            {
                turns.Add([]);
            }

            turns[^1].Add(message);
        }

        var kept = new List<List<ChatMessage>>();
        var used = 0;
        for (var i = turns.Count - 1; i >= 0; i--)
        {
            var size = turns[i].Sum(Measure);
            if (kept.Count > 0 && used + size > budgetChars)
            {
                break;
            }

            kept.Add(turns[i]);
            used += size;
        }

        kept.Reverse();
        return kept.SelectMany(t => t).ToList();
    }

    public static int Measure(ChatMessage message)
    {
        var total = 16;
        foreach (var content in message.Contents)
        {
            total += content switch
            {
                TextContent t => t.Text.Length,
                FunctionCallContent c => c.Name.Length + (c.Arguments is null ? 2 : System.Text.Json.JsonSerializer.Serialize(c.Arguments, AIJsonUtilities.DefaultOptions).Length),
                FunctionResultContent r => MessageContent.ResultText(r).Length,
                _ => 32,
            };
        }

        return total;
    }
}
