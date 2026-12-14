using System.Text.RegularExpressions;

namespace Pastel.Modules.Asistente.Providers;

/// <summary>
/// Identificador de modelo válido: empieza con letra o dígito y sigue con letras, dígitos y <c>._-</c> (≤ 100). Nada que altere la ruta de una URL
/// (ni <c>/</c>, <c>:</c>, <c>?</c>, <c>#</c>, <c>%</c>, espacios o saltos de línea). Se usa <c>\z</c>, no <c>$</c>, para no aceptar un salto de línea final.
/// </summary>
internal static partial class ModelIdentifier
{
    public static bool IsValid(string? model) => model is { Length: > 0 and <= 100 } && Pattern().IsMatch(model);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z")]
    private static partial Regex Pattern();
}
