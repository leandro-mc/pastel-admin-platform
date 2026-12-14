using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// Junta lo que el proveedor devuelve en un paso: texto (sin separar lo que trae campos opacos), llamadas con identificador saneado y único,
/// y el uso de tokens. Se guarda el contenido canónico completo, con sus <c>AdditionalProperties</c>, para reenviarlo en el turno siguiente.
/// </summary>
internal sealed partial class StepAccumulator(ISet<string> usedCallIds)
{
    public List<AIContent> Contents { get; } = [];

    public List<FunctionCallContent> Calls { get; } = [];

    public long InputTokens { get; private set; }

    public long OutputTokens { get; private set; }

    public bool HasText => Contents.OfType<TextContent>().Any(t => t.Text.Length > 0);

    /// <summary>Agrega un fragmento y devuelve el texto nuevo para emitirlo al chat (vacío si no hubo).</summary>
    public string Add(AIContent content)
    {
        switch (content)
        {
            case TextContent { Text.Length: > 0 } text:
                var plain = text.AdditionalProperties is null or { Count: 0 };
                if (plain && Contents.Count > 0 && Contents[^1] is TextContent last && last.AdditionalProperties is null or { Count: 0 })
                {
                    last.Text += text.Text;
                }
                else
                {
                    Contents.Add(new TextContent(text.Text) { AdditionalProperties = text.AdditionalProperties });
                }

                return text.Text;
            case FunctionCallContent call:
                var normalized = Normalize(call);
                Contents.Add(normalized);
                Calls.Add(normalized);
                return string.Empty;
            case UsageContent usage:
                InputTokens += usage.Details.InputTokenCount ?? 0;
                OutputTokens += usage.Details.OutputTokenCount ?? 0;
                return string.Empty;
            case TextContent or ErrorContent:
                return string.Empty;
            default:
                Contents.Add(content);
                return string.Empty;
        }
    }

    private FunctionCallContent Normalize(FunctionCallContent call)
    {
        var id = call.CallId;
        if (string.IsNullOrWhiteSpace(id) || id.Length > 100 || !SafeId().IsMatch(id) || usedCallIds.Contains(id))
        {
            id = "call_" + Guid.NewGuid().ToString("N");
        }

        usedCallIds.Add(id);
        return id == call.CallId
            ? call
            : new FunctionCallContent(id, call.Name, call.Arguments) { AdditionalProperties = call.AdditionalProperties };
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex SafeId();
}
