using Pastel.Modules.Agora.Domain;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>
/// Las noticias importadas solo pueden enlazar fuentes oficiales de Costa Rica o medios de prensa costarricenses autorizados. Esta
/// regla es la garantía, así que se prueba también contra los engaños habituales: dominios parecidos, subdominios ajenos, direcciones
/// con usuario, http, IP y puertos, y medios homónimos de otros países.
/// </summary>
public sealed class NewsSourcesTests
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
    [InlineData("https://estadonacion.or.cr/informe", "estadonacion.or.cr")]
    [InlineData("https://WWW.BCCR.FI.CR/Notas", "bccr.fi.cr")]
    [InlineData("https://www.bccr.fi.cr./notas", "bccr.fi.cr")]
    public void AnOfficialAddressIsAccepted(string url, string host)
    {
        Assert.True(NewsSources.IsOfficial(url, null, out var found));
        Assert.Equal(host, found);

        Assert.True(NewsSources.TryClassify(url, null, null, out var kind, out var classified));
        Assert.Equal(NewsSourceKind.Official, kind);
        Assert.Equal(host, classified);
    }

    [Theory]
    [InlineData("https://www.nacion.com/economia/nota", "nacion.com")]
    [InlineData("https://www.crhoy.com/nacionales/nota/", "crhoy.com")]
    [InlineData("https://www.teletica.com/nota-1", "teletica.com")]
    [InlineData("https://noticias.repretel.com/nota", "noticias.repretel.com")]
    [InlineData("https://elmundo.cr/costa-rica/nota", "elmundo.cr")]
    [InlineData("https://www.elpais.cr/nota", "elpais.cr")]
    [InlineData("https://www.semanariouniversidad.com/pais/nota", "semanariouniversidad.com")]
    [InlineData("https://WWW.NACION.COM/Nota", "nacion.com")]
    public void AReliableCostaRicanOutletIsAcceptedAsPress(string url, string host)
    {
        Assert.True(NewsSources.TryClassify(url, null, null, out var kind, out var found));
        Assert.Equal(NewsSourceKind.Press, kind);
        Assert.Equal(host, found);

        // Prensa no es fuente oficial: IsOfficial solo dice sí a las instituciones.
        Assert.False(NewsSources.IsOfficial(url, null, out var official));
        Assert.Equal(string.Empty, official);
    }

    [Theory]
    [InlineData("http://www.bccr.fi.cr/noticias")] // sin cifrado
    [InlineData("http://www.nacion.com/economia/nota")]
    [InlineData("https://bccr.fi.cr.otro-sitio.com/nota")] // el dominio oficial es solo el comienzo
    [InlineData("https://nacion.com.estafa.com/nota")]
    [InlineData("https://malobccr.fi.cr/nota")] // termina parecido, pero es otro dominio
    [InlineData("https://malnacion.com/nota")]
    [InlineData("https://www.go.cr.estafa.com/")]
    [InlineData("https://go.cr/")] // el sufijo solo, sin institución
    [InlineData("https://estafago.cr/")]
    [InlineData("https://www.elpais.com/nota")] // homónimo de otro país: solo vale elpais.cr
    [InlineData("https://www.lanacion.com.ar/nota")]
    [InlineData("https://www.lateja.cr/nota")] // un medio que no está en la lista
    [InlineData("https://elblogdealguien.blogspot.com/nota")]
    [InlineData("https://news.google.com/articles/abc")] // agregador
    [InlineData("https://www.facebook.com/presidenciacr/posts/1")] // una red social, aunque la cuenta sea oficial
    [InlineData("https://www.youtube.com/watch?v=AAAAAAAAAAA")]
    [InlineData("https://bit.ly/3abc")] // acortador
    [InlineData("https://www.google.com/url?q=https://www.bccr.fi.cr/")] // buscador o redirección
    [InlineData("https://usuario:clave@www.bccr.fi.cr/nota")]
    [InlineData("https://www.bccr.fi.cr@otro.com/nota")]
    [InlineData("https://www.nacion.com@otro.com/nota")]
    [InlineData("https://www.bccr.fi.cr:8443/nota")]
    [InlineData("https://www.nacion.com:8443/nota")]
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
    public void ADeceptiveOrUnlistedAddressIsRejected(string? url)
    {
        Assert.False(NewsSources.TryClassify(url, null, null, out _, out var host));
        Assert.Equal(string.Empty, host);
        Assert.False(NewsSources.IsOfficial(url, null, out var official));
        Assert.Equal(string.Empty, official);
    }

    [Fact]
    public void ExtraOfficialHostsFromConfigurationAreAcceptedWithTheirSubdomainsOnly()
    {
        string[] extra = ["Instituto.example.org", " .otra.org. "];

        Assert.True(NewsSources.IsOfficial("https://instituto.example.org/a", extra, out _));
        Assert.True(NewsSources.IsOfficial("https://www.instituto.example.org/a", extra, out _));
        Assert.True(NewsSources.IsOfficial("https://otra.org/a", extra, out _));
        Assert.False(NewsSources.IsOfficial("https://example.org/a", extra, out _));
        Assert.False(NewsSources.IsOfficial("https://noinstituto.example.org/a", extra, out _));
        Assert.False(NewsSources.IsOfficial("https://instituto.example.org/a", null, out _));
    }

    [Fact]
    public void ExtraPressHostsFromConfigurationAreAcceptedAsPressWithTheirSubdomainsOnly()
    {
        string[] extra = ["MiNoticiero.cr", " .otro-medio.cr. "];

        Assert.True(NewsSources.TryClassify("https://www.minoticiero.cr/a", null, extra, out var kind, out var host));
        Assert.Equal(NewsSourceKind.Press, kind);
        Assert.Equal("minoticiero.cr", host);
        Assert.True(NewsSources.TryClassify("https://noticias.otro-medio.cr/a", null, extra, out _, out _));
        Assert.False(NewsSources.TryClassify("https://nominoticiero.cr/a", null, extra, out _, out _));
        Assert.False(NewsSources.TryClassify("https://minoticiero.cr/a", null, null, out _, out _));

        // Un dominio de prensa extra no se vuelve oficial.
        Assert.False(NewsSources.IsOfficial("https://minoticiero.cr/a", null, out _));
    }

    [Fact]
    public void OfficialWinsWhenAnAddressIsListedAsBoth()
    {
        string[] extra = ["bccr.fi.cr"];

        Assert.True(NewsSources.TryClassify("https://www.bccr.fi.cr/a", null, extra, out var kind, out _));
        Assert.Equal(NewsSourceKind.Official, kind);
    }

    [Fact]
    public void TheListingsShowWildcardsExtraHostsAndNoDuplicates()
    {
        var official = NewsSources.Listing(["bccr.fi.cr", "nuevo.go.cr"]);
        Assert.Contains("*.go.cr", official);
        Assert.Contains("*.ac.cr", official);
        Assert.Contains("nuevo.go.cr", official);
        Assert.Single(official, "bccr.fi.cr");

        var press = NewsSources.PressListing(["nacion.com", "minoticiero.cr"]);
        Assert.Contains("crhoy.com", press);
        Assert.Contains("minoticiero.cr", press);
        Assert.Single(press, "nacion.com");
    }

    [Theory]
    [InlineData("https://www.bccr.fi.cr/a/b/?utm_source=x&id=7&fbclid=Z#parte", "https://www.bccr.fi.cr/a/b/?id=7")]
    [InlineData("  https://WWW.Bccr.fi.cr/a  ", "https://www.bccr.fi.cr/a")]
    [InlineData("https://www.bccr.fi.cr/a?utm_medium=correo", "https://www.bccr.fi.cr/a")]
    public void CleaningKeepsTheAddressButDropsTrackingAndFragment(string input, string expected) =>
        Assert.Equal(expected, NewsSources.Clean(input));

    [Theory]
    [InlineData("https://www.bccr.fi.cr/a/b/", "https://bccr.fi.cr/a/b")]
    [InlineData("https://bccr.fi.cr/a/b?utm_source=x", "https://www.bccr.fi.cr/a/b/")]
    [InlineData("https://BCCR.fi.cr/a/b#x", "https://www.bccr.fi.cr/a/b")]
    public void TheSameNewsWrittenTwoWaysHasTheSameKey(string first, string second) =>
        Assert.Equal(NewsSources.Key(first), NewsSources.Key(second));

    [Fact]
    public void DifferentPagesOrQueriesKeepDifferentKeys()
    {
        Assert.NotEqual(NewsSources.Key("https://bccr.fi.cr/a?id=1"), NewsSources.Key("https://bccr.fi.cr/a?id=2"));
        Assert.NotEqual(NewsSources.Key("https://bccr.fi.cr/a"), NewsSources.Key("https://bccr.fi.cr/b"));
    }
}
