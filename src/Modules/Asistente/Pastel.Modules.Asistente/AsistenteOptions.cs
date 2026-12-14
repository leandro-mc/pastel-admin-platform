using Microsoft.Extensions.Options;

namespace Pastel.Modules.Asistente;

/// <summary>Configuración (sección <c>Asistente</c>). Los valores por omisión son los del contrato (<c>MODULE.md</c> «Opciones»); se validan al arrancar.</summary>
internal sealed class AsistenteOptions
{
    public const string SectionName = "Asistente";

    /// <summary>Largo máximo del mensaje de la persona, en caracteres.</summary>
    public int MaxUserMessageChars { get; set; } = 8000;

    /// <summary>Pasos con herramientas por turno (cada paso es una llamada al proveedor).</summary>
    public int MaxToolStepsPerTurn { get; set; } = 12;

    /// <summary>Largo máximo de un resultado de herramienta que ve el modelo; el resto se recorta con aviso.</summary>
    public int MaxToolResultChars { get; set; } = 24000;

    /// <summary>Presupuesto del historial enviado al modelo, en tokens estimados (3,5 caracteres por token).</summary>
    public int HistoryTokenBudget { get; set; } = 60000;

    public int MaxOutputTokens { get; set; } = 4096;

    /// <summary>Mensajes (turnos) por minuto y por persona.</summary>
    public int MessagesPerMinute { get; set; } = 20;

    /// <summary>Llamadas por minuto y por persona a herramientas «pesadas» (las que gastan la IA de Huella) y a servicios del proveedor.</summary>
    public int HeavyCallsPerMinute { get; set; } = 10;

    public int MaxConversations { get; set; } = 200;

    /// <summary>Vigencia de una confirmación pendiente.</summary>
    public int PendingActionMinutes { get; set; } = 30;

    /// <summary>Días que se conserva una conversación desde su última actividad.</summary>
    public int RetentionDays { get; set; } = 90;

    /// <summary>Tiempo máximo de una llamada al proveedor (lo aplican los clientes de <c>Providers/</c>).</summary>
    public int ProviderTimeoutSeconds { get; set; } = 120;
}

/// <summary>Rechaza al arrancar valores fuera de rango (un tope en 0 o negativo dejaría el asistente sin límites o roto).</summary>
internal sealed class AsistenteOptionsValidator : IValidateOptions<AsistenteOptions>
{
    public ValidateOptionsResult Validate(string? name, AsistenteOptions options)
    {
        var failures = new List<string>();
        Check(failures, nameof(options.MaxUserMessageChars), options.MaxUserMessageChars, 1, 100_000);
        Check(failures, nameof(options.MaxToolStepsPerTurn), options.MaxToolStepsPerTurn, 1, 50);
        Check(failures, nameof(options.MaxToolResultChars), options.MaxToolResultChars, 1_000, 500_000);
        Check(failures, nameof(options.HistoryTokenBudget), options.HistoryTokenBudget, 2_000, 1_000_000);
        Check(failures, nameof(options.MaxOutputTokens), options.MaxOutputTokens, 256, 64_000);
        Check(failures, nameof(options.MessagesPerMinute), options.MessagesPerMinute, 1, 600);
        Check(failures, nameof(options.HeavyCallsPerMinute), options.HeavyCallsPerMinute, 1, 600);
        Check(failures, nameof(options.MaxConversations), options.MaxConversations, 1, 10_000);
        Check(failures, nameof(options.PendingActionMinutes), options.PendingActionMinutes, 1, 1_440);
        Check(failures, nameof(options.RetentionDays), options.RetentionDays, 1, 3_650);
        Check(failures, nameof(options.ProviderTimeoutSeconds), options.ProviderTimeoutSeconds, 5, 600);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Check(List<string> failures, string name, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            failures.Add($"{AsistenteOptions.SectionName}:{name} debe estar entre {min} y {max} (valor actual: {value}).");
        }
    }
}
