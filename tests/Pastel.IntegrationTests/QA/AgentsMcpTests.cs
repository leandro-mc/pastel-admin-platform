using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pastel.Modules.Identity.Persistence;
using Pastel.SharedKernel;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Servidor MCP de Huella para agentes (docs/SECURITY.md, «Agentes de IA»): descubrimiento, registro, OAuth con PKCE,
/// permisos por nivel, aislamiento entre cuentas, rotación y revocación inmediata. Usan la cuenta Owner sembrada y la base
/// aislada pastel_integration_tests.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AgentsMcpTests : IClassFixture<IdentityApiFactory>, IDisposable
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string AdminEmail = "test.admin@pastel.local";
    private const string AdminPassword = "Local-Only-Test-Admin-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";
    private const string Redirect = "https://claude.ai/api/mcp/auth_callback";
    private const string Resource = "http://localhost/mcp/huella";

    private readonly WebApplicationFactory<global::Program> _factory;
    private readonly IdentityApiFactory _root;
    private readonly List<HttpClient> _clients = [];

    private int _nextIp;

    /// <summary>
    /// Host de la clase. Cada cliente de prueba lleva su propia IP (cabecera de prueba) para que los límites por IP
    /// de login (12/min) y registro (10/min) no se agoten entre pruebas; el límite en sí se prueba aparte.
    /// </summary>
    public AgentsMcpTests(IdentityApiFactory factory) => (_root, _factory) = (factory, Derive(factory));

    private static WebApplicationFactory<global::Program> Derive(IdentityApiFactory factory, IClock? clock = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddTransient<IStartupFilter, TestClientIpFilter>();
            if (clock is not null)
            {
                services.RemoveAll<IClock>();
                services.AddSingleton(clock);
            }
        }));

    private sealed class TestClientIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (System.Net.IPAddress.TryParse(context.Request.Headers["X-Test-Ip"].ToString(), out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }

    public void Dispose()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    // ───────────── Descubrimiento ─────────────

    [RequiresPostgresFact]
    public async Task Unauthenticated_mcp_call_is_challenged_with_resource_metadata()
    {
        var anonymous = Anonymous();
        using var response = await PostMcpAsync(anonymous, null, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        Assert.Contains("resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp/huella\"", challenge, StringComparison.Ordinal);
        Assert.Contains("huella:read", challenge, StringComparison.Ordinal);
        Assert.DoesNotContain("invalid_token", challenge, StringComparison.Ordinal);

        using var bad = await PostMcpAsync(anonymous, "pst_a_" + new string('A', 43), "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Contains("invalid_token", bad.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task Discovery_documents_describe_a_pkce_only_public_client_flow()
    {
        var anonymous = Anonymous();
        var resource = await GetJsonAsync(anonymous, "/.well-known/oauth-protected-resource/mcp/huella");
        Assert.Equal(Resource, resource.GetProperty("resource").GetString());
        Assert.Equal("http://localhost", resource.GetProperty("authorization_servers")[0].GetString());
        Assert.Contains("huella:delete", resource.GetProperty("scopes_supported").EnumerateArray().Select(x => x.GetString()));

        var server = await GetJsonAsync(anonymous, "/.well-known/oauth-authorization-server");
        Assert.Equal("http://localhost", server.GetProperty("issuer").GetString());
        Assert.Equal("http://localhost/oauth/token", server.GetProperty("token_endpoint").GetString());
        Assert.Equal("http://localhost/oauth/register", server.GetProperty("registration_endpoint").GetString());
        Assert.Equal(["S256"], server.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(["none"], server.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(x => x.GetString()));

        using var unknown = await anonymous.GetAsync("/.well-known/oauth-protected-resource/mcp/agora");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Registration_rejects_dangerous_redirects_and_non_public_clients()
    {
        var anonymous = Anonymous();
        foreach (var bad in new[] { "http://evil.example/cb", "javascript:alert(1)", "https://user:pw@evil.example/cb", "https://x.example/cb#frag", "/relative", "data:text/html,x" })
        {
            using var response = await PostFormOrJsonAsync(anonymous, "/oauth/register", new { redirect_uris = new[] { bad }, client_name = "x" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("invalid_redirect_uri", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        }

        using var secretClient = await PostFormOrJsonAsync(anonymous, "/oauth/register",
            new { redirect_uris = new[] { Redirect }, token_endpoint_auth_method = "client_secret_basic" });
        Assert.Equal(HttpStatusCode.BadRequest, secretClient.StatusCode);

        using var ok = await PostFormOrJsonAsync(anonymous, "/oauth/register",
            new { redirect_uris = new[] { Redirect, "http://127.0.0.1:33445/callback", "cursor://anysphere.cursor/mcp" }, client_name = "Agente\u0007 de prueba" });
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        var body = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("pastel_", body.GetProperty("client_id").GetString(), StringComparison.Ordinal);
        Assert.Equal("Agente de prueba", body.GetProperty("client_name").GetString());
        Assert.Equal("none", body.GetProperty("token_endpoint_auth_method").GetString());
    }

    // ───────────── Flujo completo, niveles y revocación ─────────────

    [RequiresPostgresFact]
    public async Task Approved_agent_reads_and_writes_only_within_its_levels_and_nothing_else()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read", "write"]);

        var tools = (await McpAsync(session.Token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()!).ToHashSet();
        Assert.Contains("huella_get_profile", tools);
        Assert.Contains("huella_update_profile", tools);
        Assert.DoesNotContain("huella_delete_offer", tools);
        Assert.DoesNotContain("huella_import_backup", tools);
        Assert.DoesNotContain("huella_regenerate_public_link", tools);
        Assert.DoesNotContain("huella_save_ai_key", tools);
        Assert.DoesNotContain("huella_save_cv_document", tools);

        // Escribe y vuelve a leer (misma lógica y validación que la API web).
        var headline = "Agente " + Guid.NewGuid().ToString("N")[..8];
        var saved = await CallAsync(session.Token, "huella_update_profile", new
        {
            input = new { displayName = "Dueña de Pruebas", headline, links = Array.Empty<object>() },
        });
        Assert.False(saved.IsError, saved.Text);
        var read = await CallAsync(session.Token, "huella_get_profile", new { });
        Assert.False(read.IsError, read.Text);
        Assert.Contains(headline, read.Text, StringComparison.Ordinal);

        // Una herramienta de eliminar no está en la lista y llamarla por nombre no hace nada.
        var offer = await CallAsync(session.Token, "huella_create_offer", new { input = new { title = "Oferta del agente", company = "Acme", rawText = "Buscamos una persona de QA con experiencia en Selenium y automatización de pruebas." } });
        Assert.False(offer.IsError, offer.Text);
        var offerId = JsonDocument.Parse(offer.Text).RootElement.GetProperty("id").GetString();
        var delete = await McpAsync(session.Token, "tools/call", new { name = "huella_delete_offer", arguments = new { offerId } });
        Assert.True(IsFailure(delete), delete.ToString());
        var stillThere = await CallAsync(session.Token, "huella_get_offer", new { offerId });
        Assert.False(stillThere.IsError, stillThere.Text);

        // Los errores de validación de Huella llegan al agente como error de herramienta, legibles.
        var invalid = await CallAsync(session.Token, "huella_update_profile", new { input = new { displayName = new string('x', 500), links = Array.Empty<object>() } });
        Assert.True(invalid.IsError);
        Assert.Contains("huella.input.invalid", invalid.Text, StringComparison.Ordinal);

        // La actividad queda registrada, sin contenido.
        var activity = await GetSessionJsonAsync(owner, $"/api/agents/grants/{session.GrantId}/activity");
        var names = activity.EnumerateArray().Select(x => x.GetProperty("tool").GetString()).ToList();
        Assert.Contains("huella_get_profile", names);
        Assert.Contains("huella_update_profile", names);
        Assert.DoesNotContain(headline, activity.GetRawText(), StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task Delete_level_is_off_by_default_and_unlocks_destructive_tools_only_when_granted()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var preview = await GetSessionJsonAsync(owner, $"/api/agents/authorize?{await NewAuthorizeQueryAsync(Anonymous(), "read write delete")}");
        var delete = preview.GetProperty("scopes").EnumerateArray().Single(s => s.GetProperty("scope").GetString() == "delete");
        Assert.True(delete.GetProperty("allowed").GetBoolean());
        Assert.False(delete.GetProperty("selected").GetBoolean(), "Eliminar nunca viene marcado.");
        Assert.True(preview.GetProperty("scopes").EnumerateArray().Single(s => s.GetProperty("scope").GetString() == "read").GetProperty("selected").GetBoolean());

        var session = await ConnectAsync(owner, ["read", "write", "delete"]);
        var tools = (await McpAsync(session.Token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
        Assert.Contains("huella_delete_offer", tools);

        var created = await CallAsync(session.Token, "huella_create_offer", new { input = new { title = "Para borrar", company = "Zeta", rawText = "Oferta temporal de prueba para verificar que eliminar requiere el nivel correspondiente." } });
        var offerId = JsonDocument.Parse(created.Text).RootElement.GetProperty("id").GetString();
        var removed = await CallAsync(session.Token, "huella_delete_offer", new { offerId });
        Assert.False(removed.IsError, removed.Text);
        var gone = await CallAsync(session.Token, "huella_get_offer", new { offerId });
        Assert.True(gone.IsError);
        Assert.Contains("huella.resource.not_found", gone.Text, StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task Read_only_grant_cannot_write()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        var tools = (await McpAsync(session.Token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
        Assert.Contains("huella_get_bank", tools);
        Assert.DoesNotContain("huella_update_profile", tools);
        Assert.DoesNotContain("huella_publish", tools);

        // El estado de publicación no cambia: se compara antes y después (otras pruebas comparten la cuenta Owner).
        var before = await CallAsync(session.Token, "huella_get_publication", new { });
        Assert.False(before.IsError, before.Text);
        var attempt = await McpAsync(session.Token, "tools/call", new { name = "huella_publish", arguments = new { } });
        Assert.True(IsFailure(attempt), attempt.ToString());
        var unpublish = await McpAsync(session.Token, "tools/call", new { name = "huella_unpublish", arguments = new { } });
        Assert.True(IsFailure(unpublish), unpublish.ToString());
        var after = await CallAsync(session.Token, "huella_get_publication", new { });
        Assert.Equal(before.Text, after.Text);

        // Subir el nivel desde la pantalla de Agentes surte efecto de inmediato; bajarlo también.
        var up = await SendSessionAsync(owner, HttpMethod.Put, $"/api/agents/grants/{session.GrantId}/scopes", new { scopes = new[] { "read", "write" } });
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        var withWrite = (await McpAsync(session.Token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
        Assert.Contains("huella_update_profile", withWrite);
        var down = await SendSessionAsync(owner, HttpMethod.Put, $"/api/agents/grants/{session.GrantId}/scopes", new { scopes = new[] { "read" } });
        Assert.Equal(HttpStatusCode.OK, down.StatusCode);
        Assert.True(IsFailure(await McpAsync(session.Token, "tools/call", new { name = "huella_update_profile", arguments = new { input = new { displayName = "x", links = Array.Empty<object>() } } })));

        // «Leer» es obligatorio y no se pueden elegir niveles que no existen.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendSessionAsync(owner, HttpMethod.Put, $"/api/agents/grants/{session.GrantId}/scopes", new { scopes = new[] { "write" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendSessionAsync(owner, HttpMethod.Put, $"/api/agents/grants/{session.GrantId}/scopes", new { scopes = new[] { "read", "root" } })).StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Revoking_a_grant_cuts_access_immediately_including_refresh()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        Assert.False((await CallAsync(session.Token, "huella_get_profile", new { })).IsError);

        var revoke = await SendSessionAsync(owner, HttpMethod.Delete, $"/api/agents/grants/{session.GrantId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        using var after = await PostMcpAsync(Anonymous(), session.Token, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
        using var refresh = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
        });
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        Assert.Equal("invalid_grant", (await refresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        var grants = await GetSessionJsonAsync(owner, "/api/agents");
        var row = grants.GetProperty("grants").EnumerateArray().Single(g => g.GetProperty("id").GetString() == session.GrantId);
        Assert.Equal("revoked", row.GetProperty("status").GetString());
    }

    [RequiresPostgresFact]
    public async Task Client_side_revocation_endpoint_revokes_the_whole_grant()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        using var revoke = await Anonymous().PostAsync("/oauth/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = session.Refresh }));
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        using var after = await PostMcpAsync(Anonymous(), session.Token, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);

        // Un token inventado responde igual (no revela nada).
        using var unknown = await Anonymous().PostAsync("/oauth/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = "pst_r_" + new string('B', 43) }));
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Refresh_rotates_tokens_and_a_replayed_old_refresh_is_rejected()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        using var rotated = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
        });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var fresh = await rotated.Content.ReadFromJsonAsync<JsonElement>();
        var newAccess = fresh.GetProperty("access_token").GetString()!;
        var newRefresh = fresh.GetProperty("refresh_token").GetString()!;
        Assert.NotEqual(session.Refresh, newRefresh);
        Assert.NotEqual(session.Token, newAccess);
        Assert.Equal("huella:read", fresh.GetProperty("scope").GetString());
        Assert.True(fresh.GetProperty("expires_in").GetInt32() <= 15 * 60);
        Assert.False((await CallAsync(newAccess, "huella_get_profile", new { })).IsError);

        // El refresh viejo ya no sirve (dentro del margen de carrera solo se rechaza; fuera de él se revoca todo, ver prueba con reloj).
        using var replay = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
        });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        // Otro cliente no puede usar el refresh de este.
        var other = await RegisterAsync(Anonymous());
        using var stolen = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = other,
            ["refresh_token"] = newRefresh,
        });
        Assert.Equal(HttpStatusCode.BadRequest, stolen.StatusCode);
        Assert.False((await CallAsync(newAccess, "huella_get_profile", new { })).IsError, "El intento ajeno no debe revocar la concesión.");
    }

    [RequiresPostgresFact]
    public async Task Asking_for_a_wider_scope_or_another_resource_on_refresh_is_refused_without_spending_the_token()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        using var wider = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
            ["scope"] = "huella:read huella:write",
        });
        Assert.Equal(HttpStatusCode.BadRequest, wider.StatusCode);
        Assert.Equal("invalid_scope", (await wider.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        // Un recurso distinto tampoco gasta el token.
        using var otherResource = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
            ["resource"] = "http://localhost/mcp/otra",
        });
        Assert.Equal(HttpStatusCode.BadRequest, otherResource.StatusCode);
        Assert.Equal("invalid_target", (await otherResource.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());

        // El mismo token sigue sirviendo para lo concedido (y para un alcance menor o igual).
        using var ok = await TokenAsync(Anonymous(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
            ["scope"] = "huella:read",
            ["resource"] = Resource,
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("huella:read", (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("scope").GetString());
    }

    [RequiresPostgresFact]
    public async Task A_refresh_token_replayed_after_the_race_window_revokes_the_grant()
    {
        var clock = new MovableClock();
        var factory = Derive(_root, clock);
        var owner = await SessionAsync(factory, OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(factory, owner, ["read"]);
        using var first = await TokenAsync(factory.CreateClient(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
        });
        var newAccess = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
        Assert.False((await CallAsync(factory, newAccess, "huella_get_profile", new { })).IsError);

        clock.Advance(TimeSpan.FromMinutes(2));
        using var replay = await TokenAsync(factory.CreateClient(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
        });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        // Reutilizar un token rotado hace pensar en un robo: la concesión entera queda revocada, también el acceso vigente.
        using var after = await PostMcpAsync(factory.CreateClient(), newAccess, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Access_tokens_expire_quickly_and_expired_ones_stop_working()
    {
        var clock = new MovableClock();
        var factory = Derive(_root, clock);
        var owner = await SessionAsync(factory, OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(factory, owner, ["read"]);
        Assert.False((await CallAsync(factory, session.Token, "huella_get_profile", new { })).IsError);
        clock.Advance(TimeSpan.FromMinutes(16));
        using var expired = await PostMcpAsync(factory.CreateClient(), session.Token, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        // El refresh sigue sirviendo para obtener otro (no hay que volver a aprobar).
        using var renewed = await TokenAsync(factory.CreateClient(), new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.Refresh,
        });
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
    }

    // ───────────── PKCE, códigos y redirecciones ─────────────

    [RequiresPostgresFact]
    public async Task Code_exchange_requires_the_right_verifier_client_and_redirect_and_works_once()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var clientId = await RegisterAsync(Anonymous());
        var (verifier, challenge) = NewPkce();
        var code = await ApproveAsync(owner, clientId, challenge, ["read"]);

        // Verificador equivocado: el código queda gastado.
        using var wrong = await TokenAsync(Anonymous(), CodeForm(clientId, code, NewPkce().verifier));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var good = await TokenAsync(Anonymous(), CodeForm(clientId, code, verifier));
        Assert.Equal(HttpStatusCode.BadRequest, good.StatusCode);

        // Otro cliente con el código robado no puede canjearlo.
        var (v2, c2) = NewPkce();
        var code2 = await ApproveAsync(owner, clientId, c2, ["read"]);
        var thief = await RegisterAsync(Anonymous());
        using var stolen = await TokenAsync(Anonymous(), CodeForm(thief, code2, v2));
        Assert.Equal(HttpStatusCode.BadRequest, stolen.StatusCode);

        // Redirección distinta de la aprobada.
        var (v3, c3) = NewPkce();
        var code3 = await ApproveAsync(owner, clientId, c3, ["read"]);
        var form = CodeForm(clientId, code3, v3);
        form["redirect_uri"] = "https://claude.ai/otra";
        using var otherRedirect = await TokenAsync(Anonymous(), form);
        Assert.Equal(HttpStatusCode.BadRequest, otherRedirect.StatusCode);

        // Recurso distinto del aprobado.
        var (v4, c4) = NewPkce();
        var code4 = await ApproveAsync(owner, clientId, c4, ["read"]);
        var form4 = CodeForm(clientId, code4, v4);
        form4["resource"] = "http://localhost/mcp/otra";
        using var otherResource = await TokenAsync(Anonymous(), form4);
        Assert.Equal(HttpStatusCode.BadRequest, otherResource.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task A_replayed_authorization_code_revokes_the_grant_it_produced()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var clientId = await RegisterAsync(Anonymous());
        var (verifier, challenge) = NewPkce();
        var code = await ApproveAsync(owner, clientId, challenge, ["read"]);
        using var first = await TokenAsync(Anonymous(), CodeForm(clientId, code, verifier));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var access = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
        Assert.False((await CallAsync(access, "huella_get_profile", new { })).IsError);

        using var replay = await TokenAsync(Anonymous(), CodeForm(clientId, code, verifier));
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        using var after = await PostMcpAsync(Anonymous(), access, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Authorization_requests_are_validated_and_plain_pkce_or_foreign_redirects_are_refused()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var clientId = await RegisterAsync(Anonymous());
        var (_, challenge) = NewPkce();
        string Query(Dictionary<string, string> over)
        {
            var values = new Dictionary<string, string>
            {
                ["response_type"] = "code",
                ["client_id"] = clientId,
                ["redirect_uri"] = Redirect,
                ["code_challenge"] = challenge,
                ["code_challenge_method"] = "S256",
                ["state"] = "estado",
                ["scope"] = "huella:read",
                ["resource"] = Resource,
            };
            foreach (var pair in over)
            {
                values[pair.Key] = pair.Value;
            }

            return string.Join('&', values.Where(x => x.Value.Length > 0).Select(x => $"{x.Key}={Uri.EscapeDataString(x.Value)}"));
        }

        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/agents/authorize?{Query([])}")).StatusCode);
        foreach (var over in new[]
        {
            new Dictionary<string, string> { ["code_challenge_method"] = "plain" },
            new Dictionary<string, string> { ["code_challenge"] = "corto" },
            new Dictionary<string, string> { ["redirect_uri"] = "https://evil.example/cb" },
            new Dictionary<string, string> { ["client_id"] = "pastel_desconocido" },
            new Dictionary<string, string> { ["response_type"] = "token" },
            new Dictionary<string, string> { ["resource"] = "http://localhost/mcp/otra" },
            new Dictionary<string, string> { ["resource"] = "https://otro.example/mcp/huella" },
        })
        {
            var response = await owner.GetAsync($"/api/agents/authorize?{Query(over)}");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        // Sin sesión no hay pantalla de aprobación.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().GetAsync($"/api/agents/authorize?{Query([])}")).StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Denying_redirects_with_access_denied_and_creates_no_grant()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var clientId = await RegisterAsync(Anonymous());
        var (_, challenge) = NewPkce();
        var before = (await GetSessionJsonAsync(owner, "/api/agents")).GetProperty("grants").GetArrayLength();
        var response = await SendSessionAsync(owner, HttpMethod.Post, "/api/agents/authorize", new
        {
            request = AuthorizeRequest(clientId, challenge, "huella:read"),
            approve = false,
            scopes = new[] { "read" },
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var url = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirectUrl").GetString()!;
        Assert.StartsWith(Redirect + "?error=access_denied", url, StringComparison.Ordinal);
        Assert.Contains("state=estado", url, StringComparison.Ordinal);
        Assert.Contains("iss=http%3A%2F%2Flocalhost", url, StringComparison.Ordinal);
        Assert.Equal(before, (await GetSessionJsonAsync(owner, "/api/agents")).GetProperty("grants").GetArrayLength());
    }

    // ───────────── Aislamiento y autorización ─────────────

    [RequiresPostgresFact]
    public async Task Only_an_account_with_huella_access_can_authorize_an_agent_and_nobody_sees_foreign_grants()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        var clientId = await RegisterAsync(Anonymous());
        var (_, challenge) = NewPkce();

        foreach (var (email, password) in new[] { (AdminEmail, AdminPassword), (MemberEmail, MemberPassword) })
        {
            var other = await SessionAsync(email, password);
            var attempt = await SendSessionAsync(other, HttpMethod.Post, "/api/agents/authorize", new
            {
                request = AuthorizeRequest(clientId, challenge, "huella:read"),
                approve = true,
                scopes = new[] { "read" },
            });
            Assert.Equal(HttpStatusCode.Forbidden, attempt.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/agents/authorize?{await NewAuthorizeQueryAsync(Anonymous(), "read")}")).StatusCode);

            // No ve, edita, revoca ni lee la actividad de la concesión ajena.
            var overview = await GetSessionJsonAsync(other, "/api/agents");
            Assert.DoesNotContain(overview.GetProperty("grants").EnumerateArray(), g => g.GetProperty("id").GetString() == session.GrantId);
            Assert.False(overview.GetProperty("servers").EnumerateArray().Single(server => server.GetProperty("code").GetString() == "huella").GetProperty("canConnect").GetBoolean());
            Assert.Equal(HttpStatusCode.NotFound, (await SendSessionAsync(other, HttpMethod.Delete, $"/api/agents/grants/{session.GrantId}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendSessionAsync(other, HttpMethod.Put, $"/api/agents/grants/{session.GrantId}/scopes", new { scopes = new[] { "read", "write" } })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/agents/grants/{session.GrantId}/activity")).StatusCode);
        }

        // La concesión del dueño sigue intacta.
        Assert.False((await CallAsync(session.Token, "huella_get_profile", new { })).IsError);
    }

    [RequiresPostgresFact]
    public async Task Agent_token_is_useless_on_the_web_api_and_the_session_cookie_is_useless_on_mcp()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read", "write", "delete"]);

        var api = Anonymous();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/huella/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/agents")).StatusCode);

        // El navegador con sesión (cookie) no entra a /mcp sin un token de agente.
        using var cookieOnly = await PostMcpAsync(owner, null, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, cookieOnly.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Origin_header_is_validated_and_cors_is_limited_to_known_origins()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        var client = Anonymous();

        using var evil = McpRequest(session.Token, "tools/list");
        evil.Headers.Add("Origin", "https://evil.example");
        using var denied = await client.SendAsync(evil);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using var local = McpRequest(session.Token, "tools/list");
        local.Headers.Add("Origin", "http://localhost:6274");
        using var allowed = await client.SendAsync(local);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal("http://localhost:6274", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/mcp/huella");
        preflight.Headers.Add("Origin", "https://claude.ai");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        using var pre = await client.SendAsync(preflight);
        Assert.Equal(HttpStatusCode.NoContent, pre.StatusCode);
        Assert.Equal("https://claude.ai", pre.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var badPre = new HttpRequestMessage(HttpMethod.Options, "/mcp/huella");
        badPre.Headers.Add("Origin", "https://evil.example");
        using var badPreResponse = await client.SendAsync(badPre);
        Assert.Equal(HttpStatusCode.Forbidden, badPreResponse.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Tokens_are_stored_only_as_hashes()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var session = await ConnectAsync(owner, ["read"]);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hashes = await db.AgentTokens.AsNoTracking().Select(x => x.TokenHash).ToListAsync();
        Assert.Contains(SHA256.HashData(Encoding.UTF8.GetBytes(session.Token)), hashes, new BytesComparer());
        Assert.Contains(SHA256.HashData(Encoding.UTF8.GetBytes(session.Refresh)), hashes, new BytesComparer());
        Assert.All(hashes, h => Assert.Equal(32, h.Length));
        var codes = await db.AgentAuthCodes.AsNoTracking().Select(x => x.CodeHash).ToListAsync();
        Assert.All(codes, h => Assert.Equal(32, h.Length));
    }

    [RequiresPostgresFact]
    public async Task Changing_the_password_revokes_every_agent_grant_of_the_account()
    {
        // Cuenta Member sin acceso a Huella: se prueba el gancho de sesiones sobre una concesión creada directamente.
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var userId = await db.Users.Where(x => x.Email == MemberEmail).Select(x => x.Id).SingleAsync();
        var client = new Pastel.Modules.Identity.Domain.AgentClient { ClientId = "pastel_hook_" + Guid.NewGuid().ToString("N")[..8], Name = "Hook", RedirectUris = [Redirect] };
        var grant = new Pastel.Modules.Identity.Domain.AgentGrant
        {
            UserId = userId,
            Client = client,
            Module = "huella",
            Scopes = ["read"],
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
        };
        db.AgentGrants.Add(grant);
        await db.SaveChangesAsync();

        await Pastel.Modules.Identity.Features.Agents.AgentStore.RevokeAllForUserAsync(db, userId, DateTimeOffset.UtcNow, CancellationToken.None);
        await db.SaveChangesAsync();
        var stored = await db.AgentGrants.AsNoTracking().SingleAsync(x => x.Id == grant.Id);
        Assert.NotNull(stored.RevokedAt);
        Assert.Equal("account_changed", stored.RevokedReason);
    }

    [RequiresPostgresFact]
    public async Task Approving_requires_the_csrf_token_like_every_other_write_of_the_session()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var clientId = await RegisterAsync(Anonymous());
        var (_, challenge) = NewPkce();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/agents/authorize")
        {
            Content = JsonContent.Create(new { request = AuthorizeRequest(clientId, challenge, "huella:read"), approve = true, scopes = new[] { "read" } }),
        };
        using var withoutCsrf = await owner.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, withoutCsrf.StatusCode);

        using var revoke = new HttpRequestMessage(HttpMethod.Delete, $"/api/agents/grants/{Guid.NewGuid()}");
        using var revokeWithoutCsrf = await owner.SendAsync(revoke);
        Assert.Equal(HttpStatusCode.Forbidden, revokeWithoutCsrf.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Two_agents_with_different_levels_never_see_each_others_tools()
    {
        var owner = await SessionAsync(OwnerEmail, OwnerPassword);
        var reader = await ConnectAsync(owner, ["read"]);
        var full = await ConnectAsync(owner, ["read", "write", "delete"]);

        async Task<HashSet<string>> ToolsOf(string token) =>
            (await McpAsync(token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()!).ToHashSet();

        for (var i = 0; i < 3; i++)
        {
            var small = await ToolsOf(reader.Token);
            var big = await ToolsOf(full.Token);
            Assert.DoesNotContain("huella_update_profile", small);
            Assert.DoesNotContain("huella_delete_offer", small);
            Assert.Contains("huella_delete_offer", big);
            Assert.Contains("huella_update_profile", big);
            Assert.True(big.IsSupersetOf(small));
        }

        var parallel = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => ToolsOf(i % 2 == 0 ? reader.Token : full.Token)));
        Assert.All(parallel.Where((_, i) => i % 2 == 0), tools => Assert.DoesNotContain("huella_delete_offer", tools));
        Assert.All(parallel.Where((_, i) => i % 2 == 1), tools => Assert.Contains("huella_delete_offer", tools));
    }

    [RequiresPostgresFact]
    public async Task Client_registration_is_rate_limited_per_ip()
    {
        var anonymous = Anonymous();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
        {
            using var response = await PostFormOrJsonAsync(anonymous, "/oauth/register", new { redirect_uris = new[] { Redirect }, client_name = "Flood" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(10, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
        // Otra IP no se ve afectada.
        using var other = await PostFormOrJsonAsync(Anonymous(), "/oauth/register", new { redirect_uris = new[] { Redirect }, client_name = "Otro" });
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
    }

    // ───────────── Ayudas ─────────────

    private sealed record Connected(string ClientId, string GrantId, string Token, string Refresh);

    private Task<Connected> ConnectAsync(HttpClient owner, string[] scopes) => ConnectAsync(_factory, owner, scopes);

    /// <summary>Flujo completo como lo haría un cliente MCP: registro, aprobación de la persona, canje con PKCE.</summary>
    private async Task<Connected> ConnectAsync(WebApplicationFactory<global::Program> factory, HttpClient owner, string[] scopes)
    {
        var anonymous = NewClient(factory);
        var clientId = await RegisterAsync(anonymous);
        var (verifier, challenge) = NewPkce();
        var code = await ApproveAsync(owner, clientId, challenge, scopes);
        using var response = await TokenAsync(anonymous, CodeForm(clientId, code, verifier));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        var json = JsonDocument.Parse(body).RootElement;
        var token = json.GetProperty("access_token").GetString()!;
        Assert.StartsWith("pst_a_", token, StringComparison.Ordinal);
        Assert.StartsWith("pst_r_", json.GetProperty("refresh_token").GetString(), StringComparison.Ordinal);
        Assert.Equal("Bearer", json.GetProperty("token_type").GetString());
        Assert.Equal(string.Join(' ', scopes.Select(s => "huella:" + s)), json.GetProperty("scope").GetString());

        var overview = await GetSessionJsonAsync(owner, "/api/agents");
        var grantId = overview.GetProperty("grants").EnumerateArray().First(g => g.GetProperty("status").GetString() == "active").GetProperty("id").GetString()!;
        return new Connected(clientId, grantId, token, json.GetProperty("refresh_token").GetString()!);
    }

    private async Task<string> RegisterAsync(HttpClient anonymous)
    {
        using var response = await PostFormOrJsonAsync(anonymous, "/oauth/register", new { redirect_uris = new[] { Redirect }, client_name = "Claude (prueba)" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("client_id").GetString()!;
    }

    private static object AuthorizeRequest(string clientId, string challenge, string scope) => new Dictionary<string, string>
    {
        ["client_id"] = clientId,
        ["redirect_uri"] = Redirect,
        ["response_type"] = "code",
        ["code_challenge"] = challenge,
        ["code_challenge_method"] = "S256",
        ["state"] = "estado",
        ["scope"] = scope,
        ["resource"] = Resource,
    };

    private async Task<string> NewAuthorizeQueryAsync(HttpClient anonymous, string scopes)
    {
        var clientId = await RegisterAsync(anonymous);
        var (_, challenge) = NewPkce();
        var request = (Dictionary<string, string>)AuthorizeRequest(clientId, challenge, string.Join(' ', scopes.Split(' ').Select(s => "huella:" + s)));
        return string.Join('&', request.Select(x => $"{x.Key}={Uri.EscapeDataString(x.Value)}"));
    }

    private static async Task<string> ApproveAsync(HttpClient owner, string clientId, string challenge, string[] scopes)
    {
        var response = await SendSessionAsync(owner, HttpMethod.Post, "/api/agents/authorize", new
        {
            request = AuthorizeRequest(clientId, challenge, string.Join(' ', scopes.Select(s => "huella:" + s))),
            approve = true,
            scopes,
        });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        var url = new Uri(JsonDocument.Parse(text).RootElement.GetProperty("redirectUrl").GetString()!);
        Assert.Equal("claude.ai", url.Host);
        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("estado", query["state"]);
        Assert.Equal("http://localhost", query["iss"]);
        return query["code"]!;
    }

    private static Dictionary<string, string> CodeForm(string clientId, string code, string verifier) => new()
    {
        ["grant_type"] = "authorization_code",
        ["client_id"] = clientId,
        ["code"] = code,
        ["code_verifier"] = verifier,
        ["redirect_uri"] = Redirect,
        ["resource"] = Resource,
    };

    private static (string verifier, string challenge) NewPkce()
    {
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (verifier, challenge);
    }

    private static Task<HttpResponseMessage> TokenAsync(HttpClient client, Dictionary<string, string> form) =>
        client.PostAsync("/oauth/token", new FormUrlEncodedContent(form));

    private static Task<HttpResponseMessage> PostFormOrJsonAsync(HttpClient client, string path, object body) =>
        client.PostAsJsonAsync(path, body);

    private HttpClient Anonymous() => NewClient(_factory);

    private HttpClient NewClient(WebApplicationFactory<global::Program> factory)
    {
        var client = QaSupport.NewClient(factory);
        var n = Interlocked.Increment(ref _nextIp) + Random.Shared.Next(0, 200) * 1000;
        client.DefaultRequestHeaders.Add("X-Test-Ip", $"10.{n / 62500 % 250}.{n / 250 % 250}.{n % 250 + 1}");
        _clients.Add(client);
        return client;
    }

    private Task<HttpClient> SessionAsync(string email, string password) => SessionAsync(_factory, email, password);

    private async Task<HttpClient> SessionAsync(WebApplicationFactory<global::Program> factory, string email, string password)
    {
        var client = NewClient(factory);
        await QaSupport.LoginAsync(client, email, password);
        return client;
    }

    private static Task<HttpResponseMessage> SendSessionAsync(HttpClient client, HttpMethod method, string path, object? body = null) =>
        QaSupport.SendAsync(client, method, path, body);

    private static async Task<JsonElement> GetSessionJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string path) => await GetSessionJsonAsync(client, path);

    // ── MCP (JSON-RPC por Streamable HTTP, respuesta SSE o JSON) ──

    private static HttpRequestMessage McpRequest(string? token, string method, object? parameters = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/huella")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters ?? new { } }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private static async Task<HttpResponseMessage> PostMcpAsync(HttpClient client, string? token, string method, object? parameters = null)
    {
        using var request = McpRequest(token, method, parameters);
        return await client.SendAsync(request);
    }

    private Task<JsonElement> McpAsync(string token, string method, object? parameters = null) => McpAsync(Anonymous(), token, method, parameters);

    private static async Task<JsonElement> McpAsync(HttpClient client, string token, string method, object? parameters = null)
    {
        using var response = await PostMcpAsync(client, token, method, parameters);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{method}: {(int)response.StatusCode} {text}");
        var json = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("data:", StringComparison.Ordinal)).Select(l => l[5..].Trim()).LastOrDefault() ?? text;
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private sealed record ToolOutcome(bool IsError, string Text);

    private Task<ToolOutcome> CallAsync(string token, string tool, object arguments) => CallAsync(_factory, token, tool, arguments);

    private async Task<ToolOutcome> CallAsync(WebApplicationFactory<global::Program> factory, string token, string tool, object arguments)
    {
        var reply = await McpAsync(NewClient(factory), token, "tools/call", new { name = tool, arguments });
        Assert.True(reply.TryGetProperty("result", out var result), reply.ToString());
        var text = string.Concat(result.GetProperty("content").EnumerateArray().Where(c => c.GetProperty("type").GetString() == "text").Select(c => c.GetProperty("text").GetString()));
        return new ToolOutcome(result.TryGetProperty("isError", out var isError) && isError.GetBoolean(), text);
    }

    /// <summary>Un fallo puede llegar como error JSON-RPC (herramienta desconocida) o como resultado con isError.</summary>
    private static bool IsFailure(JsonElement reply) =>
        reply.TryGetProperty("error", out _) || (reply.TryGetProperty("result", out var result) && result.TryGetProperty("isError", out var e) && e.GetBoolean());

    private sealed class MovableClock : IClock
    {
        private TimeSpan _offset;

        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow + _offset;

        public void Advance(TimeSpan by) => _offset += by;
    }

    private sealed class BytesComparer : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[]? x, byte[]? y) => x is not null && y is not null && x.AsSpan().SequenceEqual(y);

        public int GetHashCode(byte[] obj) => BitConverter.ToInt32(obj, 0);
    }
}
