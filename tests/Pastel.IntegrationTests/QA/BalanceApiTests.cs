using System.Globalization;
using System.Net;
using System.Text.Json;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Pruebas esenciales de Balance sobre personas sin cuenta (<c>docs/modules/BALANCE.md</c> §1 y §3): solo la administración las crea y
/// las asocia, quien no tiene cuenta nunca administra, y asociar mueve los gastos sin romper el reparto. Usan las cuentas sembradas
/// (propietaria como administradora del grupo, las otras dos como miembros) y grupos propios; requieren pastel_integration_tests.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class BalanceApiTests : IClassFixture<IdentityApiFactory>, IDisposable
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string AdminEmail = "test.admin@pastel.local";
    private const string AdminPassword = "Local-Only-Test-Admin-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private readonly IdentityApiFactory _factory;
    private readonly List<HttpClient> _clients = [];

    public BalanceApiTests(IdentityApiFactory factory) => _factory = factory;

    public void Dispose()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    // Autorización: solo quien administra agrega personas sin cuenta; un miembro recibe 403 y quien no es del grupo, 404.
    [Trait("RequirementId", "BALANCE-E1-1")]
    [RequiresPostgresFact]
    public async Task Only_the_group_admin_can_add_people_without_account()
    {
        var owner = await LoginAsync(OwnerEmail, OwnerPassword);
        var member = await LoginAsync(MemberEmail, MemberPassword, activateBalance: true);
        var outsider = await LoginAsync(AdminEmail, AdminPassword, activateBalance: true);
        try
        {
            var group = await NewGroupAsync(owner);
            await JoinAsync(owner, member, group);

            using (var added = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = "  Ashley  " }))
            {
                Assert.Equal(HttpStatusCode.Created, added.StatusCode);
                var person = await JsonAsync(added);
                Assert.Equal("Ashley", person.GetProperty("displayName").GetString());
                Assert.False(person.GetProperty("hasAccount").GetBoolean());
                Assert.Equal("member", person.GetProperty("role").GetString());
            }

            using (var denied = await Send(member, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = "Beto" }))
            {
                var problem = await QaSupport.AssertProblemAsync(denied, HttpStatusCode.Forbidden);
                Assert.Equal("balance.forbidden", problem.GetProperty("code").GetString());
            }

            using (var hidden = await Send(outsider, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = "Beto" }))
            {
                await QaSupport.AssertProblemAsync(hidden, HttpStatusCode.NotFound);
            }

            using (var duplicate = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = "ASHLEY" }))
            {
                await QaSupport.AssertProblemAsync(duplicate, HttpStatusCode.BadRequest);
            }

            using (var blank = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = "   " }))
            {
                await QaSupport.AssertProblemAsync(blank, HttpStatusCode.BadRequest);
            }

            Assert.Equal(3, (await ParticipantsAsync(owner, group)).Count); // propietaria, miembro y Ashley: lo rechazado no se guardó
        }
        finally
        {
            await DeactivateBalanceAsync(member, outsider);
        }
    }

    // Integridad: una persona sin cuenta no puede nombrarse administradora (la base también lo impide con un CHECK).
    [Trait("RequirementId", "BALANCE-E1-2")]
    [RequiresPostgresFact]
    public async Task A_person_without_account_can_never_be_made_admin()
    {
        var owner = await LoginAsync(OwnerEmail, OwnerPassword);
        var group = await NewGroupAsync(owner);
        var ashley = await AddPersonAsync(owner, group, "Ashley");

        using var response = await Send(owner, HttpMethod.Put, $"{Base(group)}/participants/{ashley}/role", new { role = "admin" });
        var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("balance.participant.no_account", problem.GetProperty("code").GetString());
    }

    // Integridad y autorización: asociar mueve todos los gastos a quien tiene cuenta, borra a la persona sin cuenta,
    // deja los saldos sumando cero y rechaza lo que no corresponde.
    [Trait("RequirementId", "BALANCE-E1-3")]
    [RequiresPostgresFact]
    public async Task Linking_moves_the_expenses_and_keeps_the_balances_exact()
    {
        var owner = await LoginAsync(OwnerEmail, OwnerPassword);
        var member = await LoginAsync(MemberEmail, MemberPassword, activateBalance: true);
        try
        {
            var group = await NewGroupAsync(owner);
            var ashley = await AddPersonAsync(owner, group, "Ashley");
            var memberId = await JoinAsync(owner, member, group);
            var ownerId = (await ParticipantsAsync(owner, group)).Single(p => p.GetProperty("isMe").GetBoolean()).GetProperty("id").GetGuid();

            await AddExpenseAsync(owner, group, ashley, "Cena del grupo", "100.00");
            await AddExpenseAsync(owner, group, ashley, "Taxi al hotel", "30.50");
            await AddExpenseAsync(owner, group, memberId, "Supermercado", "10.00");
            var totalBefore = (await BalancesAsync(owner, group)).Total;

            // Un miembro no asocia; origen con cuenta y destino sin cuenta se rechazan; nada de eso cambia los datos.
            using (var denied = await Send(member, HttpMethod.Post, $"{Base(group)}/participants/{ashley}/link", new { intoParticipantId = memberId }))
            {
                await QaSupport.AssertProblemAsync(denied, HttpStatusCode.Forbidden);
            }

            using (var realToReal = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants/{ownerId}/link", new { intoParticipantId = memberId }))
            {
                var problem = await QaSupport.AssertProblemAsync(realToReal, HttpStatusCode.Conflict);
                Assert.Equal("balance.participant.has_account", problem.GetProperty("code").GetString());
            }

            using (var intoPlaceholder = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants/{ashley}/link", new { intoParticipantId = ashley }))
            {
                var problem = await QaSupport.AssertProblemAsync(intoPlaceholder, HttpStatusCode.Conflict);
                Assert.Equal("balance.participant.link_target_needs_account", problem.GetProperty("code").GetString());
            }

            Assert.Equal(3, (await ParticipantsAsync(owner, group)).Count);

            using (var linked = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants/{ashley}/link", new { intoParticipantId = memberId }))
            {
                Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
                var heir = await JsonAsync(linked);
                Assert.Equal(memberId, heir.GetProperty("id").GetGuid());
                Assert.Equal(3, heir.GetProperty("expenseCount").GetInt32()); // los 2 de Ashley y el propio
            }

            var people = await ParticipantsAsync(owner, group);
            Assert.Equal(2, people.Count);
            Assert.DoesNotContain(people, p => p.GetProperty("id").GetGuid() == ashley);
            Assert.All(people, p => Assert.True(p.GetProperty("hasAccount").GetBoolean()));

            var balances = await BalancesAsync(owner, group);
            Assert.Equal(totalBefore, balances.Total); // heredar no cambia lo gastado
            Assert.Equal(0m, balances.Rows.Sum(r => r.Balance)); // y los saldos siguen sumando cero
            Assert.Equal(140.50m, balances.Rows.Single(r => r.Id == memberId).Paid);
            Assert.Equal(0m, balances.Rows.Single(r => r.Id == ownerId).Paid);

            // Quien ya no existe en el grupo no se puede asociar otra vez.
            using var again = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants/{ashley}/link", new { intoParticipantId = memberId });
            var gone = await QaSupport.AssertProblemAsync(again, HttpStatusCode.NotFound);
            Assert.Equal("balance.participant.not_found", gone.GetProperty("code").GetString());
        }
        finally
        {
            await DeactivateBalanceAsync(member);
        }
    }

    // Integridad: en un grupo cerrado no se agrega ni se asocia a nadie (solo se puede leer).
    [Trait("RequirementId", "BALANCE-E1-4")]
    [RequiresPostgresFact]
    public async Task A_closed_group_rejects_adding_and_linking_people()
    {
        var owner = await LoginAsync(OwnerEmail, OwnerPassword);
        var member = await LoginAsync(MemberEmail, MemberPassword, activateBalance: true);
        try
        {
            var group = await NewGroupAsync(owner);
            var ashley = await AddPersonAsync(owner, group, "Ashley");
            var memberId = await JoinAsync(owner, member, group);
            using (var closed = await Send(owner, HttpMethod.Post, $"{Base(group)}/close"))
            {
                Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
            }

            using (var add = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = "Beto" }))
            {
                var problem = await QaSupport.AssertProblemAsync(add, HttpStatusCode.Conflict);
                Assert.Equal("balance.group.closed", problem.GetProperty("code").GetString());
            }

            using (var link = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants/{ashley}/link", new { intoParticipantId = memberId }))
            {
                var problem = await QaSupport.AssertProblemAsync(link, HttpStatusCode.Conflict);
                Assert.Equal("balance.group.closed", problem.GetProperty("code").GetString());
            }

            Assert.Equal(3, (await ParticipantsAsync(owner, group)).Count);
        }
        finally
        {
            await DeactivateBalanceAsync(member);
        }
    }

    // ---------------------------------------------------------------- apoyo

    private sealed record Row(Guid Id, decimal Paid, decimal Balance);

    private sealed record BalanceView(string Total, IReadOnlyList<Row> Rows);

    private static string Base(Guid group) => $"/api/balance/groups/{group}";

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object? body = null) =>
        QaSupport.SendAsync(client, method, path, body);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task<HttpClient> LoginAsync(string email, string password, bool activateBalance = false)
    {
        var client = QaSupport.NewClient(_factory);
        _clients.Add(client);
        await QaSupport.LoginAsync(client, email, password);
        if (activateBalance)
        {
            Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/auth/apps/balance"));
        }

        return client;
    }

    /// <summary>Deja las cuentas de prueba como estaban: sin Balance activada.</summary>
    private static async Task DeactivateBalanceAsync(params HttpClient[] clients)
    {
        foreach (var client in clients)
        {
            await QaSupport.StatusOfAsync(client, HttpMethod.Delete, "/api/auth/apps/balance");
        }
    }

    private static async Task<Guid> NewGroupAsync(HttpClient owner)
    {
        using var response = await Send(owner, HttpMethod.Post, "/api/balance/groups", new
        {
            name = $"Grupo QA {Guid.NewGuid():N}"[..20],
            description = (string?)null,
            currencyCode = "USD",
            startDate = "2026-12-01",
            timeZone = "America/Costa_Rica",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await JsonAsync(response)).GetProperty("id").GetGuid();
    }

    /// <summary>La persona entra con el enlace y el código que ve quien administra; devuelve su id de participante.</summary>
    private static async Task<Guid> JoinAsync(HttpClient owner, HttpClient joiner, Guid group)
    {
        using var invitation = await owner.GetAsync($"{Base(group)}/invitation");
        Assert.Equal(HttpStatusCode.OK, invitation.StatusCode);
        var credential = await JsonAsync(invitation);
        using var joined = await Send(joiner, HttpMethod.Post, "/api/balance/join", new
        {
            token = credential.GetProperty("token").GetString(),
            code = credential.GetProperty("code").GetString(),
        });
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        return (await ParticipantsAsync(joiner, group)).Single(p => p.GetProperty("isMe").GetBoolean()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> AddPersonAsync(HttpClient owner, Guid group, string name)
    {
        using var response = await Send(owner, HttpMethod.Post, $"{Base(group)}/participants", new { displayName = name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await JsonAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task AddExpenseAsync(HttpClient owner, Guid group, Guid payer, string description, string amount)
    {
        using var response = await Send(owner, HttpMethod.Post, $"{Base(group)}/expenses", new
        {
            payerId = payer,
            description,
            category = "otros",
            amount,
            date = "2026-12-02",
            version = 0,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<List<JsonElement>> ParticipantsAsync(HttpClient client, Guid group)
    {
        using var response = await client.GetAsync($"{Base(group)}/participants");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonAsync(response)).EnumerateArray().ToList();
    }

    private static async Task<BalanceView> BalancesAsync(HttpClient client, Guid group)
    {
        using var response = await client.GetAsync($"{Base(group)}/balances");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonAsync(response);
        decimal Money(JsonElement row, string name) => decimal.Parse(row.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);
        return new BalanceView(
            body.GetProperty("total").GetString()!,
            [.. body.GetProperty("rows").EnumerateArray().Select(r => new Row(r.GetProperty("participantId").GetGuid(), Money(r, "paid"), Money(r, "balance")))]);
    }
}
