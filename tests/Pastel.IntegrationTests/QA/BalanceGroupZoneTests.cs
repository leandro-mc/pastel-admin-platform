using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Zona horaria de los grupos de Balance (D9): es del grupo, no de cada persona. Al crearlo sin zona se usa la de «Mi cuenta» de quien
/// lo crea (si no, Costa Rica); una explícita siempre manda y sigue validándose; los demás miembros ven la zona del grupo, no la suya.
/// Cuentas propias por prueba (no se toca la zona de las sembradas). Requieren pastel_integration_tests.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class BalanceGroupZoneTests(IdentityApiFactory factory) : IClassFixture<IdentityApiFactory>, IDisposable
{
    private readonly WebApplicationFactory<global::Program> _host = AccountQa.CreateHost(factory);
    private readonly List<HttpClient> _clients = [];

    public void Dispose()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        _host.Dispose();
    }

    [Trait("RequirementId", "BALANCE-D9")]
    [RequiresPostgresFact]
    public async Task A_new_group_defaults_to_the_zone_of_my_account_unless_one_is_given_and_an_invalid_one_is_still_rejected()
    {
        var ana = await NewPersonAsync("Ana zona", "America/Bogota");
        var group = await CreateAsync(ana, new { name = "Viaje sin zona", currencyCode = "USD" });
        Assert.Equal("America/Bogota", (await GroupAsync(ana, group)).GetProperty("timeZone").GetString());

        // Una zona en blanco equivale a no enviarla.
        group = await CreateAsync(ana, new { name = "Zona en blanco", currencyCode = "USD", timeZone = "  " });
        Assert.Equal("America/Bogota", (await GroupAsync(ana, group)).GetProperty("timeZone").GetString());

        // La explícita manda sobre la de la cuenta.
        group = await CreateAsync(ana, new { name = "Zona elegida", currencyCode = "USD", timeZone = "Europe/Madrid" });
        Assert.Equal("Europe/Madrid", (await GroupAsync(ana, group)).GetProperty("timeZone").GetString());

        // Y una explícita inválida se rechaza como siempre, aunque la cuenta tenga una buena: no se sustituye en silencio.
        using var rejected = await QaSupport.SendAsync(
            ana, HttpMethod.Post, "/api/balance/groups", new { name = "Zona mala", currencyCode = "USD", timeZone = "Marte/Olimpo" });
        var problem = await QaSupport.AssertProblemAsync(rejected, HttpStatusCode.BadRequest);
        Assert.Contains("timeZone", problem.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }

    [Trait("RequirementId", "BALANCE-D9")]
    [RequiresPostgresFact]
    public async Task Without_a_usable_my_account_zone_a_new_group_uses_costa_rica_and_never_fails()
    {
        var beto = await NewPersonAsync("Beto sin zona", timeZoneId: null);
        var group = await CreateAsync(beto, new { name = "Sin zona de cuenta", currencyCode = "CRC" });
        Assert.Equal("America/Costa_Rica", (await GroupAsync(beto, group)).GetProperty("timeZone").GetString());

        // Una zona de la cuenta que Balance no acepta (sin «/», p. ej. EST5EDT) cae a Costa Rica en vez de rechazar el grupo.
        var carla = await NewPersonAsync("Carla zona rara", "EST5EDT");
        group = await CreateAsync(carla, new { name = "Zona rara de cuenta", currencyCode = "CRC" });
        Assert.Equal("America/Costa_Rica", (await GroupAsync(carla, group)).GetProperty("timeZone").GetString());
    }

    [Trait("RequirementId", "BALANCE-D9")]
    [RequiresPostgresFact]
    public async Task The_zone_belongs_to_the_group_so_every_member_sees_the_same_one_whatever_their_own_account_says()
    {
        var ana = await NewPersonAsync("Ana creadora", "America/Bogota");
        var diego = await NewPersonAsync("Diego Tokio", "Asia/Tokyo");
        var group = await CreateAsync(ana, new { name = "Un solo día para todos", currencyCode = "USD" });

        using (var invitation = await ana.GetAsync($"/api/balance/groups/{group}/invitation"))
        {
            Assert.Equal(HttpStatusCode.OK, invitation.StatusCode);
            var credential = await JsonAsync(invitation);
            using var joined = await QaSupport.SendAsync(diego, HttpMethod.Post, "/api/balance/join", new
            {
                token = credential.GetProperty("token").GetString(),
                code = credential.GetProperty("code").GetString(),
            });
            Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        }

        var seenByAna = await GroupAsync(ana, group);
        var seenByDiego = await GroupAsync(diego, group);
        Assert.Equal("America/Bogota", seenByDiego.GetProperty("timeZone").GetString());
        Assert.Equal(seenByAna.GetProperty("timeZone").GetString(), seenByDiego.GetProperty("timeZone").GetString());
        Assert.Equal(seenByAna.GetProperty("today").GetString(), seenByDiego.GetProperty("today").GetString());

        // Crear un grupo propio no cambia el de Ana, y un miembro sin derecho de administración no puede cambiar la zona del grupo.
        var other = await CreateAsync(diego, new { name = "Grupo de Diego", currencyCode = "USD" });
        Assert.Equal("Asia/Tokyo", (await GroupAsync(diego, other)).GetProperty("timeZone").GetString());
        Assert.Equal("America/Bogota", (await GroupAsync(ana, group)).GetProperty("timeZone").GetString());
        using var denied = await QaSupport.SendAsync(
            diego, HttpMethod.Patch, $"/api/balance/groups/{group}",
            new { name = seenByDiego.GetProperty("name").GetString(), timeZone = "Asia/Tokyo", version = seenByDiego.GetProperty("version").GetUInt32() });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Trait("RequirementId", "BALANCE-D9")]
    [RequiresPostgresFact]
    public async Task The_zone_of_an_existing_group_stays_editable_by_its_admin_and_is_not_tied_to_my_account()
    {
        var ana = await NewPersonAsync("Ana edita zona", "America/Bogota");
        var group = await CreateAsync(ana, new { name = "Zona editable", currencyCode = "USD" });
        var detail = await GroupAsync(ana, group);

        using var changed = await QaSupport.SendAsync(
            ana, HttpMethod.Patch, $"/api/balance/groups/{group}",
            new { name = "Zona editable", timeZone = "Pacific/Auckland", version = detail.GetProperty("version").GetUInt32() });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal("Pacific/Auckland", (await GroupAsync(ana, group)).GetProperty("timeZone").GetString());

        // Cambiar la zona de la cuenta después no mueve la del grupo.
        using var account = await QaSupport.SendAsync(
            ana, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "Ana edita zona", timeZoneId = "America/Mexico_City" });
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        Assert.Equal("Pacific/Auckland", (await GroupAsync(ana, group)).GetProperty("timeZone").GetString());
    }

    [Trait("RequirementId", "BALANCE-D9")]
    [RequiresPostgresFact]
    public async Task An_agent_creates_groups_with_the_zone_of_its_own_person_and_an_invalid_or_missing_one_falls_back_to_costa_rica()
    {
        using var kit = new AgentsKit(factory, "balance");
        var ana = await AccountQa.CreateUserAsync(_host, "Ana agente", timeZoneId: "America/Bogota");
        var beto = await AccountQa.CreateUserAsync(_host, "Beto agente", timeZoneId: null);
        var agentAna = await ConnectAgentAsync(kit, ana.Email);
        var agentBeto = await ConnectAgentAsync(kit, beto.Email);

        // Cada agente usa la zona de su propia persona; la de Ana nunca llega al grupo que crea el agente de Beto.
        Assert.Equal("America/Bogota", await CreateWithAgentAsync(kit, agentAna, "Del agente de Ana"));
        Assert.Equal("America/Costa_Rica", await CreateWithAgentAsync(kit, agentBeto, "Del agente de Beto"));

        // Una zona explícita manda.
        Assert.Equal("Europe/Madrid", await CreateWithAgentAsync(kit, agentAna, "Zona elegida", "Europe/Madrid"));

        // Se lee en cada llamada, y una zona inválida o ausente en la cuenta cae a Costa Rica sin romper la herramienta.
        await SetAccountZoneAsync(ana.Id, "Asia/Tokyo");
        Assert.Equal("Asia/Tokyo", await CreateWithAgentAsync(kit, agentAna, "Zona nueva de la cuenta"));
        foreach (var invalid in new string?[] { "Marte/Fobos", "EST5EDT", null })
        {
            await SetAccountZoneAsync(ana.Id, invalid);
            Assert.Equal("America/Costa_Rica", await CreateWithAgentAsync(kit, agentAna, "Zona inválida de la cuenta"));
        }
    }

    private async Task<string> ConnectAgentAsync(AgentsKit kit, string email)
    {
        var session = await kit.SessionAsync(email, AccountQa.Password);
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(session, HttpMethod.Put, "/api/auth/apps/balance"));
        return (await kit.ConnectAsync(session, "read", "write")).Token;
    }

    private static async Task<string> CreateWithAgentAsync(AgentsKit kit, string token, string name, string? timeZone = null)
    {
        var created = await kit.CallAsync(token, "balance_create_group", timeZone is null ? new { name, currencyCode = "USD" } : new { name, currencyCode = "USD", timeZone });
        Assert.False(created.IsError, created.Text);
        var id = JsonDocument.Parse(created.Text).RootElement.GetProperty("id").GetGuid();
        var detail = await kit.CallAsync(token, "balance_get_group", new { groupId = id });
        Assert.False(detail.IsError, detail.Text);
        return JsonDocument.Parse(detail.Text).RootElement.GetProperty("timeZone").GetString()!;
    }

    private async Task SetAccountZoneAsync(Guid userId, string? timeZoneId)
    {
        using var scope = _host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.TimeZoneId, timeZoneId));
    }

    private async Task<HttpClient> NewPersonAsync(string name, string? timeZoneId)
    {
        var user = await AccountQa.CreateUserAsync(_host, name, timeZoneId: timeZoneId);
        var client = QaSupport.NewClient(_host);
        _clients.Add(client);
        await QaSupport.LoginAsync(client, user.Email, AccountQa.Password);
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/auth/apps/balance"));
        return client;
    }

    private static async Task<Guid> CreateAsync(HttpClient client, object body)
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/balance/groups", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await JsonAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> GroupAsync(HttpClient client, Guid group)
    {
        using var response = await client.GetAsync($"/api/balance/groups/{group}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonAsync(response);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}
