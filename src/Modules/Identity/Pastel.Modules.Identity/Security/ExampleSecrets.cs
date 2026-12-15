namespace Pastel.Modules.Identity.Security;

/// <summary>Reconoce valores de ejemplo (<c>.env.example</c>, documentación) que nunca deben quedar como secretos reales.</summary>
internal static class ExampleSecrets
{
    public static bool IsExample(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return value.Contains("LOCAL-ONLY", StringComparison.OrdinalIgnoreCase)
            || value.Contains("CHANGE_THIS", StringComparison.OrdinalIgnoreCase)
            || value.Contains("DEV-ONLY", StringComparison.OrdinalIgnoreCase)
            || value.Contains("EXAMPLE", StringComparison.OrdinalIgnoreCase)
            || value.Contains("REPLACE_ME", StringComparison.OrdinalIgnoreCase)
            || value.Contains("YOUR_SECRET", StringComparison.OrdinalIgnoreCase);
    }
}
