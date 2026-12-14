using Microsoft.Extensions.AI;

namespace Pastel.Modules.Asistente.Providers.Chat;

/// <summary>Cuenta de tokens del turno, común a los tres proveedores. Entrada = todo el prompt (incluida la caché); salida = lo generado.</summary>
internal sealed class UsageTotals
{
    public long? Input { get; set; }

    public long? Output { get; set; }

    public long? CachedInput { get; set; }

    public long? CacheCreation { get; set; }

    public long? Reasoning { get; set; }

    public UsageContent? ToContent()
    {
        if (Input is null && Output is null)
        {
            return null;
        }

        var details = new UsageDetails
        {
            InputTokenCount = Input,
            OutputTokenCount = Output,
            TotalTokenCount = (Input ?? 0) + (Output ?? 0),
            CachedInputTokenCount = CachedInput,
            ReasoningTokenCount = Reasoning,
        };
        if (CacheCreation is > 0)
        {
            details.AdditionalCounts = new AdditionalPropertiesDictionary<long> { ["cache_creation_input_tokens"] = CacheCreation.Value };
        }

        return new UsageContent(details);
    }
}
