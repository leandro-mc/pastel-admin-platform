using System.Text.RegularExpressions;

namespace Pastel.Modules.Cosecha.Domain.Rules;

/// <summary>
/// Reglas de fecha con la zona como argumento (puras: no leen el reloj ni la sesión). Sirven al «hoy» de la persona, que sale de
/// la zona que eligió en «Mi cuenta». El día del negocio no pasa por aquí: está en <see cref="CostaRicaTime"/>.
/// </summary>
internal static partial class ZonedTime
{
    private const int MaxZoneIdLength = 64;

    /// <summary>
    /// Forma de un identificador IANA (<c>America/Costa_Rica</c>, <c>UTC</c>). Se exige antes de consultar el sistema para que nada
    /// parecido a una ruta (<c>..</c>, <c>\</c>, espacios) llegue a la búsqueda de archivos de zona.
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_+\-]*(/[A-Za-z0-9_+\-]+){0,2}$")]
    private static partial Regex Shape();

    /// <summary>
    /// La zona de la persona. Nunca lanza: si no eligió una (nulo), es inválida o este sistema no la conoce (la imagen puede no
    /// traer la base de zonas), devuelve Costa Rica fija UTC−6. Una zona con horario de verano lo aplica según la fecha.
    /// </summary>
    public static TimeZoneInfo Resolve(string? zoneId) => Resolve(zoneId, FindInSystem);

    /// <summary><see cref="Resolve(string?)"/> con la búsqueda de zonas inyectada (para probar un sistema sin base de zonas).</summary>
    internal static TimeZoneInfo Resolve(string? zoneId, Func<string, TimeZoneInfo?> find)
    {
        var id = zoneId?.Trim();
        if (string.IsNullOrEmpty(id) || id.Length > MaxZoneIdLength || !Shape().IsMatch(id))
        {
            return CostaRicaTime.Zone;
        }

        try
        {
            return find(id) ?? CostaRicaTime.Zone;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidTimeZoneException or TimeZoneNotFoundException or IOException or UnauthorizedAccessException)
        {
            return CostaRicaTime.Zone;
        }
    }

    /// <summary>La fecha de calendario que es <paramref name="utcNow"/> en la zona dada.</summary>
    public static DateOnly Today(DateTimeOffset utcNow, TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);

    /// <summary>El instante visto en la zona dada (con el desfase que esa zona tiene en esa fecha).</summary>
    public static DateTimeOffset InZone(DateTimeOffset instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(instant, zone);

    private static TimeZoneInfo? FindInSystem(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null;
}
