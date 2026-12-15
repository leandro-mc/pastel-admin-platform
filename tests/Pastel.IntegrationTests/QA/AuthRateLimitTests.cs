using System.Net;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Límites de uso de la autenticación para clientes móviles (SECURITY.md, «Clientes nativos»): renovar la sesión tiene cuota propia
/// y no la agota quien reintenta ingresos desde la misma IP; al excederla, 429 con <c>Retry-After</c>. Usa su propio host (el limitador
/// vive en memoria y TestServer comparte IP), por eso esta clase no comparte fábrica con otras.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AuthRateLimitTests : IClassFixture<IdentityApiFactory>
{
    private readonly IdentityApiFactory _factory;

    public AuthRateLimitTests(IdentityApiFactory factory) => _factory = factory;

    [RequiresPostgresFact]
    public async Task Refreshing_a_session_has_its_own_quota_and_a_429_says_when_to_retry()
    {
        _ = _factory.Server;
        using var client = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(client, "test.member@pastel.local", "Local-Only-Test-Member-2026!");

        // Reintentos de ingreso desde la misma IP agotan la cuota de ingreso (12/min)…
        var limited = 0;
        for (var attempt = 0; attempt < 14; attempt++)
        {
            using var response = await QaSupport.SendAsync(
                client, HttpMethod.Post, "/api/auth/login", new { email = $"nadie.{attempt}@pastel.test", password = "Local-Only-Wrong-2026!" });
            limited += response.StatusCode == HttpStatusCode.TooManyRequests ? 1 : 0;
        }

        Assert.True(limited > 0, "El ingreso debería llegar a su límite por IP.");

        // …pero renovar la sesión sigue disponible (cuota propia de 30/min) y rota la cookie de refresh.
        using var refreshed = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/refresh");
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);

        // Al pasar de su cuota responde 429 con la espera sugerida.
        HttpResponseMessage? rejected = null;
        for (var attempt = 0; attempt < 32 && rejected is null; attempt++)
        {
            var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/refresh");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                rejected = response;
            }
            else
            {
                response.Dispose();
            }
        }

        Assert.NotNull(rejected);
        using (rejected)
        {
            var problem = await QaSupport.AssertProblemAsync(rejected, HttpStatusCode.TooManyRequests);
            Assert.Equal("platform.rate_limited", problem.GetProperty("code").GetString());
            Assert.True(rejected.Headers.RetryAfter is not null, "Falta Retry-After.");
        }
    }
}
