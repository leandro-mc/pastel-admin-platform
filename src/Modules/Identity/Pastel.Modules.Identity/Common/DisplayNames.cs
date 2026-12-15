using System.Globalization;
using System.Text;

namespace Pastel.Modules.Identity.Common;

/// <summary>
/// Nombre para mostrar. Mismo largo que el formulario de administración (2 a 100 caracteres) y, además, sin caracteres que
/// falsifiquen lo que se ve (control, saltos de línea, controles de dirección de texto): el nombre sale en correos, en la
/// auditoría y en el contexto del Asistente.
/// </summary>
internal static class DisplayNames
{
    public const int MinLength = 2;
    public const int MaxLength = 100;

    public const string LengthMessage = "El nombre debe tener entre 2 y 100 caracteres.";
    public const string CharactersMessage = "El nombre no puede incluir saltos de línea ni caracteres de control.";

    /// <summary>Recorta, junta los espacios repetidos y normaliza a NFC. Devuelve el mensaje de error o <c>null</c> si es válido.</summary>
    public static string? TryNormalize(string? raw, out string name)
    {
        name = string.Empty;
        var text = (raw ?? string.Empty).Trim();
        // U+202A a U+202E y U+2066 a U+2069: marcas e isolantes de dirección del texto (pueden invertir lo que se lee).
        foreach (var ch in text)
        {
            var category = char.GetUnicodeCategory(ch);
            if (category is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                || ch is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069')
            {
                return CharactersMessage;
            }
        }

        var builder = new StringBuilder(text.Length);
        var previousSpace = false;
        foreach (var ch in text.Normalize(NormalizationForm.FormC))
        {
            var space = char.IsWhiteSpace(ch);
            if (space && previousSpace)
            {
                continue;
            }

            builder.Append(space ? ' ' : ch);
            previousSpace = space;
        }

        name = builder.ToString();
        return name.Length is < MinLength or > MaxLength ? LengthMessage : null;
    }
}
