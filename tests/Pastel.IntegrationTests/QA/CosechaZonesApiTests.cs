using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pastel.SharedKernel;
using Xunit;
using static Pastel.IntegrationTests.QA.CosechaQa;
using static Pastel.IntegrationTests.QA.QaSupport;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Fechas de Cosecha por HTTP contra PostgreSQL: el «hoy» de quien consulta sale de su zona de «Mi cuenta» y nunca falla, y las
/// fechas guardadas o que deciden algo compartido siguen en el día del negocio (Costa Rica), vea la hora que vea la persona
/// (<c>src/Modules/Cosecha/MODULE.md</c>, «Fechas y zonas»). El reloj se fija después de iniciar sesión: la sesión se emite con la hora real.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class CosechaZonesApiTests : IClassFixture<IdentityApiFactory>, IDisposable
{
    /// <summary>03:30 UTC: 21:30 del 15 en Costa Rica y ya 12:30 del 16 en Tokio.</summary>
    private static readonly DateTimeOffset NearMidnightInCostaRica = new(2026, 12, 16, 3, 30, 0, TimeSpan.Zero);

    private readonly SwitchableClock _clock = new();
    private readonly AgentsKit _kit;

    public CosechaZonesApiTests(IdentityApiFactory factory) =>
        _kit = new AgentsKit(
            factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(_clock);
            })),
            "cosecha");

    public void Dispose() => _kit.Dispose();

    [RequiresPostgresFact]
    public async Task The_today_screen_follows_the_zone_of_the_account_and_never_fails()
    {
        var accounts = new List<(HttpClient Client, string Expected)>();
        foreach (var (zone, expected) in new (string? Zone, string Expected)[]
        {
            ("Asia/Tokyo", "2026-12-16"),
            ("America/Costa_Rica", "2026-12-15"),
            (null, "2026-12-15"),
            ("Not/AZone", "2026-12-15"),
        })
        {
            accounts.Add((await SignedInAsync(ManagerPermissions, zone), expected));
        }

        _clock.Fix(NearMidnightInCostaRica);
        foreach (var (client, expected) in accounts)
        {
            Assert.Equal(expected, (await GetJsonAsync(client, "/api/cosecha/today")).GetProperty("today").GetString());
        }
    }

    [RequiresPostgresFact]
    public async Task A_zone_with_daylight_saving_time_changes_its_day_with_the_season()
    {
        using var newYork = await SignedInAsync(ManagerPermissions, "America/New_York");
        using var costaRica = await SignedInAsync(ManagerPermissions, null);

        // 04:30 UTC de julio: 00:30 del 1 en Nueva York (UTC−4) y 22:30 del 30 de junio en Costa Rica (UTC−6).
        _clock.Fix(new DateTimeOffset(2026, 7, 1, 4, 30, 0, TimeSpan.Zero));
        Assert.Equal("2026-07-01", (await GetJsonAsync(newYork, "/api/cosecha/today")).GetProperty("today").GetString());
        Assert.Equal("2026-06-30", (await GetJsonAsync(costaRica, "/api/cosecha/today")).GetProperty("today").GetString());

        // 04:30 UTC de enero: 23:30 del 31 de diciembre en Nueva York (UTC−5), así que el día de Nueva York ya no se adelanta.
        _clock.Fix(new DateTimeOffset(2027, 1, 1, 4, 30, 0, TimeSpan.Zero));
        Assert.Equal("2026-12-31", (await GetJsonAsync(newYork, "/api/cosecha/today")).GetProperty("today").GetString());
    }

    [RequiresPostgresFact]
    public async Task Saved_dates_and_shared_rules_stay_on_the_business_day_whatever_the_zone_of_the_person()
    {
        using var tokyo = await SignedInAsync(ManagerPermissions, "Asia/Tokyo");
        _clock.Fix(NearMidnightInCostaRica);
        Assert.Equal("2026-12-16", (await GetJsonAsync(tokyo, "/api/cosecha/today")).GetProperty("today").GetString());

        // Para Tokio ya es 16, pero en Costa Rica no: un pago con fecha del 16 es futuro para todos y el del 15 no lo es.
        var unknownProducer = Guid.NewGuid();
        using (var future = await SendAsync(tokyo, HttpMethod.Post, "/api/cosecha/settlements/payments", new { producerId = unknownProducer, paidOn = "2026-12-16", amountCrc = 1000m, method = "Cash" }))
        {
            var problem = await AssertProblemAsync(future, HttpStatusCode.BadRequest);
            Assert.Contains("paidOn", problem.GetProperty("errors").EnumerateObject().Select(error => error.Name));
        }

        using (var sameDay = await SendAsync(tokyo, HttpMethod.Post, "/api/cosecha/settlements/payments", new { producerId = unknownProducer, paidOn = "2026-12-15", amountCrc = 1000m, method = "Cash" }))
        {
            // La fecha pasa la validación; falla recién después, porque el productor no existe.
            Assert.Equal(HttpStatusCode.NotFound, sameDay.StatusCode);
        }

        // Una vigencia del 14 está atrasada para todas las personas, también para quien ya vive el 16.
        using var backdated = await SendAsync(tokyo, HttpMethod.Post, "/api/cosecha/policy/payment", new { effectiveFrom = "2026-12-14", ratified = false });
        var backdatedProblem = await AssertProblemAsync(backdated, HttpStatusCode.BadRequest);
        Assert.Equal("cosecha.policy.backdated", backdatedProblem.GetProperty("code").GetString());
    }

    [RequiresPostgresFact]
    public async Task The_csv_file_name_carries_the_day_of_the_person_who_downloads_it()
    {
        using var tokyo = await SignedInAsync(ManagerPermissions, "Asia/Tokyo");
        using var costaRica = await SignedInAsync(ManagerPermissions, null);
        _clock.Fix(NearMidnightInCostaRica);

        using var forTokyo = await SendAsync(tokyo, HttpMethod.Get, "/api/cosecha/reports/shipments/csv");
        using var forCostaRica = await SendAsync(costaRica, HttpMethod.Get, "/api/cosecha/reports/shipments/csv");

        Assert.Equal(HttpStatusCode.OK, forTokyo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, forCostaRica.StatusCode);
        Assert.Equal("cosecha-shipments-2026-12-16.csv", forTokyo.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("cosecha-shipments-2026-12-15.csv", forCostaRica.Content.Headers.ContentDisposition?.FileName);
    }

    private async Task<HttpClient> SignedInAsync(string[] permissions, string? timeZoneId)
    {
        var account = await CreateAccountAsync(_kit.Factory.Services, permissions, timeZoneId);
        var client = _kit.Anonymous();
        await LoginAsync(client, account.Email, account.Password);
        return client;
    }

    /// <summary>La hora real hasta que una prueba la fija: iniciar sesión necesita el reloj verdadero.</summary>
    private sealed class SwitchableClock : IClock
    {
        private DateTimeOffset? _fixed;

        public DateTimeOffset UtcNow => _fixed ?? DateTimeOffset.UtcNow;

        public void Fix(DateTimeOffset now) => _fixed = now;
    }
}
