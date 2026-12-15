using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Pastel.Agents;
using Pastel.Modules.Identity.Security;
using Xunit;

namespace Pastel.Modules.Identity.Tests;

/// <summary>
/// <c>ICurrentUser.TimeZoneId</c> en las dos formas de acceso: la sesión del navegador (ya cargada al validarla) y los agentes MCP
/// (claim que arma <c>AgentBearerHandler</c>). Solo sirve para formatear fechas: nada aquí concede acceso.
/// </summary>
public sealed class CurrentUserZoneTests
{
    private static CurrentUser UserOf(HttpContext context) => new(new HttpContextAccessor { HttpContext = context }, evaluator: null!);

    private static ClaimsPrincipal Principal(string authenticationType, string? zone)
    {
        var claims = new List<Claim> { new("sub", Guid.NewGuid().ToString()) };
        if (zone is not null)
        {
            claims.Add(new Claim(AgentClaims.TimeZone, zone));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType));
    }

    [Fact]
    public void An_agent_request_reads_the_zone_of_the_person_who_authorized_it()
    {
        var context = new DefaultHttpContext { User = Principal(AgentDefaults.Scheme, "Asia/Tokyo") };

        Assert.Equal("Asia/Tokyo", UserOf(context).TimeZoneId);
    }

    [Fact]
    public void An_agent_whose_person_has_no_zone_has_none_so_consumers_fall_back_to_their_own_default()
    {
        var context = new DefaultHttpContext { User = Principal(AgentDefaults.Scheme, zone: null) };

        Assert.Null(UserOf(context).TimeZoneId);
    }

    [Theory]
    [InlineData("Bearer")]
    [InlineData("AuthenticationTypes.Federation")]
    public void The_claim_only_counts_when_the_agent_scheme_produced_it(string authenticationType)
    {
        var context = new DefaultHttpContext { User = Principal(authenticationType, "Asia/Tokyo") };

        Assert.Null(UserOf(context).TimeZoneId);
    }

    [Fact]
    public void The_browser_session_value_wins_and_a_session_without_zone_never_borrows_a_claim()
    {
        var withZone = new DefaultHttpContext { User = Principal(AgentDefaults.Scheme, "Asia/Tokyo") };
        withZone.Items[JwtBearerSetup.SessionTimeZoneItemKey] = "America/Bogota";
        Assert.Equal("America/Bogota", UserOf(withZone).TimeZoneId);

        var withoutZone = new DefaultHttpContext { User = Principal(AgentDefaults.Scheme, "Asia/Tokyo") };
        withoutZone.Items[JwtBearerSetup.SessionTimeZoneItemKey] = null;
        Assert.Null(UserOf(withoutZone).TimeZoneId);
    }

    [Fact]
    public void An_anonymous_request_has_no_zone()
    {
        Assert.Null(UserOf(new DefaultHttpContext()).TimeZoneId);
    }
}
