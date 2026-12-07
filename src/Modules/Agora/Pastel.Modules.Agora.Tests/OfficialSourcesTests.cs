using Pastel.Modules.Agora.Domain;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>
/// Las noticias importadas solo pueden enlazar fuentes oficiales de Costa Rica. Esta regla es la garantía, así que se prueba también
/// contra los engaños habituales: dominios parecidos, subdominios ajenos, direcciones con usuario, http, IP y puertos.
/// </summary>
public sealed class OfficialSourcesTests
{
    [Theory]
    [InlineData("https://www.bccr.fi.cr/noticias/nota-1", "bccr.fi.cr")]
    [InlineData("https://www.presidencia.go.cr/comunicados/2026/12/algo", "presidencia.go.cr")]
    [InlineData("https://pj.poder-judicial.go.cr/a", "pj.poder-judicial.go.cr")]
    [InlineData("https://hacienda.go.cr", "hacienda.go.cr")]
    [InlineData("https://ucr.ac.cr/noticias/x", "ucr.ac.cr")]
    [InlineData("https://www.ccss.sa.cr/noticias?id=3", "ccss.sa.cr")]
    [InlineData("https://sitios.ccss.sa.cr/x", "sitios.ccss.sa.cr")]
    [InlineData("https://inec.cr/documento", "inec.cr")]
    [InlineData("https://WWW.BCCR.FI.CR/Notas", "bccr.fi.cr")]
    [InlineData("https://www.bccr.fi.cr./notas", "bccr.fi.cr")]
    public void AnOfficialAddressIsAccepted(string url, string host)
    {
        Assert.True(OfficialSources.IsOfficial(url, null, out var found));
        Assert.Equal(host, found);
    }

    [Theory]
    [InlineData("http://www.bccr.fi.cr/noticias")] // sin cifrado
    [InlineData("https://bccr.fi.cr.otro-sitio.com/nota")] // el dominio oficial es solo el comienzo
    [InlineData("https://malobccr.fi.cr/nota")] // termina parecido, pero es otro dominio
    [InlineData("https://www.go.cr.estafa.com/")]
    [InlineData("https://go.cr/")] // el sufijo solo, sin institución
    [InlineData("https://estafago.cr/")]
    [InlineData("https://www.nacion.com/nota")] // prensa: no es fuente oficial
    [InlineData("https://www.crhoy.com/nota")]
    [InlineData("https://www.facebook.com/presidenciacr/posts/1")] // una red social, aunque la cuenta sea oficial
    [InlineData("https://bit.ly/3abc")] // acortador
    [InlineData("https://www.google.com/url?q=https://www.bccr.fi.cr/")] // buscador o redirección
    [InlineData("https://usuario:clave@www.bccr.fi.cr/nota")]
    [InlineData("https://www.bccr.fi.cr@otro.com/nota")]
    [InlineData("https://www.bccr.fi.cr:8443/nota")]
    [InlineData("https://192.168.0.10/nota")]
    [InlineData("https://[::1]/nota")]
    [InlineData("https://localhost/nota")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://www.bccr.fi.cr/nota")]
    [InlineData("//www.bccr.fi.cr/nota")]
    [InlineData("www.bccr.fi.cr/nota")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void ADeceptiveOrNonOfficialAddressIsRejected(string? url)
    {
        Assert.False(OfficialSources.IsOfficial(url, null, out var host));
        Assert.Equal(string.Empty, host);
    }

    [Fact]
    public void ExtraHostsFromConfigurationAreAcceptedWithTheirSubdomainsOnly()
    {
        string[] extra = ["Instituto.example.org", " .otra.org. "];

        Assert.True(OfficialSources.IsOfficial("https://instituto.example.org/a", extra, out _));
        Assert.True(OfficialSources.IsOfficial("https://www.instituto.example.org/a", extra, out _));
        Assert.True(OfficialSources.IsOfficial("https://otra.org/a", extra, out _));
        Assert.False(OfficialSources.IsOfficial("https://example.org/a", extra, out _));
        Assert.False(OfficialSources.IsOfficial("https://noinstituto.example.org/a", extra, out _));
        Assert.False(OfficialSources.IsOfficial("https://instituto.example.org/a", null, out _));
    }

    [Fact]
    public void TheListingShowsWildcardsExtraHostsAndNoDuplicates()
    {
        var listing = OfficialSources.Listing(["bccr.fi.cr", "nuevo.go.cr"]);

        Assert.Contains("*.go.cr", listing);
        Assert.Contains("*.ac.cr", listing);
        Assert.Contains("nuevo.go.cr", listing);
        Assert.Single(listing, "bccr.fi.cr");
    }

    [Theory]
    [InlineData("https://www.bccr.fi.cr/a/b/?utm_source=x&id=7&fbclid=Z#parte", "https://www.bccr.fi.cr/a/b/?id=7")]
    [InlineData("  https://WWW.Bccr.fi.cr/a  ", "https://www.bccr.fi.cr/a")]
    [InlineData("https://www.bccr.fi.cr/a?utm_medium=correo", "https://www.bccr.fi.cr/a")]
    public void CleaningKeepsTheAddressButDropsTrackingAndFragment(string input, string expected) =>
        Assert.Equal(expected, OfficialSources.Clean(input));

    [Theory]
    [InlineData("https://www.bccr.fi.cr/a/b/", "https://bccr.fi.cr/a/b")]
    [InlineData("https://bccr.fi.cr/a/b?utm_source=x", "https://www.bccr.fi.cr/a/b/")]
    [InlineData("https://BCCR.fi.cr/a/b#x", "https://www.bccr.fi.cr/a/b")]
    public void TheSameNewsWrittenTwoWaysHasTheSameKey(string first, string second) =>
        Assert.Equal(OfficialSources.Key(first), OfficialSources.Key(second));

    [Fact]
    public void DifferentPagesOrQueriesKeepDifferentKeys()
    {
        Assert.NotEqual(OfficialSources.Key("https://bccr.fi.cr/a?id=1"), OfficialSources.Key("https://bccr.fi.cr/a?id=2"));
        Assert.NotEqual(OfficialSources.Key("https://bccr.fi.cr/a"), OfficialSources.Key("https://bccr.fi.cr/b"));
    }
}
