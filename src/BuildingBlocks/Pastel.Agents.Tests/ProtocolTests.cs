using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Pastel.Agents.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public void Tokens_have_distinct_prefixes_enough_entropy_and_are_unique()
    {
        var access = AgentTokens.NewAccess();
        var refresh = AgentTokens.NewRefresh();
        var code = AgentTokens.NewCode();

        Assert.StartsWith("pst_a_", access, StringComparison.Ordinal);
        Assert.StartsWith("pst_r_", refresh, StringComparison.Ordinal);
        Assert.StartsWith("pst_c_", code, StringComparison.Ordinal);
        Assert.Equal(6 + 43, access.Length); // 32 bytes aleatorios en base64url.
        Assert.Equal(access.Length, AgentTokens.NewAccess().Length);
        Assert.NotEqual(access, AgentTokens.NewAccess());

        Assert.True(AgentTokens.LooksLike(access, AgentTokens.AccessPrefix));
        Assert.False(AgentTokens.LooksLike(refresh, AgentTokens.AccessPrefix));
        Assert.False(AgentTokens.LooksLike("pst_a_corto", AgentTokens.AccessPrefix));
        Assert.False(AgentTokens.LooksLike(access + "=", AgentTokens.AccessPrefix));
        Assert.False(AgentTokens.LooksLike(null, AgentTokens.AccessPrefix));
    }

    [Fact]
    public void Hash_is_sha256_so_the_database_never_holds_the_token()
    {
        var token = AgentTokens.NewAccess();
        var hash = AgentTokens.Hash(token);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), hash);
        Assert.Equal(32, hash.Length);
        Assert.DoesNotContain(token, Convert.ToBase64String(hash), StringComparison.Ordinal);
    }

    [Fact]
    public void Pkce_accepts_only_the_matching_s256_verifier()
    {
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Assert.True(Pkce.IsValidVerifier(verifier));
        Assert.True(Pkce.IsValidChallenge(challenge));
        Assert.True(Pkce.Verify(verifier, challenge));
        Assert.False(Pkce.Verify(verifier + "x", challenge));
        Assert.False(Pkce.Verify(challenge, challenge), "El «plain» no sirve: el desafío no es el verificador.");
        Assert.False(Pkce.Verify(null, challenge));
        Assert.False(Pkce.Verify(verifier, ""));
    }

    [Theory]
    [InlineData("corto")]
    [InlineData("")]
    [InlineData(null)]
    public void Pkce_rejects_malformed_verifiers_and_challenges(string? value)
    {
        Assert.False(Pkce.IsValidVerifier(value));
        Assert.False(Pkce.IsValidChallenge(value));
    }

    [Fact]
    public void Pkce_rejects_verifiers_with_illegal_characters_or_excess_length()
    {
        Assert.False(Pkce.IsValidVerifier(new string('a', 42) + "!"));
        Assert.False(Pkce.IsValidVerifier(new string('a', 129)));
        Assert.True(Pkce.IsValidVerifier(new string('a', 43)));
        Assert.True(Pkce.IsValidVerifier(new string('a', 128)));
    }

    [Theory]
    [InlineData("https://claude.ai/api/mcp/auth_callback", true)]
    [InlineData("http://127.0.0.1:33445/callback", true)]
    [InlineData("http://localhost/cb", true)]
    [InlineData("http://[::1]:8080/cb", true)]
    [InlineData("cursor://anysphere.cursor/mcp", true)]
    [InlineData("vscode://vscode.mcp/oauth", true)]
    [InlineData("http://evil.example/cb", false)]
    [InlineData("http://localhost.evil.example/cb", false)]
    [InlineData("https://user:pw@evil.example/cb", false)]
    [InlineData("https://claude.ai/cb#fragmento", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,x", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("ftp://x.example/", false)]
    [InlineData("ws://localhost/x", false)]
    [InlineData("/ruta/relativa", false)]
    [InlineData("a:b", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Redirect_rules_follow_oauth_native_and_web_client_guidance(string? value, bool expected)
    {
        Assert.Equal(expected, AgentRedirects.IsAcceptable(value, out var uri));
        Assert.Equal(expected, uri is not null);
    }

    [Fact]
    public void Redirects_reject_control_characters_and_excess_length()
    {
        Assert.False(AgentRedirects.IsAcceptable("https://claude.ai/cb\r\nSet-Cookie: x=1", out _));
        Assert.False(AgentRedirects.IsAcceptable("https://claude.ai/" + new string('a', AgentRedirects.MaxLength), out _));
    }

    [Fact]
    public void Redirect_matching_is_exact_except_the_port_on_loopback()
    {
        string[] registered = ["https://claude.ai/api/mcp/auth_callback", "http://127.0.0.1/callback"];

        Assert.True(AgentRedirects.Matches(registered, "https://claude.ai/api/mcp/auth_callback"));
        Assert.False(AgentRedirects.Matches(registered, "https://claude.ai/api/mcp/auth_callback/"));
        Assert.False(AgentRedirects.Matches(registered, "https://claude.ai:444/api/mcp/auth_callback"));
        Assert.False(AgentRedirects.Matches(registered, "https://evil.example/api/mcp/auth_callback"));
        Assert.False(AgentRedirects.Matches(registered, "https://claude.ai/api/mcp/auth_callback?x=1"));

        Assert.True(AgentRedirects.Matches(registered, "http://127.0.0.1:54321/callback"));
        Assert.False(AgentRedirects.Matches(registered, "http://127.0.0.1:54321/otra"));
        Assert.False(AgentRedirects.Matches(registered, "http://localhost:54321/callback"));
        Assert.False(AgentRedirects.Matches(registered, null));
        Assert.False(AgentRedirects.Matches([], "https://claude.ai/api/mcp/auth_callback"));
    }

    [Theory]
    [InlineData("https://claude.ai/api/mcp/auth_callback", "claude.ai")]
    [InlineData("cursor://anysphere.cursor/mcp", "anysphere.cursor")]
    [InlineData("nada", "")]
    public void The_consent_screen_shows_the_site_not_the_full_address(string redirect, string expected) =>
        Assert.Equal(expected, AgentRedirects.DisplayHost(redirect));

    [Theory]
    [InlineData("huella:read", true, "huella", "read")]
    [InlineData("huella:write", true, "huella", "write")]
    [InlineData("huella:delete", true, "huella", "delete")]
    [InlineData("huella:admin", false, "", "")]
    [InlineData("huella", false, "", "")]
    [InlineData(":read", false, "", "")]
    [InlineData("a:b:read", false, "", "")]
    [InlineData(null, false, "", "")]
    public void Scopes_are_parsed_strictly(string? value, bool ok, string module, string scope)
    {
        Assert.Equal(ok, AgentScope.TryParseOAuth(value, out var m, out var s));
        Assert.Equal(module, m);
        Assert.Equal(scope, s);
    }

    [Fact]
    public void Only_three_levels_exist_and_each_has_an_oauth_name()
    {
        Assert.Equal(["read", "write", "delete"], AgentScope.All);
        Assert.False(AgentScope.IsKnown("admin"));
        Assert.False(AgentScope.IsKnown(null));
        Assert.Equal("huella:delete", AgentScope.ToOAuth("huella", AgentScope.Delete));
    }

    private static AgentModuleDefinition Demo() => new(
        "demo", "Demo", "demo.access", ["demo.reports.read"], ["demo.items.manage", "demo.orders.manage"], ["demo.items.manage"], "x",
        new Dictionary<string, string>());

    [Fact]
    public void Each_level_maps_to_its_functional_permissions_and_unknown_levels_throw()
    {
        var module = Demo();
        Assert.Equal("/mcp/demo", module.ResourcePath);
        Assert.Equal(["demo.access"], module.PermissionsFor(AgentScope.Read));
        Assert.Equal(["demo.items.manage", "demo.orders.manage"], module.PermissionsFor(AgentScope.Write));
        Assert.Equal(["demo.items.manage"], module.PermissionsFor(AgentScope.Delete));
        Assert.Throws<ArgumentOutOfRangeException>(() => module.PermissionsFor("root"));
    }

    [Fact]
    public void A_level_needs_module_access_plus_at_least_one_of_its_permissions()
    {
        var module = Demo();
        var none = new HashSet<string>();
        var onlyAccess = new HashSet<string> { "demo.access" };
        var orders = new HashSet<string> { "demo.access", "demo.orders.manage" };
        var manageWithoutAccess = new HashSet<string> { "demo.items.manage" };

        Assert.False(module.Allows(AgentScope.Read, none));
        Assert.True(module.Allows(AgentScope.Read, onlyAccess));
        Assert.False(module.Allows(AgentScope.Write, onlyAccess));
        Assert.True(module.Allows(AgentScope.Write, orders));
        Assert.False(module.Allows(AgentScope.Delete, orders));
        Assert.False(module.Allows(AgentScope.Write, manageWithoutAccess));
    }

    [Fact]
    public void A_tool_with_an_exact_permission_needs_that_one_and_never_a_sibling()
    {
        var module = Demo();
        var orders = new HashSet<string> { "demo.access", "demo.orders.manage" };
        var items = new AgentToolAttribute("demo", AgentScope.Write) { Permission = "demo.items.manage" };
        var order = new AgentToolAttribute("demo", AgentScope.Write) { Permission = "demo.orders.manage" };
        var report = new AgentToolAttribute("demo", AgentScope.Read) { Permission = "demo.reports.read" };
        var plainRead = new AgentToolAttribute("demo", AgentScope.Read);

        Assert.False(module.Allows(items, orders));
        Assert.True(module.Allows(order, orders));
        Assert.False(module.Allows(report, orders));
        Assert.True(module.Allows(plainRead, orders));
        Assert.True(module.Allows(report, new HashSet<string> { "demo.access", "demo.reports.read" }));
    }

    [Fact]
    public void An_exact_permission_must_belong_to_the_level_of_its_tool()
    {
        var module = Demo();
        Assert.True(module.CanRequire(AgentScope.Read, "demo.access"));
        Assert.True(module.CanRequire(AgentScope.Read, "demo.reports.read"));
        Assert.False(module.CanRequire(AgentScope.Read, "demo.items.manage"));
        Assert.True(module.CanRequire(AgentScope.Write, "demo.orders.manage"));
        Assert.False(module.CanRequire(AgentScope.Delete, "demo.orders.manage"));
        Assert.False(module.CanRequire(AgentScope.Write, "demo.reports.read"));
        Assert.False(module.CanRequire("root", "demo.access"));
    }

    [Fact]
    public void Grant_call_limiter_counts_per_grant_and_kind_and_recovers_after_a_minute()
    {
        var limiter = new GrantCallLimiter();
        var grant = Guid.NewGuid();
        var other = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

        for (var i = 0; i < 3; i++)
        {
            Assert.True(limiter.TryAcquire(grant, heavy: false, perMinute: 3, start));
        }

        Assert.False(limiter.TryAcquire(grant, heavy: false, perMinute: 3, start.AddSeconds(30)));
        Assert.True(limiter.TryAcquire(other, heavy: false, perMinute: 3, start.AddSeconds(30)), "Otra concesión no se ve afectada.");
        Assert.True(limiter.TryAcquire(grant, heavy: true, perMinute: 1, start.AddSeconds(30)), "Las llamadas pesadas cuentan aparte.");
        Assert.False(limiter.TryAcquire(grant, heavy: true, perMinute: 1, start.AddSeconds(31)));
        Assert.True(limiter.TryAcquire(grant, heavy: false, perMinute: 3, start.AddSeconds(61)));
    }
}
