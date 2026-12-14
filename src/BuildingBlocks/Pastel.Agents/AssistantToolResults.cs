using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Pastel.Agents;

/// <summary>Códigos estables de lo que el catálogo del asistente niega o falla por su cuenta (los de cada herramienta los pone ella).</summary>
internal static class AssistantToolCodes
{
    public const string Unknown = "assistant.tool.unknown";
    public const string IdentityMismatch = "assistant.identity_mismatch";
    public const string PermissionMissing = "agents.permission.missing";
    public const string ConfirmationRequired = "assistant.confirmation_required";
    public const string InvalidArguments = "assistant.tool.invalid_arguments";
    public const string Failed = "assistant.tool.failed";
}

/// <summary>
/// Normaliza lo que devuelve una herramienta (<see cref="CallToolResult"/> en las de Pastel) al resultado del asistente: texto plano
/// del modelo, sin los bloques binarios, y con el código estable del error si lo hubo. Los errores propios del catálogo tienen la misma
/// forma JSON que los de las herramientas (<c>{"error":{"code","message"}}</c>), para que el modelo lea una sola.
/// </summary>
internal static class AssistantToolResults
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    public static AssistantToolResult Unknown() =>
        Fail(AssistantToolOutcome.Unknown, AssistantToolCodes.Unknown, "No existe esa herramienta.");

    public static AssistantToolResult Denied(string code, string message) => Fail(AssistantToolOutcome.Denied, code, message);

    public static AssistantToolResult Error(string code, string message) => Fail(AssistantToolOutcome.Error, code, message);

    public static AssistantToolResult FromTool(object? raw)
    {
        switch (raw)
        {
            case CallToolResult result:
                var text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(b => b.Text));
                if (result.IsError != true)
                {
                    return new AssistantToolResult(AssistantToolOutcome.Ok, text);
                }

                if (text.Length == 0)
                {
                    return Error(AssistantToolCodes.Failed, "La herramienta no pudo completar la acción.");
                }

                // Un permiso que la herramienta comprueba por su cuenta (p. ej. el segundo de una ruta con dos) es una negación, no un fallo.
                var code = AgentResults.ErrorCodeOf(result);
                return new AssistantToolResult(
                    code == AssistantToolCodes.PermissionMissing ? AssistantToolOutcome.Denied : AssistantToolOutcome.Error, text, code);
            case string value:
                return new AssistantToolResult(AssistantToolOutcome.Ok, value);
            case null:
                return new AssistantToolResult(AssistantToolOutcome.Ok, string.Empty);
            default:
                return new AssistantToolResult(AssistantToolOutcome.Ok, JsonSerializer.Serialize(raw, raw.GetType(), McpJsonUtilities.DefaultOptions));
        }
    }

    private static AssistantToolResult Fail(AssistantToolOutcome outcome, string code, string message) =>
        new(outcome, JsonSerializer.Serialize(new { error = new { code, message } }, Options), code);
}
