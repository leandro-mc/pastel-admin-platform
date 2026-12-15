using Pastel.Modules.Identity.Features.Backups;
using Xunit;

namespace Pastel.Modules.Identity.Tests;

/// <summary>Reglas puras de «¿toca respaldar?» y de salud de los respaldos. La misma tabla de casos se ejecuta contra <c>backup-gate.sql</c> en las pruebas de integración.</summary>
public sealed class BackupScheduleTests
{
    private static DateTimeOffset Utc(string value) =>
        DateTimeOffset.Parse(value, null, System.Globalization.DateTimeStyles.AssumeUniversal);

    private static BackupGateInput Input(
        string now, string? frequency = "daily", int? hour = 7, string? success = null, string? failure = null, string? requested = null) =>
        new(Utc(now), frequency, hour, success is null ? null : Utc(success), failure is null ? null : Utc(failure), requested is null ? null : Utc(requested));

    [Theory]
    [MemberData(nameof(BackupGateCases.Rows), MemberType = typeof(BackupGateCases))]
    public void DecideFollowsTheCaseTable(BackupGateCases.Case testCase)
    {
        var decision = BackupSchedule.Decide(testCase.ToInput());

        Assert.Equal(testCase.Due, decision.Due);
        Assert.Equal(testCase.Reason, decision.Reason);
        Assert.Equal(testCase.Label, decision.Label);
    }

    [Fact]
    public void CaseTableCoversEveryReasonAndFrequency()
    {
        var reasons = BackupGateCases.All.Select(x => x.Reason).ToHashSet();
        Assert.Superset(new HashSet<string> { "requested", "slot", "none", "disabled", "backoff" }, reasons);

        var frequencies = BackupGateCases.All.Select(x => x.Frequency).ToHashSet();
        foreach (var frequency in BackupFrequencies.All)
        {
            Assert.Contains(frequency, frequencies);
        }
    }

