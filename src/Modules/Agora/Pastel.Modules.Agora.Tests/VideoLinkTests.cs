using Pastel.Modules.Agora.Domain;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>Solo se guarda proveedor e identificador de direcciones conocidas: nada arbitrario llega a un marco incrustado.</summary>
public sealed class VideoLinkTests
{
    [Theory]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "YouTube", "dQw4w9WgXcQ")]
    [InlineData("https://vimeo.com/76979871", "Vimeo", "76979871")]
    [InlineData("https://player.vimeo.com/video/76979871?h=abc", "Vimeo", "76979871")]
    [InlineData("https://www.tiktok.com/@cuenta/video/6718335390845095173?x=1", "TikTok", "6718335390845095173")]
    [InlineData("https://www.tiktok.com/player/v1/6718335390845095173", "TikTok", "6718335390845095173")]
    public void AKnownAddressIsReducedToProviderAndId(string input, string provider, string id)
    {
        Assert.True(VideoLink.TryParse(input, out var parsedProvider, out var parsedId));
        Assert.Equal(provider, parsedProvider.ToString());
        Assert.Equal(id, parsedId);
    }

    [Theory]
    [InlineData("https://vimeo.com.evil.example/76979871")]
    [InlineData("http://vimeo.com/76979871")]
    [InlineData("https://user:pass@vimeo.com/76979871")]
    [InlineData("https://vimeo.com/76979871%22%3E")]
    [InlineData("https://vm.tiktok.com/abc123/")]
    [InlineData("https://www.tiktok.com/@cuenta/video/12")]
    [InlineData("https://www.facebook.com/watch?v=10153231379946729")]
    [InlineData("76979871")]
    [InlineData("javascript:alert(1)")]
    public void AnythingElseIsRejected(string input)
    {
        Assert.False(VideoLink.TryParse(input, out _, out var id));
        Assert.Equal(string.Empty, id);
    }
}
