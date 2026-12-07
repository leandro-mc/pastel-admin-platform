using Pastel.Modules.Agora.Domain;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>
/// La fecha de publicación de una investigación importada: solo el formato exacto cuenta; cualquier otra cosa se descarta sin
/// error y la pieza tomará la hora en que se publique. Sin desfase se entiende hora de Costa Rica (UTC−6); el resultado va en UTC.
/// </summary>
public sealed class ImportPublishDateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("2026-03-14T09:30:00-06:00", "2026-03-14T15:30:00Z")]
    [InlineData("2026-03-14T09:30:00", "2026-03-14T15:30:00Z")]
    [InlineData("2026-03-14T09:30", "2026-03-14T15:30:00Z")]
    [InlineData("2026-03-14T15:30:00Z", "2026-03-14T15:30:00Z")]
    [InlineData("2026-03-14T09:30:00+02:00", "2026-03-14T07:30:00Z")]
    [InlineData("  2026-03-14T09:30:00-06:00  ", "2026-03-14T15:30:00Z")]
    public void AValidDateIsKeptInUtc(string input, string expected)
    {
        var parsed = ImportPublishDate.Parse(input, Now, out var note);

        Assert.Equal(DateTimeOffset.Parse(expected), parsed);
        Assert.Equal(TimeSpan.Zero, parsed!.Value.Offset);
        Assert.Null(note);
    }

    [Theory]
    [InlineData("2026-03-14")]
    [InlineData("14/03/2026 09:30")]
    [InlineData("ayer en la tarde")]
    [InlineData("2026-13-14T09:30:00-06:00")]
    [InlineData("2026-02-30T09:30:00")]
    [InlineData("2027-01-01T09:30:00-06:00")]
    [InlineData("1948-12-01T09:30:00-06:00")]
    public void AnythingElseIsDiscardedWithANote(string input)
    {
        Assert.Null(ImportPublishDate.Parse(input, Now, out var note));
        Assert.False(string.IsNullOrWhiteSpace(note));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoDateIsNotAProblem(string? input)
    {
        Assert.Null(ImportPublishDate.Parse(input, Now, out var note));
        Assert.Null(note);
    }
}