    [Theory]
    [InlineData("daily", true)]
    [InlineData("every_6h", true)]
    [InlineData("every_12h", true)]
    [InlineData("weekly", true)]
    [InlineData("disabled", true)]
    [InlineData("Daily", false)]
    [InlineData(" daily", false)]
    [InlineData("daily ", false)]
    [InlineData("hourly", false)]
    [InlineData("every_1h", false)]
    [InlineData("'; drop table x; --", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void FrequencyParsingIsExactAndCaseSensitive(string? value, bool expected)
    {
        Assert.Equal(expected, BackupFrequencies.TryParse(value, out _));
    }

    [Fact]
    public void FrequenciesRoundTripThroughTheirWireValue()
    {
        foreach (var wire in BackupFrequencies.All)
        {
            Assert.True(BackupFrequencies.TryParse(wire, out var parsed));
            Assert.Equal(wire, BackupFrequencies.ToWire(parsed));
        }
    }

    [Theory]
    [InlineData("hourly", "daily")]
    [InlineData(null, "daily")]
    [InlineData("DAILY", "daily")]
    [InlineData("weekly", "weekly")]
    [InlineData("disabled", "disabled")]
    public void InvalidFrequencyFallsBackToDaily(string? raw, string expected)
    {
        Assert.Equal(expected, BackupFrequencies.ToWire(BackupSchedule.EffectiveFrequency(raw)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(23, 23)]
    [InlineData(24, 7)]
    [InlineData(-1, 7)]
    [InlineData(null, 7)]
    public void InvalidHourFallsBackToDefault(int? raw, int expected)
    {
        Assert.Equal(expected, BackupSchedule.EffectiveHour(raw));
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(365, 365)]
    [InlineData(6, 30)]
    [InlineData(366, 30)]
    [InlineData(0, 30)]
    [InlineData(null, 30)]
    public void InvalidRetentionFallsBackToDefault(int? raw, int expected)
    {
        Assert.Equal(expected, BackupSchedule.EffectiveRetention(raw));
    }

    [Fact]
    public void EveryAllowedRetentionIsAcceptedByTheGateRange()
    {
        foreach (var days in BackupSchedule.AllowedRetentionDays)
        {
            Assert.Equal(days, BackupSchedule.EffectiveRetention(days));
        }

        Assert.Equal(7, BackupSchedule.AllowedRetentionDays.Min());
        Assert.Equal(365, BackupSchedule.AllowedRetentionDays.Max());
    }

    [Theory]
    [InlineData("2026-12-15T06:00:00Z", "daily", 7, "2026-12-14T07:00:00Z")]
    [InlineData("2026-12-15T07:00:00Z", "daily", 7, "2026-12-15T07:00:00Z")]
    [InlineData("2026-12-15T06:59:59Z", "daily", 7, "2026-12-14T07:00:00Z")]
    [InlineData("2026-12-15T01:17:00Z", "every_6h", 7, "2026-12-15T01:00:00Z")]
    [InlineData("2026-12-15T18:59:00Z", "every_12h", 7, "2026-12-15T07:00:00Z")]
    [InlineData("2026-12-15T07:17:00Z", "weekly", 7, "2026-12-13T07:00:00Z")]
    [InlineData("2026-12-13T06:59:00Z", "weekly", 7, "2026-12-06T07:00:00Z")]
    [InlineData("2026-12-15T00:30:00Z", "daily", 0, "2026-12-15T00:00:00Z")]
    public void SlotStartIsAnchoredToThePreferredHourAndDoesNotDrift(string now, string frequency, int hour, string expected)
    {
        Assert.True(BackupFrequencies.TryParse(frequency, out var parsed));
        Assert.Equal(Utc(expected), BackupSchedule.SlotStart(Utc(now), parsed, hour));
    }

    [Fact]
    public void DisabledHasNoSlot()
    {
        Assert.Null(BackupSchedule.SlotStart(Utc("2026-12-15T07:00:00Z"), BackupFrequency.Disabled, 7));
        Assert.Null(BackupFrequencies.Period(BackupFrequency.Disabled));
        Assert.Null(BackupSchedule.StaleAfter(BackupFrequency.Disabled));
    }

    [Theory]
    [InlineData("2026-12-15T07:17:00Z", "2026-12-15T10:17:00Z")]
    [InlineData("2026-12-15T10:17:00Z", "2026-12-15T10:17:00Z")]
    [InlineData("2026-12-15T10:17:01Z", "2026-12-15T15:17:00Z")]
    [InlineData("2026-12-15T00:00:00Z", "2026-12-15T00:17:00Z")]
    [InlineData("2026-12-15T20:30:00Z", "2026-12-16T00:17:00Z")]
    [InlineData("2026-12-15T23:30:00Z", "2026-12-16T00:17:00Z")]
    public void NextGateRunIsTheNextTickOfTheFiveHourWorkflow(string moment, string expected)
    {
        Assert.Equal(Utc(expected), BackupSchedule.NextGateRun(Utc(moment)));
    }

    [Fact]
    public void NextRunAtEstimatesTheFirstTickThatWillServeTheBackup()
    {
        // Ciclo vencido: el próximo ciclo del flujo.
        Assert.Equal(
            Utc("2026-12-15T10:17:00Z"),
            BackupSchedule.NextRunAt(Input("2026-12-15T07:30:00Z", success: "2026-12-14T07:20:00Z")));

        // Ciclo cubierto: el primer ciclo del flujo del siguiente respaldo (mañana 07:00 → el ciclo de las 10:17).
        Assert.Equal(
            Utc("2026-12-16T10:17:00Z"),
            BackupSchedule.NextRunAt(Input("2026-12-15T09:00:00Z", success: "2026-12-15T07:05:00Z")));

        // Semanal: el domingo siguiente.
        Assert.Equal(
            Utc("2026-12-20T10:17:00Z"),
            BackupSchedule.NextRunAt(Input("2026-12-15T09:00:00Z", "weekly", success: "2026-12-13T07:05:00Z")));

        // Enfriamiento tras un fallo: 3 h después del fallo (11:30), en el primer ciclo posible.
        Assert.Equal(
            Utc("2026-12-15T15:17:00Z"),
            BackupSchedule.NextRunAt(Input("2026-12-15T09:17:00Z", success: "2026-12-14T07:20:00Z", failure: "2026-12-15T08:30:00Z")));

        // Solicitud inmediata, aun con los programados desactivados.
        Assert.Equal(
            Utc("2026-12-15T10:17:00Z"),
            BackupSchedule.NextRunAt(Input("2026-12-15T09:10:00Z", "disabled", requested: "2026-12-15T09:09:00Z")));

        // Desactivado y sin solicitud: nada programado.
        Assert.Null(BackupSchedule.NextRunAt(Input("2026-12-15T09:10:00Z", "disabled")));
    }

    [Fact]
    public void NextRunAtIsNeverEarlierThanNow()
    {
        foreach (var testCase in BackupGateCases.All)
        {
            var input = testCase.ToInput();
            if (BackupSchedule.NextRunAt(input) is { } next)
            {
                Assert.True(next >= input.Now, testCase.Name);
            }
        }
    }

    [Theory]
    [InlineData("daily", "2026-12-15T07:00:00Z", "2026-12-14T08:00:00Z", null, BackupHealth.Ok)]
    [InlineData("daily", "2026-12-15T07:00:00Z", "2026-12-13T07:00:00Z", null, BackupHealth.Ok)] // exactamente 2× la frecuencia
    [InlineData("daily", "2026-12-15T07:00:01Z", "2026-12-13T07:00:00Z", null, BackupHealth.Stale)]
    [InlineData("weekly", "2026-12-15T07:00:00Z", "2026-12-02T07:00:00Z", null, BackupHealth.Ok)]
    [InlineData("weekly", "2026-12-17T07:00:00Z", "2026-12-02T07:00:00Z", null, BackupHealth.Stale)]
    [InlineData("every_6h", "2026-12-15T07:00:00Z", "2026-12-14T18:00:00Z", null, BackupHealth.Stale)]
    [InlineData("daily", "2026-12-15T07:00:00Z", null, null, BackupHealth.Never)]
    [InlineData("daily", "2026-12-15T07:00:00Z", null, "2026-12-15T06:00:00Z", BackupHealth.Never)]
    [InlineData("disabled", "2026-12-15T07:00:00Z", "2026-01-01T07:00:00Z", null, BackupHealth.Disabled)]
    [InlineData("disabled", "2026-12-15T07:00:00Z", null, null, BackupHealth.Disabled)]
    [InlineData("daily", "2026-12-15T07:00:00Z", "2026-12-14T07:00:00Z", "2026-12-15T06:00:00Z", BackupHealth.Failing)]
    [InlineData("daily", "2026-12-15T07:00:00Z", "2026-12-15T05:00:00Z", "2026-12-15T04:00:00Z", BackupHealth.Ok)] // fallo anterior al éxito
    [InlineData("hourly", "2026-12-15T07:00:00Z", "2026-12-11T07:00:00Z", null, BackupHealth.Stale)] // frecuencia inválida: diaria
    public void HealthFlagsStaleFailingAndMissingBackups(string frequency, string now, string? success, string? failure, string expected)
    {
        Assert.Equal(expected, BackupSchedule.Health(Input(now, frequency, success: success, failure: failure)));
    }

    [Fact]
    public void StaleAfterIsTwiceThePeriod()
    {
        Assert.Equal(TimeSpan.FromHours(12), BackupSchedule.StaleAfter(BackupFrequency.Every6Hours));
        Assert.Equal(TimeSpan.FromHours(24), BackupSchedule.StaleAfter(BackupFrequency.Every12Hours));
        Assert.Equal(TimeSpan.FromHours(48), BackupSchedule.StaleAfter(BackupFrequency.Daily));
        Assert.Equal(TimeSpan.FromDays(14), BackupSchedule.StaleAfter(BackupFrequency.Weekly));
    }

    [Fact]
    public void RunVocabularyNeverEchoesFreeText()
    {
        Assert.Equal("success", BackupRunVocabulary.SafeStatus("success"));
        Assert.Equal("failed", BackupRunVocabulary.SafeStatus("failed"));
        Assert.Equal("failed", BackupRunVocabulary.SafeStatus("texto libre con datos internos"));
        Assert.Equal("failed", BackupRunVocabulary.SafeStatus(null));

        foreach (var label in new[] { "programado", "solicitado", "manual", "pre-deploy" })
        {
            Assert.Equal(label, BackupRunVocabulary.SafeLabel(label));
        }

        Assert.Equal("otro", BackupRunVocabulary.SafeLabel("<script>alert(1)</script>"));
        Assert.Equal("otro", BackupRunVocabulary.SafeLabel("Programado"));
        Assert.Equal("otro", BackupRunVocabulary.SafeLabel(null));

        Assert.Null(BackupRunVocabulary.SafeError("success", "dump_failed"));
        Assert.Equal("dump_failed", BackupRunVocabulary.SafeError("failed", "dump_failed"));
        Assert.Equal("unknown", BackupRunVocabulary.SafeError("failed", "texto libre con datos internos"));
        Assert.Equal("unknown", BackupRunVocabulary.SafeError("failed", null));
    }
}
