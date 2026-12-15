using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Platform.Security;
using Pastel.SharedKernel;
using Xunit;

namespace Pastel.Modules.Cosecha.Tests;

/// <summary>
/// El «hoy» de la persona sale de su zona de «Mi cuenta» y el día del negocio queda en Costa Rica
/// (<c>src/Modules/Cosecha/MODULE.md</c>, «Fechas y zonas»).
/// </summary>
public sealed class ZonedTimeTests
{
    private static readonly DateTimeOffset NearMidnightInCostaRica = new(2026, 12, 16, 3, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Today_is_the_calendar_date_in_the_zone_of_the_person()
    {
        // 03:30 UTC es 21:30 del 15 en Costa Rica, 12:30 del 16 en Tokio y 16:30 del 16 en Auckland (verano).
        Assert.Equal(new DateOnly(2026, 12, 15), ZonedTime.Today(NearMidnightInCostaRica, ZonedTime.Resolve("America/Costa_Rica")));
        Assert.Equal(new DateOnly(2026, 12, 16), ZonedTime.Today(NearMidnightInCostaRica, ZonedTime.Resolve("Asia/Tokyo")));
        Assert.Equal(new DateOnly(2026, 12, 16), ZonedTime.Today(NearMidnightInCostaRica, ZonedTime.Resolve("Pacific/Auckland")));
        Assert.Equal(new DateOnly(2026, 12, 16), ZonedTime.Today(NearMidnightInCostaRica, ZonedTime.Resolve("UTC")));
    }

    [Fact]
    public void A_zone_with_daylight_saving_time_moves_its_day_boundary_with_the_season()
    {
        var newYork = ZonedTime.Resolve("America/New_York");

        // Misma hora UTC: en enero (UTC−5) todavía es el día anterior; en julio (UTC−4) ya empezó el día.
        Assert.Equal(new DateOnly(2025, 12, 31), ZonedTime.Today(new DateTimeOffset(2026, 1, 1, 4, 30, 0, TimeSpan.Zero), newYork));
        Assert.Equal(new DateOnly(2026, 7, 1), ZonedTime.Today(new DateTimeOffset(2026, 7, 1, 4, 30, 0, TimeSpan.Zero), newYork));
        Assert.Equal(TimeSpan.FromHours(-5), ZonedTime.InZone(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero), newYork).Offset);
        Assert.Equal(TimeSpan.FromHours(-4), ZonedTime.InZone(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero), newYork).Offset);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("../../etc/passwd")]
    [InlineData("America/Costa_Rica\0")]
    [InlineData("America\\Costa_Rica")]
    public void A_missing_or_invalid_zone_falls_back_to_costa_rica_without_throwing(string? zoneId)
    {
        var zone = ZonedTime.Resolve(zoneId);

        Assert.Equal(TimeSpan.FromHours(-6), zone.BaseUtcOffset);
        Assert.Equal(new DateOnly(2026, 12, 15), ZonedTime.Today(NearMidnightInCostaRica, zone));
    }

    [Fact]
    public void A_zone_id_that_is_too_long_falls_back_to_costa_rica()
    {
        Assert.Same(CostaRicaTime.Zone, ZonedTime.Resolve("America/" + new string('A', 80)));
    }

    [Fact]
    public void A_system_without_the_zone_database_falls_back_to_fixed_costa_rica()
    {
        var withoutTzdata = ZonedTime.Resolve("Europe/Madrid", _ => null);
        var failing = ZonedTime.Resolve("Europe/Madrid", _ => throw new InvalidTimeZoneException("datos dañados"));

        Assert.Same(CostaRicaTime.Zone, withoutTzdata);
        Assert.Same(CostaRicaTime.Zone, failing);
        Assert.False(withoutTzdata.SupportsDaylightSavingTime);
        Assert.Equal(new DateOnly(2026, 12, 15), ZonedTime.Today(NearMidnightInCostaRica, withoutTzdata));
    }

    [Fact]
    public void The_business_day_is_fixed_costa_rica_whatever_the_zone_of_the_person()
    {
        Assert.Equal(new DateOnly(2026, 12, 15), CostaRicaTime.Today(new DateTimeOffset(2026, 12, 16, 5, 59, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 12, 16), CostaRicaTime.Today(new DateTimeOffset(2026, 12, 16, 6, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 6, 0, 0, TimeSpan.Zero), CostaRicaTime.StartOfDayUtc(new DateOnly(2026, 12, 16)));
        Assert.False(CostaRicaTime.Zone.SupportsDaylightSavingTime);
    }

    [Fact]
    public void Person_time_uses_the_account_zone_and_the_clock()
    {
        var tokyo = new PersonTime(new StubUser("Asia/Tokyo"), new StubClock(NearMidnightInCostaRica));
        var costaRica = new PersonTime(new StubUser("America/Costa_Rica"), new StubClock(NearMidnightInCostaRica));

        Assert.Equal(new DateOnly(2026, 12, 16), tokyo.Today);
        Assert.Equal(new DateOnly(2026, 12, 15), costaRica.Today);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Not/AZone")]
    public void Person_time_without_a_usable_zone_is_costa_rica(string? zoneId)
    {
        var person = new PersonTime(new StubUser(zoneId), new StubClock(NearMidnightInCostaRica));

        Assert.Equal(new DateOnly(2026, 12, 15), person.Today);
        Assert.Equal(TimeSpan.FromHours(-6), person.Zone.BaseUtcOffset);
    }

    [Fact]
    public void A_csv_writes_instants_in_the_zone_of_the_person_and_leaves_dates_alone()
    {
        var tokyo = ZonedTime.Resolve("Asia/Tokyo");
        var costaRica = ZonedTime.Resolve("America/Costa_Rica");

        Assert.Equal("2026-12-16 12:30", CsvDocument.Cell(NearMidnightInCostaRica, tokyo));
        Assert.Equal("2026-12-15 21:30", CsvDocument.Cell(NearMidnightInCostaRica, costaRica));
        Assert.Equal("2026-12-15", CsvDocument.Cell(new DateOnly(2026, 12, 15), tokyo));
        Assert.Equal("2026-12-15", CsvDocument.Cell(new DateOnly(2026, 12, 15), costaRica));
    }

    private sealed class StubUser(string? timeZoneId) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid? UserId => Guid.Parse("00000000-0000-0000-0000-000000000001");

        public string? DisplayName => "Persona de prueba";

        public string? ClientIp => null;

        public string? TimeZoneId => timeZoneId;

        public Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class StubClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
