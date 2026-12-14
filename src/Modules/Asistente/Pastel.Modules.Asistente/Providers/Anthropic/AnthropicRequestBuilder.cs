using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Schema;

namespace Pastel.Modules.Asistente.Providers.Anthropic;

/// <summary>
/// Solicitud de <c>/v1/messages</c>. El prefijo estable (herramientas y sistema) se marca con <c>cache_control</c> efímero: en la última herramienta
/// y en el bloque de sistema. Los resultados de herramientas de un paso van juntos en UN mensaje <c>user</c>, antes de cualquier texto.
/// </summary>
internal static class AnthropicRequestBuilder
{
    public const int DefaultMaxTokens = 4096;

    public static JsonObject Build(string model, PreparedChat chat, IReadOnlyList<AIFunctionDeclaration> tools, ChatOptions? options)
    {
        var request = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = options?.MaxOutputTokens ?? DefaultMaxTokens,
            ["stream"] = true,
        };

        if (chat.System is not null)
        {
            request["system"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = chat.System, ["cache_control"] = Ephemeral() });
        }

        var toolChoice = options?.ToolMode;
        if (tools.Count > 0 && toolChoice is not NoneChatToolMode)
        {
            var declared = tools.Select(Tool).ToList();
            declared[^1]["cache_control"] = Ephemeral();
            request["tools"] = new JsonArray([.. declared]);
            request["tool_choice"] = ToolChoice(toolChoice);
        }

        request["messages"] = new JsonArray([.. Messages(chat.Turns)]);
        return request;
    }

    private static JsonObject Tool(AIFunctionDeclaration tool) => new()
    {
        ["name"] = tool.Name,
        ["description"] = tool.Description ?? string.Empty,
        ["input_schema"] = ToolSchemaAdapter.ForAnthropic(tool.JsonSchema),
    };

    private static JsonObject Ephemeral() => new() { ["type"] = "ephemeral" };

    private static JsonObject ToolChoice(ChatToolMode? mode) => mode switch
    {
        RequiredChatToolMode { RequiredFunctionName: { } name } => new JsonObject { ["type"] = "tool", ["name"] = name },
        RequiredChatToolMode => new JsonObject { ["type"] = "any" },
        _ => new JsonObject { ["type"] = "auto" },
    };

    private static IEnumerable<JsonNode> Messages(IReadOnlyList<ChatTurn> turns)
    {
        // Resultados + texto contiguo de la persona comparten mensaje `user`; Anthropic exige los tool_result primero.
        var pendingUser = new List<JsonNode>();
        foreach (var turn in turns)
        {
            switch (turn)
            {
                case ToolResultsTurn results:
                    pendingUser.InsertRange(0, results.Results.Select(ToolResult));
                    break;
                case UserTurn user:
                    pendingUser.Add(new JsonObject { ["type"] = "text", ["text"] = user.Text });
                    break;
                case AssistantTurn assistant when assistant.VisibleParts.Any():
                    if (pendingUser.Count > 0)
                    {
                        yield return UserMessage(pendingUser);
                        pendingUser = [];
                    }

                    yield return new JsonObject { ["role"] = "assistant", ["content"] = new JsonArray([.. assistant.VisibleParts.Select(AssistantBlock)]) };
                    break;
            }
        }

        if (pendingUser.Count > 0)
        {
            yield return UserMessage(pendingUser);
        }
    }

    private static JsonObject UserMessage(List<JsonNode> blocks) => new() { ["role"] = "user", ["content"] = new JsonArray([.. blocks]) };

    private static JsonNode AssistantBlock(AIContent part) => part switch
    {
        FunctionCallContent call => new JsonObject
        {
            ["type"] = "tool_use",
            ["id"] = ChatHistory.SafeId(call.CallId),
            ["name"] = call.Name,
            ["input"] = ChatHistory.ArgumentsNode(call),
        },
        _ => new JsonObject { ["type"] = "text", ["text"] = ((TextContent)part).Text },
    };

    private static JsonObject ToolResult(ToolResultItem result)
    {
        var block = new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = ChatHistory.SafeId(result.CallId), ["content"] = result.Text };
        if (result.IsError)
        {
            block["is_error"] = true;
        }

        return block;
    }
}
