using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Ayudas para probar el servidor MCP de una aplicación (<c>/mcp/&lt;módulo&gt;</c>) como lo haría un cliente real: registro,
/// aprobación de la persona, canje con PKCE y llamadas de herramientas. Cada cliente de prueba lleva su propia IP (cabecera de
/// prueba) para que los límites por IP de login y registro no se agoten entre pruebas. El modelo de las pruebas de Huella
/// (<see cref="AgentsMcpTests"/>) es la referencia de qué probar: flujo, niveles, aislamiento entre cuentas, permisos vivos,
/// revocación inmediata y herramientas que no se ven sin su nivel.
/// </summary>
internal sealed class AgentsKit : IDisposable
{
    public const string Redirect = "https://claude.ai/api/mcp/auth_callback";

    private readonly List<HttpClient> _clients = [];
    private int _nextIp;

    public AgentsKit(WebApplicationFactory<global::Program> factory, string module)
    {
        Module = module;
        Factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddTransient<IStartupFilter, TestClientIpFilter>()));
    }

    public string Module { get; }

    public WebApplicationFactory<global::Program> Factory { get; }

    /// <summary>El «recurso» OAuth del servidor de la aplicación, tal como lo publica la API en pruebas.</summary>
    public string Resource => "http://localhost/mcp/" + Module;

    public string McpPath => "/mcp/" + Module;

    public sealed record Connected(string ClientId, string GrantId, string Token, string Refresh);

    public sealed record ToolOutcome(bool IsError, string Text);

    public void Dispose()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    public HttpClient Anonymous()
    {
        var client = QaSupport.NewClient(Factory);
        var n = Interlocked.Increment(ref _nextIp) + Random.Shared.Next(0, 200) * 1000;
        client.DefaultRequestHeaders.Add("X-Test-Ip", $"10.{n / 62500 % 250}.{n / 250 % 250}.{n % 250 + 1}");
        _clients.Add(client);
        return client;
    }

    /// <summary>Un navegador con sesión iniciada (cookie y CSRF) de esa cuenta.</summary>
    public async Task<HttpClient> SessionAsync(string email, string password)
    {
        var client = Anonymous();
        await QaSupport.LoginAsync(client, email, password);
        return client;
    }

    /// <summary>Flujo completo: registro, aprobación de la persona con los niveles dados, canje con PKCE. Falla la prueba si algo se rechaza.</summary>
    public async Task<Connected> ConnectAsync(HttpClient session, params string[] scopes)
    {
        var anonymous = Anonymous();
        var clientId = await RegisterAsync(anonymous);
        var (verifier, challenge) = NewPkce();
        var code = await ApproveAsync(session, clientId, challenge, scopes);
        using var response = await anonymous.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = Redirect,
            ["resource"] = Resource,
        }));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal(string.Join(' ', scopes.Select(s => Module + ":" + s)), json.GetProperty("scope").GetString());

        var overview = await GetJsonAsync(session, "/api/agents");
        var grantId = overview.GetProperty("grants").EnumerateArray()
            .First(g => g.GetProperty("status").GetString() == "active" && g.GetProperty("module").GetString() == Module)
            .GetProperty("id").GetString()!;
        return new Connected(clientId, grantId, json.GetProperty("access_token").GetString()!, json.GetProperty("refresh_token").GetString()!);
    }

    public async Task<string> RegisterAsync(HttpClient anonymous)
    {
        using var response = await anonymous.PostAsJsonAsync("/oauth/register", new { redirect_uris = new[] { Redirect }, client_name = "Claude (prueba)" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("client_id").GetString()!;
    }

    /// <summary>La persona aprueba con los niveles elegidos; devuelve el código de autorización.</summary>
    public async Task<string> ApproveAsync(HttpClient session, string clientId, string challenge, string[] scopes)
    {
        using var response = await QaSupport.SendAsync(session, HttpMethod.Post, "/api/agents/authorize", new
        {
            request = AuthorizeRequest(clientId, challenge, string.Join(' ', scopes.Select(s => Module + ":" + s))),
            approve = true,
            scopes,
        });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        var url = new Uri(JsonDocument.Parse(text).RootElement.GetProperty("redirectUrl").GetString()!);
        return System.Web.HttpUtility.ParseQueryString(url.Query)["code"]!;
    }

    /// <summary>La persona intenta aprobar; devuelve la respuesta tal cual (para probar lo que se rechaza).</summary>
    public async Task<HttpResponseMessage> TryApproveAsync(HttpClient session, string[] scopes)
    {
        var clientId = await RegisterAsync(Anonymous());
        var (_, challenge) = NewPkce();
        return await QaSupport.SendAsync(session, HttpMethod.Post, "/api/agents/authorize", new
        {
            request = AuthorizeRequest(clientId, challenge, string.Join(' ', scopes.Select(s => Module + ":" + s))),
            approve = true,
            scopes,
        });
    }

    public Task<HttpResponseMessage> RevokeGrantAsync(HttpClient session, string grantId) =>
        QaSupport.SendAsync(session, HttpMethod.Delete, "/api/agents/grants/" + grantId);

    public Task<HttpResponseMessage> SetScopesAsync(HttpClient session, string grantId, params string[] scopes) =>
        QaSupport.SendAsync(session, HttpMethod.Put, $"/api/agents/grants/{grantId}/scopes", new { scopes });

    public async Task<JsonElement> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    // ── MCP (JSON-RPC por Streamable HTTP; la respuesta llega como SSE o JSON) ──

    public async Task<HttpResponseMessage> PostMcpAsync(string? token, string method, object? parameters = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, McpPath)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters ?? new { } }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await Anonymous().SendAsync(request);
    }

    public async Task<JsonElement> McpAsync(string token, string method, object? parameters = null)
    {
        using var response = await PostMcpAsync(token, method, parameters);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{method}: {(int)response.StatusCode} {text}");
        var json = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("data:", StringComparison.Ordinal))
            .Select(l => l[5..].Trim()).LastOrDefault() ?? text;
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    /// <summary>Los nombres de herramienta que este token ve (depende de los niveles concedidos).</summary>
    public async Task<string[]> ToolNamesAsync(string token)
    {
        var reply = await McpAsync(token, "tools/list");
        return reply.GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()!).ToArray();
    }

    /// <summary>Llama a una herramienta. Un fallo de la herramienta llega con <c>IsError</c> y un JSON con <c>error.code</c> y <c>error.message</c>.</summary>
    public async Task<ToolOutcome> CallAsync(string token, string tool, object? arguments = null)
    {
        var reply = await McpAsync(token, "tools/call", new { name = tool, arguments = arguments ?? new { } });
        Assert.True(reply.TryGetProperty("result", out var result), reply.ToString());
        var text = string.Concat(result.GetProperty("content").EnumerateArray()
            .Where(c => c.GetProperty("type").GetString() == "text").Select(c => c.GetProperty("text").GetString()));
        return new ToolOutcome(result.TryGetProperty("isError", out var isError) && isError.GetBoolean(), text);
    }

    /// <summary>Un fallo puede llegar como error JSON-RPC (herramienta desconocida) o como resultado con isError.</summary>
    public static bool IsFailure(JsonElement reply) =>
        reply.TryGetProperty("error", out _) || (reply.TryGetProperty("result", out var result) && result.TryGetProperty("isError", out var e) && e.GetBoolean());

    // ── Protocolo ──

    private Dictionary<string, string> AuthorizeRequest(string clientId, string challenge, string scope) => new()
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

    public static (string Verifier, string Challenge) NewPkce()
    {
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (verifier, challenge);
    }

    private sealed class TestClientIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-Ip"].ToString(), out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
