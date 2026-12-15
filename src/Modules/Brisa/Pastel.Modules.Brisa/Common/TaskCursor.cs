using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pastel.Modules.Brisa.Common;

/// <summary>
/// Cursor opaco de la lista de tareas: la posición <c>(UpdatedAt, Id)</c> tras la cual continuar. Es el orden estable de la
/// lista, así que una tarea que cambia durante la lectura no desplaza a las demás (la paginación por posición sí lo hace).
/// No lleva firma: solo repite lo que la persona ya leyó y toda consulta sigue filtrada por dueño.
/// </summary>
internal readonly record struct TaskCursor(DateTimeOffset UpdatedAt, Guid Id)
{
    private const string Version = "v1";

    public string Encode() => Base64Url.EncodeToString(Encoding.ASCII.GetBytes(
        string.Create(CultureInfo.InvariantCulture, $"{Version}|{UpdatedAt.UtcTicks}|{Id:N}")));

    public static bool TryDecode(string? text, out TaskCursor cursor)
    {
        cursor = default;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 128 || !Base64Url.IsValid(text))
        {
            return false;
        }

        var parts = Encoding.ASCII.GetString(Base64Url.DecodeFromChars(text)).Split('|');
        if (parts.Length != 3
            || parts[0] != Version
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks is < 0 or > 3_155_378_975_999_999_999L
            || !Guid.TryParseExact(parts[2], "N", out var id))
        {
            return false;
        }

        cursor = new TaskCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
