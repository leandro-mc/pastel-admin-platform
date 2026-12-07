using Pastel.Modules.Agora.Features.Public;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>
/// El cursor del flujo: vuelve exactamente la misma posición (en UTC, al microsegundo que guarda PostgreSQL) y cualquier texto
/// alterado o ajeno se rechaza en vez de interpretarse.
/// </summary>
public sealed class FeedCursorTests
{
    [Fact]
    public void ACursorRoundTripsToTheSamePosition()
    {
        var cursor = new FeedCursor(new DateTimeOffset(2026, 12, 7, 15, 30, 12, 345, TimeSpan.Zero).AddTicks(6780), 3, Guid.CreateVersion7());

        Assert.True(FeedCursor.TryParse(cursor.ToString(), out var parsed));
        Assert.Equal(cursor, parsed);
        Assert.Equal(TimeSpan.Zero, parsed!.PublishedAt.Offset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-es-un-cursor")]
    [InlineData("%%%")]
    [InlineData("MTIzNA")] // «1234»: le faltan partes
    [InlineData("LTEuMC4wMDAwMDAwMDAwMDAwMDAwMDAwMDAwMDAwMDAwMDAwMA")] // «-1.0.<guid>»: fecha negativa
    [InlineData("MS4wLnh5eg")] // «1.0.xyz»: identificador inválido
    public void ATamperedOrForeignCursorIsRejected(string text)
    {
        Assert.False(FeedCursor.TryParse(text, out var cursor));
        Assert.Null(cursor);
    }

    [Fact]
    public void AnOversizedCursorIsRejectedBeforeDecoding() =>
        Assert.False(FeedCursor.TryParse(new string('A', 121), out _));
}
