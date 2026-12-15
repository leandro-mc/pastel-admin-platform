using System.Text.RegularExpressions;

namespace Pastel.Modules.Identity.Common;

/// <summary>Zona horaria de la cuenta: forma aceptada, resolución y la predeterminada de la plataforma.</summary>
internal static partial class AccountTimeZones
{
    /// <summary>Zona de presentación de la plataforma (<c>docs/ARCHITECTURE.md</c> §7). La usa quien no eligió otra.</summary>
    public const string Default = "America/Costa_Rica";

    public const int MaxLength = 64;

    /// <summary>
    /// Identificador IANA (<c>America/Costa_Rica</c>, <c>UTC</c>). La forma se exige antes de consultar el sistema para que nada
    /// parecido a una ruta (<c>..</c>, <c>\</c>, espacios) llegue a la búsqueda de archivos de zona.
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_+\-]*(/[A-Za-z0-9_+\-]+){0,2}$")]
    private static partial Regex Shape();

    /// <summary>
    /// Valida lo que escribió la persona. Vacío significa «usar la predeterminada» (<paramref name="id"/> queda nulo).
    /// Se conserva el texto recibido: en Windows <c>TimeZoneInfo.Id</c> devuelve otro nombre y no sirve como valor almacenado.
    /// </summary>
    public static bool TryNormalize(string? raw, out string? id)
    {
        id = null;
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (text.Length > MaxLength || !Shape().IsMatch(text) || !TimeZoneInfo.TryFindSystemTimeZoneById(text, out _))
        {
            return false;
        }

        id = text;
        return true;
    }
}
