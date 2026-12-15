namespace Pastel.Modules.Balance.Domain;

/// <summary>
/// D9: cada grupo tiene una zona IANA, que es del grupo y no de cada persona (los días del grupo son iguales para todos sus miembros).
/// Al crearlo sin zona se usa la de «Mi cuenta» de quien lo crea y, si no la tiene o no sirve, Costa Rica. Los instantes se guardan en
/// UTC; la fecha de un gasto es una fecha de calendario, así que cambiar la zona nunca altera las fechas de los gastos.
/// </summary>
internal static class GroupTimeZone
{
    public const string Default = "America/Costa_Rica";
    public const int MaxLength = 64;

    /// <summary>
    /// Zona de un grupo nuevo cuando quien lo crea no indica una: la de «Mi cuenta» si Balance la acepta; si no, la predeterminada.
    /// Nunca falla.
    /// </summary>
    public static string DefaultFor(string? accountZoneId)
    {
        var id = accountZoneId?.Trim();
        return TryResolve(id, out _) ? id! : Default;
    }

    public static bool TryResolve(string? id, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(id) || id.Length > MaxLength || !id.Contains('/') && id != "UTC")
        {
            return false;
        }

        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    /// <summary>La fecha de calendario de un instante en la zona del grupo («hoy», fecha de cierre).</summary>
    public static DateOnly LocalDate(string zoneId, DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(zoneId)).DateTime);
}
