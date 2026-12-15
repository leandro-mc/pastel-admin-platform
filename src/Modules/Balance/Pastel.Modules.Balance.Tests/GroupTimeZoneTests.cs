using Pastel.Modules.Balance.Domain;
using Xunit;

namespace Pastel.Modules.Balance.Tests;

/// <summary>D9: la zona de un grupo nuevo sale de «Mi cuenta» de quien lo crea y, si no sirve, de Costa Rica; nunca falla.</summary>
public sealed class GroupTimeZoneTests
{
    [Theory]
    [InlineData("America/Bogota")]
    [InlineData("Europe/Madrid")]
    [InlineData("Asia/Tokyo")]
    [InlineData("UTC")]
    public void A_valid_my_account_zone_is_the_default_of_a_new_group(string account) =>
        Assert.Equal(account, GroupTimeZone.DefaultFor(account));

    [Fact]
    public void The_my_account_zone_is_trimmed_before_it_is_used() =>
        Assert.Equal("America/Bogota", GroupTimeZone.DefaultFor("  America/Bogota "));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Marte/Fobos")]
    [InlineData("no es una zona")]
    [InlineData("EST5EDT")]
    [InlineData("../../etc/passwd")]
    public void Without_a_usable_my_account_zone_a_new_group_uses_costa_rica(string? account) =>
        Assert.Equal("America/Costa_Rica", GroupTimeZone.DefaultFor(account));

    [Fact]
    public void Whatever_the_default_is_it_always_resolves_so_creating_a_group_cannot_fail_because_of_it()
    {
        foreach (var account in new string?[] { null, "", "Marte/Fobos", "America/Bogota", "UTC" })
        {
            Assert.True(GroupTimeZone.TryResolve(GroupTimeZone.DefaultFor(account), out _), $"«{account}»");
        }
    }
}
