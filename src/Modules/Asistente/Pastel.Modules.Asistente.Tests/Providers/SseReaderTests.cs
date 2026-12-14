using Pastel.Modules.Asistente.Providers.Http;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class SseReaderTests
{
    [Theory]
    [InlineData("a: 1\n\ndata: x\n\n")]
    [InlineData(": ping\r\n\r\nevent: e\r\ndata: x\r\n\r\n")]
    [InlineData("event: e\rdata: x\r\r")]
    public async Task SseReaderHandlesCommentsAndAllLineEndings(string raw)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(raw));
        var reader = new SseReader(stream);

        var first = await reader.ReadEventAsync(CancellationToken.None);

        Assert.Equal("x", first!.Value.Data);
        Assert.Null(await reader.ReadEventAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SseReaderJoinsMultilineDataAndDiscardsAnIncompleteEvent()
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("event: m\ndata: uno\ndata: dos\n\ndata: sin cierre"));
        var reader = new SseReader(stream);

        var first = await reader.ReadEventAsync(CancellationToken.None);

        Assert.Equal(("m", "uno\ndos"), (first!.Value.Name, first.Value.Data));
        Assert.Null(await reader.ReadEventAsync(CancellationToken.None));
    }
}
