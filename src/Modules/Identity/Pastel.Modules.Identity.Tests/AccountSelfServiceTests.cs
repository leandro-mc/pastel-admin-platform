using Microsoft.AspNetCore.Http;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Xunit;

namespace Pastel.Modules.Identity.Tests;

/// <summary>Reglas puras del autoservicio de la cuenta: nombre, zona horaria y lectura fresca de la sesión.</summary>
public sealed class AccountSelfServiceTests
{
    [Theory]
    [InlineData("Ana", null)]
    [InlineData("  María   José  Pérez ", null)]
    [InlineData("Zoë Müller-Ñandú", null)]
    [InlineData("A", DisplayNames.LengthMessage)]
    [InlineData("   ", DisplayNames.LengthMessage)]
    [InlineData("", DisplayNames.LengthMessage)]
    [InlineData(null, DisplayNames.LengthMessage)]
    [InlineData("Ana\nPérez", DisplayNames.CharactersMessage)]
    [InlineData("Ana\tPérez", DisplayNames.CharactersMessage)]
    [InlineData("Ana\u202EPérez", DisplayNames.CharactersMessage)] // control de dirección de texto: falsifica lo que se ve
    [InlineData("Ana\u2028Pérez", DisplayNames.CharactersMessage)]
    public void Display_names_follow_the_admin_length_and_reject_forged_characters(string? raw, string? expectedError)
    {
        Assert.Equal(expectedError, DisplayNames.TryNormalize(raw, out _));
    }

    [Fact]
    public void Display_names_are_trimmed_collapsed_and_limited_to_100_characters()
    {
        Assert.Null(DisplayNames.TryNormalize("  María   José  ", out var name));
        Assert.Equal("María José", name);
        Assert.Null(DisplayNames.TryNormalize(new string('a', 100), out _));
        Assert.Equal(DisplayNames.LengthMessage, DisplayNames.TryNormalize(new string('a', 101), out _));
    }

    [Theory]
    [InlineData("America/Costa_Rica", true, "America/Costa_Rica")]
    [InlineData("  America/Mexico_City ", true, "America/Mexico_City")]
    [InlineData("UTC", true, "UTC")]
    [InlineData("", true, null)]       // vacío = usar la predeterminada de la plataforma
    [InlineData(null, true, null)]
    [InlineData("Mars/Olympus_Mons", false, null)]
    [InlineData("America/Costa Rica", false, null)]
    [InlineData("../../etc/passwd", false, null)]
    [InlineData("America\\Costa_Rica", false, null)]
    [InlineData("/etc/passwd", false, null)]
    [InlineData("Central America Standard Time", false, null)] // identificador de Windows: la plataforma guarda solo IANA
    public void Time_zones_must_be_a_known_iana_id_or_empty(string? raw, bool accepted, string? stored)
    {
        Assert.Equal(accepted, AccountTimeZones.TryNormalize(raw, out var id));
        Assert.Equal(stored, id);
    }

    [Fact]
    public void Current_user_reads_the_fresh_name_and_zone_loaded_with_the_session()
    {
        var context = new DefaultHttpContext();
        context.Items[JwtBearerSetup.SessionTimeZoneItemKey] = "America/Bogota";
        context.Items[JwtBearerSetup.SessionUserItemKey] = new UserSummary(
            Guid.NewGuid(), "ana@pastel.test", "Nombre vigente", true, false, 0, null, DateTimeOffset.UtcNow, []);
        var user = new CurrentUser(new HttpContextAccessor { HttpContext = context }, evaluator: null!);

        Assert.Equal("America/Bogota", user.TimeZoneId);
        Assert.Equal("Nombre vigente", user.DisplayName);
    }

    [Fact]
    public void Current_user_without_a_session_has_no_zone()
    {
        var user = new CurrentUser(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }, evaluator: null!);

        Assert.Null(user.TimeZoneId);
        Assert.Null(user.DisplayName);
    }
}
