using Pastel.Modules.Brisa.Common;
using Xunit;

namespace Pastel.Modules.Brisa.Tests;

/// <summary>Cadena de respaldo de la zona de una persona: «Mi cuenta», la que guardó antes en Brisa, Costa Rica y, por último, UTC.</summary>
public sealed class PersonContextTests
{
    [Fact]
    public void The_my_account_zone_wins_over_the_one_stored_before()
    {
        var (id, zone) = PersonContext.ResolveZone("America/New_York", "Europe/Madrid");

        Assert.Equal("America/New_York", id);
        Assert.Equal("America/New_York", zone.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Marte/Fobos")]
    [InlineData("../../etc/passwd")]
    public void Without_a_usable_my_account_zone_the_one_stored_before_is_kept(string? account)
    {
        var (id, zone) = PersonContext.ResolveZone(account, "Europe/Madrid");

        Assert.Equal("Europe/Madrid", id);
        Assert.Equal("Europe/Madrid", zone.Id);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("Marte/Fobos", "Venus/Afrodita")]
    [InlineData(null, "no es una zona")]
    public void Without_any_usable_zone_it_falls_back_to_costa_rica(string? account, string? stored)
    {
        var (id, zone) = PersonContext.ResolveZone(account, stored);

        Assert.Equal("America/Costa_Rica", id);
        Assert.Equal("America/Costa_Rica", zone.Id);
    }

    [Fact]
    public void An_invalid_account_zone_with_no_stored_one_does_not_fail_and_never_returns_a_null_zone()
    {
        var (id, zone) = PersonContext.ResolveZone("Marte/Fobos", null);

        Assert.False(string.IsNullOrWhiteSpace(id));
        Assert.NotNull(zone);
    }
}
