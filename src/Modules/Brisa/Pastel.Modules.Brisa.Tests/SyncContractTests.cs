using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Domain;
using Xunit;

namespace Pastel.Modules.Brisa.Tests;

/// <summary>
/// Contrato de sincronización con el cliente móvil (ficha §7): los instantes que propone un cliente sin conexión van acotados
/// (nunca futuros ni de antes del año 2000), el cursor de la lista es opaco y estricto, y la importación conserva el cierre real.
/// </summary>
public sealed class SyncContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("2026-12-01T15:04:05Z", true)]
    [InlineData("2026-12-01T09:04:05-06:00", true)]
    [InlineData("2026-12-01T15:04:05.123Z", true)]
    [InlineData("2026-12-01T15:04:05", false)] // sin zona: ambiguo
    [InlineData("2026-12-01", false)]
    [InlineData("hoy", false)]
    [InlineData("", false)]
    public void Client_instants_must_be_iso_8601_with_a_zone(string text, bool valid) =>
        Assert.Equal(valid, ClientInstants.TryParse(text, out _));

    [Fact]
    public void Instants_are_bounded_never_future_and_never_before_the_floor()
    {
        // Pasado razonable: se conserva tal cual (en UTC).
        Assert.True(ClientInstants.TryBound(Now.AddDays(-30), Now, out var past));
        Assert.Equal(Now.AddDays(-30), past);

        // Reloj del teléfono unos minutos adelantado: se recorta a «ahora», nunca queda en el futuro.
        Assert.True(ClientInstants.TryBound(Now.AddMinutes(4), Now, out var skewed));
        Assert.Equal(Now, skewed);

        // Más allá del margen de reloj, o antes del piso: se rechaza.
        Assert.False(ClientInstants.TryBound(Now.AddMinutes(6), Now, out _));
        Assert.False(ClientInstants.TryBound(Now.AddDays(1), Now, out _));
        Assert.False(ClientInstants.TryBound(new DateTimeOffset(1999, 12, 31, 23, 59, 59, TimeSpan.Zero), Now, out _));
        Assert.False(ClientInstants.TryBound(DateTimeOffset.UnixEpoch, Now, out _));
    }

    [Fact]
    public void The_cursor_round_trips_and_rejects_anything_else()
    {
        var cursor = new TaskCursor(new DateTimeOffset(2026, 12, 15, 18, 0, 0, 123, TimeSpan.Zero).AddTicks(4560), Guid.NewGuid());

        var text = cursor.Encode();
        Assert.True(TaskCursor.TryDecode(text, out var decoded));
        Assert.Equal(cursor, decoded);
        Assert.DoesNotContain(text, c => c is '+' or '/' or '=');

        Assert.False(TaskCursor.TryDecode(null, out _));
        Assert.False(TaskCursor.TryDecode("", out _));
        Assert.False(TaskCursor.TryDecode("no es un cursor", out _));
        Assert.False(TaskCursor.TryDecode("djF8MXwx", out _)); // «v1|1|1»: Guid inválido
        Assert.False(TaskCursor.TryDecode(new string('A', 400), out _));
    }

    [Fact]
    public void Import_keeps_the_real_completion_instant_of_done_tasks_and_ignores_it_on_open_ones()
    {
        var done = new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.Zero);
        var content = $$"""
            [
             {"id":"7d1f3a52-9c40-4e6b-8a17-2b5c0e9d4f01","title":"Hecha","scheduledDate":"2026-12-10","completed":true,"completedAt":{{done.ToUnixTimeMilliseconds()}},"createdAt":1792278000000},
             {"id":"a3c8e2b9-51d7-4f06-9b3e-6e1a7c2d8f02","title":"Abierta","scheduledDate":"2026-12-10","completed":false,"completedAt":{{done.ToUnixTimeMilliseconds()}},"createdAt":1792278000000},
             {"id":"5e9b0c47-2a8d-4d13-a6f5-3c7b1e0a9d03","title":"Hecha sin cierre","scheduledDate":"2026-12-10","completed":true,"createdAt":1792278000000}
            ]
            """;

        var analysis = ImportParser.Parse(content, Now);

        Assert.True(analysis.Accepted);
        Assert.Equal(done, analysis.Records.Single(r => r.Title == "Hecha").CompletedAt);
        Assert.Null(analysis.Records.Single(r => r.Title == "Abierta").CompletedAt);
        Assert.Null(analysis.Records.Single(r => r.Title == "Hecha sin cierre").CompletedAt);
        var warning = Assert.Single(analysis.Warnings);
        Assert.Equal("completedAt", warning.Field);
        Assert.Equal(2, warning.Row);
    }

    [Theory]
    [InlineData(1)] // futuro lejano
    [InlineData(-1)] // 1970
    public void Import_rejects_an_out_of_bounds_completion_instant_and_nothing_is_imported(int direction)
    {
        var instant = direction > 0 ? Now.AddDays(2) : DateTimeOffset.UnixEpoch;
        var content = $$"""
            [{"id":"7d1f3a52-9c40-4e6b-8a17-2b5c0e9d4f01","title":"Hecha","scheduledDate":"2026-12-10","completed":true,"completedAt":{{instant.ToUnixTimeMilliseconds()}},"createdAt":1792278000000}]
            """;

        var analysis = ImportParser.Parse(content, Now);

        Assert.False(analysis.Accepted);
        Assert.Empty(analysis.Records);
        Assert.Equal("completedAt", Assert.Single(analysis.Errors).Field);
    }

    [Fact]
    public void A_stored_task_matches_the_file_only_if_the_completion_instant_matches_when_the_file_carries_one()
    {
        var done = new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.Zero);
        var record = new ImportRecord(
            1, Guid.NewGuid(), "Hecha", "", new DateOnly(2026, 12, 10), null, TaskPriority.Medium, "#DDE8D5", true, null, done);
        BrisaTask Stored(DateTimeOffset? completedAt) => new()
        {
            Id = record.Id,
            Title = "Hecha",
            ColorHex = "#DDE8D5",
            ScheduledDate = new DateOnly(2026, 12, 10),
            IsCompleted = true,
            CompletedAt = completedAt,
        };

        Assert.True(record.SameAs(Stored(done)));
        Assert.False(record.SameAs(Stored(done.AddHours(1))));
        Assert.False(record.SameAs(Stored(null)));
        Assert.True((record with { CompletedAt = null }).SameAs(Stored(done.AddHours(1)))); // el archivo no lo trae: no se compara
    }
}
