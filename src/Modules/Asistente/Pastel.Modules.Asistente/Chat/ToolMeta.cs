using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Agents;
using Pastel.Modules.Asistente.Domain;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Estados de una llamada a herramienta tal como los ve la persona (<c>tool_result.outcome</c> y <c>status</c> de la parte «tool»).</summary>
internal static class ToolStatus
{
    public const string Ok = "ok";
    public const string Error = "error";
    public const string Denied = "denied";
    public const string PendingConfirmation = "pending_confirmation";
    public const string Rejected = "rejected";
    public const string Expired = "expired";
    public const string Interrupted = "interrupted";
}

/// <summary>Nombres de herramientas internas del asistente (no vienen del catálogo de las apps).</summary>
internal static class InternalTools
{
    public const string LoadApp = "assistant_load_app";
}

/// <summary>Metadatos de una fila <c>tool</c> que ven la persona y el servidor, nunca el modelo.</summary>
internal sealed record ToolMeta(string Status, string Summary, string? UndoId = null, Guid? ActionId = null, string? Tool = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static ToolMeta? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ToolMeta>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Cómo se presenta una herramienta en el chat y qué exige el servidor de ella.</summary>
internal sealed record ToolDescriptor(
    string Name, string Label, string Module, string Scope, bool Heavy, bool RequiresConfirmation, string? UndoTool, bool Known);

internal static class ToolDescriptors
{
    public static ToolDescriptor Describe(string name, string argumentsJson, Func<string, AssistantToolInfo?> find)
    {
        if (name == InternalTools.LoadApp)
        {
            return new ToolDescriptor(name, "Activar una app", LoadAppModule(argumentsJson), AgentScope.Read, false, false, null, true);
        }

        if (find(name) is { } info)
        {
            return new ToolDescriptor(name, ToolLabels.For(info), info.Module, info.Scope, info.Heavy, info.RequiresConfirmation, info.UndoTool, true);
        }

        var underscore = name.IndexOf('_', StringComparison.Ordinal);
        return new ToolDescriptor(name, name, underscore > 0 ? name[..underscore] : AsistentePermissions.Code, AgentScope.Read, false, false, null, false);
    }

    /// <summary>Argumentos de la llamada como JSON (lo que el modelo envió, tal cual).</summary>
    public static string ArgumentsJson(FunctionCallContent call) =>
        call.Arguments is { Count: > 0 } ? JsonSerializer.Serialize(call.Arguments, AIJsonUtilities.DefaultOptions) : "{}";

    /// <summary>Busca el <c>undoId</c> que devolvió una herramienta (en la raíz o dentro de un objeto anidado de poca profundidad).</summary>
    public static string? FindUndoId(string resultText)
    {
        try
        {
            using var document = JsonDocument.Parse(resultText);
            return Find(document.RootElement, 0);
        }
        catch (JsonException)
        {
            return null;
        }

        static string? Find(JsonElement element, int depth)
        {
            if (depth > 3 || element.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (element.TryGetProperty("undoId", out var direct) && direct.ValueKind == JsonValueKind.String
                && direct.GetString() is { Length: > 0 and <= 100 } id)
            {
                return id;
            }

            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object && Find(property.Value, depth + 1) is { } nested)
                {
                    return nested;
                }
            }

            return null;
        }
    }

    private static string LoadAppModule(string argumentsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            return document.RootElement.TryGetProperty("app", out var app) && app.ValueKind == JsonValueKind.String
                && app.GetString() is { Length: > 0 and <= 32 } code ? code : AsistentePermissions.Code;
        }
        catch (JsonException)
        {
            return AsistentePermissions.Code;
        }
    }
}
