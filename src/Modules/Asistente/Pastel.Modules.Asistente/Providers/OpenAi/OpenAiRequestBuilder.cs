using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Schema;

namespace Pastel.Modules.Asistente.Providers.OpenAi;

/// <summary>
/// Solicitud de <c>chat/completions</c> en flujo con uso de tokens (<c>stream_options.include_usage</c>). Usa <c>max_completion_tokens</c>
/// (los modelos de razonamiento rechazan <c>max_tokens</c>) y no envía <c>temperature</c> (algunos modelos solo admiten el valor por defecto).
/// Cada resultado de herramienta es un mensaje <c>tool</c> con su <c>tool_call_id</c>, justo después del mensaje del modelo.
/// </summary>
internal static class OpenAiRequestBuilder
{
    public static JsonObject Build(string model, PreparedChat chat, IReadOnlyList<AIFunctionDeclaration> tools, ChatOptions? options)
    {
        var request = new JsonObject
        {
            ["model"] = model,
            ["stream"] = true,
            ["stream_options"] = new JsonObject { ["include_usage"] = true },
        };

        if (options?.MaxOutputTokens is { } max)
        {
            request["max_completion_tokens"] = max;
        }

        if (tools.Count > 0 && options?.ToolMode is not NoneChatToolMode)
        {
            request["tools"] = new JsonArray([.. tools.Select(Tool)]);
            request["tool_choice"] = options?.ToolMode switch
            {
                RequiredChatToolMode { RequiredFunctionName: { } name } => new JsonObject { ["type"] = "function", ["function"] = new JsonObject { ["name"] = name } },
                RequiredChatToolMode => "required",
                _ => "auto",
            };
            if (options?.AllowMultipleToolCalls == false)
            {
                request["parallel_tool_calls"] = false;
            }
        }

        request["messages"] = new JsonArray([.. Messages(chat)]);
        return request;
    }

    private static JsonNode Tool(AIFunctionDeclaration tool) => new JsonObject
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description ?? string.Empty,
            ["parameters"] = ToolSchemaAdapter.ForOpenAi(tool.JsonSchema),
        },
    };

    private static IEnumerable<JsonNode> Messages(PreparedChat chat)
    {
        if (chat.System is not null)
        {
            yield return new JsonObject { ["role"] = "system", ["content"] = chat.System };
        }

        foreach (var turn in chat.Turns)
        {
            switch (turn)
            {
                case UserTurn user:
                    yield return new JsonObject { ["role"] = "user", ["content"] = user.Text };
                    break;
                case AssistantTurn assistant when assistant.VisibleParts.Any():
                    yield return Assistant(assistant);
                    break;
                case ToolResultsTurn results:
                    foreach (var result in results.Results)
                    {
                        yield return new JsonObject { ["role"] = "tool", ["tool_call_id"] = ChatHistory.SafeId(result.CallId), ["content"] = result.Text };
                    }

                    break;
            }
        }
    }

    private static JsonObject Assistant(AssistantTurn turn)
    {
        var message = new JsonObject { ["role"] = "assistant", ["content"] = turn.Text.Length > 0 ? turn.Text : null };
        var calls = turn.Calls.Select(call => (JsonNode)new JsonObject
        {
            ["id"] = ChatHistory.SafeId(call.CallId),
            ["type"] = "function",
            ["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = ChatHistory.ArgumentsNode(call).ToJsonString() },
        }).ToList();
        if (calls.Count > 0)
        {
            message["tool_calls"] = new JsonArray([.. calls]);
        }

        return message;
    }
}
