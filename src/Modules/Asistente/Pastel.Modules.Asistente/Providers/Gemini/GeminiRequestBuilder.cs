using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Schema;

namespace Pastel.Modules.Asistente.Providers.Gemini;

/// <summary>
/// Solicitud de <c>streamGenerateContent</c>. Los resultados de un paso van como partes <c>functionResponse</c> de UN mensaje <c>user</c>, con
/// <c>response</c> siempre un OBJETO (un texto o arreglo se envuelve en <c>{"result":…}</c>, un error en <c>{"error":…}</c>). Las firmas
/// <c>thoughtSignature</c> se devuelven en la misma parte donde llegaron. No se envía <c>thinkingConfig</c> (sin «thinking» en v1).
/// </summary>
internal static class GeminiRequestBuilder
{
    public static JsonObject Build(PreparedChat chat, IReadOnlyList<AIFunctionDeclaration> tools, ChatOptions? options)
    {
        var request = new JsonObject { ["contents"] = new JsonArray([.. Contents(chat.Turns)]) };
        if (chat.System is not null)
        {
            request["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = chat.System }) };
        }

        if (tools.Count > 0 && options?.ToolMode is not NoneChatToolMode)
        {
            request["tools"] = new JsonArray(new JsonObject { ["functionDeclarations"] = new JsonArray([.. tools.Select(Declaration)]) });
            request["toolConfig"] = new JsonObject { ["functionCallingConfig"] = CallingConfig(options?.ToolMode) };
        }

        if (options?.MaxOutputTokens is { } max)
        {
            request["generationConfig"] = new JsonObject { ["maxOutputTokens"] = max };
        }

        return request;
    }

    private static JsonNode Declaration(AIFunctionDeclaration tool)
    {
        var declaration = new JsonObject { ["name"] = tool.Name, ["description"] = tool.Description ?? string.Empty };
        if (ToolSchemaAdapter.ForGemini(tool.JsonSchema) is { } parameters)
        {
            declaration["parameters"] = parameters;
        }

        return declaration;
    }

    private static JsonObject CallingConfig(ChatToolMode? mode) => mode switch
    {
        RequiredChatToolMode { RequiredFunctionName: { } name } => new JsonObject
        {
            ["mode"] = "ANY",
            ["allowedFunctionNames"] = new JsonArray(JsonValue.Create(name)),
        },
        RequiredChatToolMode => new JsonObject { ["mode"] = "ANY" },
        _ => new JsonObject { ["mode"] = "AUTO" },
    };

    private static IEnumerable<JsonNode> Contents(IReadOnlyList<ChatTurn> turns)
    {
        JsonObject? open = null;
        foreach (var turn in turns)
        {
            var (role, parts) = Convert(turn);
            if (parts.Count == 0)
            {
                continue;
            }

            if (open is not null && open["role"]!.GetValue<string>() == role)
            {
                var existing = (JsonArray)open["parts"]!;
                foreach (var part in parts)
                {
                    existing.Add(part);
                }

                continue;
            }

            if (open is not null)
            {
                yield return open;
            }

            open = new JsonObject { ["role"] = role, ["parts"] = new JsonArray([.. parts]) };
        }

        if (open is not null)
        {
            yield return open;
        }
    }

    private static (string Role, List<JsonNode> Parts) Convert(ChatTurn turn) => turn switch
    {
        UserTurn user => ("user", [new JsonObject { ["text"] = user.Text }]),
        AssistantTurn assistant => ("model", assistant.Parts.Select(ModelPart).OfType<JsonNode>().ToList()),
        ToolResultsTurn results => ("user", results.Results.Select(Response).ToList()),
        _ => ("user", []),
    };

    private static JsonObject? ModelPart(AIContent content)
    {
        var signature = ChatHistory.GetText(content, ChatHistory.ThoughtSignatureProperty);
        JsonObject? part = content switch
        {
            FunctionCallContent call => new JsonObject { ["functionCall"] = FunctionCall(call) },
            TextContent { Text.Length: > 0 } text => new JsonObject { ["text"] = text.Text },
            TextContent when signature is not null => new JsonObject { ["text"] = string.Empty },
            _ => null,
        };
        if (part is not null && signature is not null)
        {
            part[ChatHistory.ThoughtSignatureProperty] = signature;
        }

        return part;
    }

    private static JsonObject FunctionCall(FunctionCallContent call)
    {
        var node = new JsonObject { ["name"] = call.Name, ["args"] = ChatHistory.ArgumentsNode(call) };
        if (!GeminiStreamParser.IsGeneratedId(call.CallId))
        {
            node["id"] = call.CallId;
        }

        return node;
    }

    private static JsonNode Response(ToolResultItem result)
    {
        var node = new JsonObject { ["name"] = result.Name, ["response"] = ResponseObject(result) };
        if (!GeminiStreamParser.IsGeneratedId(result.CallId))
        {
            node["id"] = result.CallId;
        }

        return new JsonObject { ["functionResponse"] = node };
    }

    private static JsonObject ResponseObject(ToolResultItem result)
    {
        JsonNode? value;
        try
        {
            value = JsonNode.Parse(result.Text);
        }
        catch (JsonException)
        {
            value = null;
        }

        if (!result.IsError && value is JsonObject asObject)
        {
            return asObject;
        }

        return new JsonObject { [result.IsError ? "error" : "result"] = value ?? JsonValue.Create(result.Text) };
    }
}
