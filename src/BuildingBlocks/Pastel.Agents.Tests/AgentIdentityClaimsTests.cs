using System.Security.Claims;
using Xunit;

namespace Pastel.Agents.Tests;

/// <summary>Los claims de un agente: la zona horaria de «Mi cuenta» viaja solo si existe y nunca cambia lo que el agente puede hacer.</summary>
public sealed class AgentIdentityClaimsTests
{
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Grant = Guid.NewGuid();

    private static AgentIdentity Identity(string? zone, params string[] scopes) =>
        new(Grant, User, "Ana", "pastel_cliente", "Claude", "brisa", scopes, zone);

    private static ClaimsPrincipal Principal(AgentIdentity identity) =>
        new(new ClaimsIdentity(AgentBearerHandler.ClaimsFor(identity), AgentDefaults.Scheme, "name", "role"));

    [Fact]
    public void The_zone_of_the_person_travels_as_one_claim()
    {
        var claims = AgentBearerHandler.ClaimsFor(Identity("America/Bogota", AgentScope.Read));

        Assert.Equal("America/Bogota", Assert.Single(claims, c => c.Type == AgentClaims.TimeZone).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_a_zone_there_is_no_claim_and_nothing_else_changes(string? zone)
    {
        var claims = AgentBearerHandler.ClaimsFor(Identity(zone, AgentScope.Read));

        Assert.DoesNotContain(claims, c => c.Type == AgentClaims.TimeZone);
        Assert.Equal(User.ToString(), claims.Single(c => c.Type == "sub").Value);
        Assert.Equal("brisa", claims.Single(c => c.Type == AgentClaims.Module).Value);
    }

    [Fact]
    public void The_zone_never_changes_who_the_agent_is_nor_its_scopes()
    {
        var withZone = AgentAccess.From(Principal(Identity("Asia/Tokyo", AgentScope.Read, AgentScope.Write)));
        var withoutZone = AgentAccess.From(Principal(Identity(null, AgentScope.Read, AgentScope.Write)));

        Assert.NotNull(withZone);
        Assert.NotNull(withoutZone);
        Assert.Equal(withoutZone.GrantId, withZone.GrantId);
        Assert.Equal(withoutZone.UserId, withZone.UserId);
        Assert.Equal(withoutZone.Module, withZone.Module);
        Assert.True(withoutZone.Scopes.SetEquals(withZone.Scopes));
        Assert.Equal([AgentScope.Read, AgentScope.Write], withZone.Scopes.Order(StringComparer.Ordinal));
        Assert.Equal(User, withZone.UserId);
    }
}
