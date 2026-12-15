namespace Pastel.Modules.Cosecha.Domain.Rules;

/// <summary>
/// El día del negocio: Costa Rica, igual para todas las personas. Lo usan las fechas que se guardan o deciden algo compartido
/// (vigencias de política, pago previsto, envíos y pedidos, vigencia de cotizaciones, secuencias y tope diario de correos, PDF de
/// cotización): si dependieran de quién las mira, dos personas verían o aceptarían cosas distintas en el mismo instante. El «hoy»
/// de una persona que solo cambia lo que ella ve usa su zona de «Mi cuenta» (<see cref="ZonedTime"/>).
/// El país no usa horario de verano (UTC−6 fijo), así que no depende de la base de zonas horarias del sistema operativo.
/// </summary>
internal static class CostaRicaTime
{
    public const string ZoneId = "America/Costa_Rica";

    public static readonly TimeSpan Offset = TimeSpan.FromHours(-6);

    /// <summary>Costa Rica como zona fija UTC−6: sirve también como último recurso de <see cref="ZonedTime.Resolve(string?)"/>.</summary>
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone(ZoneId, Offset, "Costa Rica", "Costa Rica");

    public static DateOnly Today(DateTimeOffset utcNow) => ZonedTime.Today(utcNow, Zone);

    /// <summary>Instante UTC en que empieza el día indicado en Costa Rica.</summary>
    public static DateTimeOffset StartOfDayUtc(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Offset).ToUniversalTime();

    /// <summary>Primer día de la semana indicado estrictamente posterior a la fecha («el viernes siguiente a la entrega»).</summary>
    public static DateOnly NextWeekdayAfter(DateOnly date, DayOfWeek weekday)
    {
        var days = (((int)weekday - (int)date.DayOfWeek) + 7) % 7;
        return date.AddDays(days == 0 ? 7 : days);
    }

    /// <summary>Día de la semana ISO (1 = lunes … 7 = domingo) a <see cref="DayOfWeek"/>.</summary>
    public static DayOfWeek FromIsoWeekday(int isoWeekday) => isoWeekday == 7 ? DayOfWeek.Sunday : (DayOfWeek)isoWeekday;
}
