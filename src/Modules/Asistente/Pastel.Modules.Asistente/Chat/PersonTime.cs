namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// El «hoy» de la persona: la zona horaria que eligió en «Mi cuenta» y, si no eligió o ya no se reconoce en este sistema,
/// la predeterminada de la plataforma (Costa Rica). Nunca falla: un turno no se cae por una zona desconocida.
/// </summary>
internal static class PersonTime
{
    public const string DefaultZoneId = "America/Costa_Rica";

    private static readonly TimeZoneInfo Default = ResolveDefault();

    /// <summary>Hora local de la persona y el identificador de la zona que se usó (el que se muestra al modelo).</summary>
    public static (DateTimeOffset Local, string ZoneId) Now(DateTimeOffset utcNow, string? zoneId)
    {
        if (!string.IsNullOrWhiteSpace(zoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone))
        {
            return (TimeZoneInfo.ConvertTime(utcNow, zone), zoneId);
        }

        return (TimeZoneInfo.ConvertTime(utcNow, Default), DefaultZoneId);
    }

    private static TimeZoneInfo ResolveDefault()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(DefaultZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone(DefaultZoneId, TimeSpan.FromHours(-6), "Costa Rica", "Costa Rica");
        }
    }
}
