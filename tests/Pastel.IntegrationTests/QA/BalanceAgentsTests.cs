using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Servidor MCP de Balance para agentes (<c>/mcp/balance</c>, docs/SECURITY.md «Agentes de IA»): herramientas por nivel, permisos vivos y
/// exactos, aislamiento entre cuentas y entre grupos, llamadas de cada área por los manejadores reales (con el mismo rechazo que la
/// API web) y revocación inmediata. Usan las cuentas sembradas: la propietaria administra, las otras dos activan Balance por su cuenta
/// y la desactivan al terminar. El flujo OAuth y las llamadas salen de <see cref="AgentsKit"/>.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class BalanceAgentsTests : IClassFixture<IdentityApiFactory>, IDisposable
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string AdminEmail = "test.admin@pastel.local";
    private const string AdminPassword = "Local-Only-Test-Admin-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";
    private const string Manage = "balance.groups.manage";

    private static readonly string[] ReadTools =
    [
        "balance_get_balances", "balance_get_expense_sheet", "balance_get_group", "balance_get_group_history", "balance_get_settlement",
        "balance_list_categories", "balance_list_currencies", "balance_list_expenses", "balance_list_groups", "balance_list_participants",
    ];

    private static readonly string[] WriteTools =
    [
        "balance_add_expense", "balance_add_participant", "balance_change_group_currency", "balance_close_group", "balance_create_group",
        "balance_reopen_group", "balance_update_expense", "balance_update_group",
    ];

    private static readonly string[] DeleteTools =
    [
        "balance_delete_expense", "balance_delete_group", "balance_leave_group", "balance_link_participant", "balance_remove_participant",
        "balance_save_expense_sheet", "balance_set_participant_role",
    ];

    private static readonly string[] All = ["read", "write", "delete"];

    private readonly AgentsKit _kit;

    public BalanceAgentsTests(IdentityApiFactory factory) => _kit = new AgentsKit(factory, "balance");

    public void Dispose() => _kit.Dispose();

    // ───────────── Niveles ─────────────

    [RequiresPostgresFact]
    public async Task Each_level_lists_only_its_tools_and_a_hidden_tool_cannot_be_called_by_name()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);

        var read = await ConnectAsync(owner, "read");
        Assert.Equal(ReadTools, (await _kit.ToolNamesAsync(read.Token)).Order(StringComparer.Ordinal));

        var write = await ConnectAsync(owner, "read", "write");
        var writeNames = await _kit.ToolNamesAsync(write.Token);
        Assert.Equal(ReadTools.Concat(WriteTools).Order(StringComparer.Ordinal), writeNames.Order(StringComparer.Ordinal));
        Assert.All(DeleteTools, name => Assert.DoesNotContain(name, writeNames));

        var full = await ConnectAsync(owner, All);
        Assert.Equal(ReadTools.Concat(WriteTools).Concat(DeleteTools).Order(StringComparer.Ordinal), (await _kit.ToolNamesAsync(full.Token)).Order(StringComparer.Ordinal));

        // Los argumentos opcionales no son obligatorios para el cliente y los esenciales sí.
        var tools = (await _kit.McpAsync(full.Token, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        Assert.Empty(RequiredOf(tools, "balance_list_groups"));
        Assert.Equal(["amount", "date", "description", "groupId"], RequiredOf(tools, "balance_add_expense").Order(StringComparer.Ordinal));
        Assert.Equal(["groupId", "participantId", "role"], RequiredOf(tools, "balance_set_participant_role").Order(StringComparer.Ordinal));

        // Una herramienta que el nivel no incluye no se ve y llamarla por su nombre no hace nada.
        var name = "Intruso " + Guid.NewGuid().ToString("N")[..8];
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(read.Token, "tools/call", new { name = "balance_create_group", arguments = new { name, currencyCode = "USD" } })));
        var created = Id(await Ok(full.Token, "balance_create_group", new { name = Unique("Nivel"), currencyCode = "USD" }));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(write.Token, "tools/call", new { name = "balance_delete_group", arguments = new { groupId = created } })));
        Assert.Equal(created, Id(await Ok(read.Token, "balance_get_group", new { groupId = created })));
        var groups = await Ok(read.Token, "balance_list_groups", new { pageSize = 100 });
        Assert.DoesNotContain(groups.GetProperty("items").EnumerateArray(), g => g.GetProperty("name").GetString() == name);
    }

    [RequiresPostgresFact]
    public async Task Lowering_the_level_or_revoking_the_grant_takes_effect_immediately()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var grant = await ConnectAsync(owner, All);
        var group = Id(await Ok(grant.Token, "balance_create_group", new { name = Unique("Nivel"), currencyCode = "USD" }));

        using var lower = await _kit.SetScopesAsync(owner, grant.GrantId, "read");
        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);
        Assert.Equal(ReadTools, (await _kit.ToolNamesAsync(grant.Token)).Order(StringComparer.Ordinal));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(grant.Token, "tools/call", new { name = "balance_close_group", arguments = new { groupId = group } })));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(grant.Token, "tools/call", new { name = "balance_delete_group", arguments = new { groupId = group } })));
        Assert.False((await Ok(grant.Token, "balance_get_group", new { groupId = group })).GetProperty("isClosed").GetBoolean());

        using var raise = await _kit.SetScopesAsync(owner, grant.GrantId, "read", "write");
        Assert.Equal(HttpStatusCode.OK, raise.StatusCode);
        await Ok(grant.Token, "balance_close_group", new { groupId = group });
        Assert.True((await Ok(grant.Token, "balance_get_group", new { groupId = group })).GetProperty("isClosed").GetBoolean());

        using var revoke = await _kit.RevokeGrantAsync(owner, grant.GrantId);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var list = await _kit.PostMcpAsync(grant.Token, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        using var call = await _kit.PostMcpAsync(grant.Token, "tools/call", new { name = "balance_list_groups", arguments = new { } });
        Assert.Equal(HttpStatusCode.Unauthorized, call.StatusCode);
    }

    // ───────────── Permisos vivos y exactos ─────────────

    [RequiresPostgresFact]
    public async Task Permissions_are_checked_on_every_call_and_each_level_needs_its_exact_one()
    {
        var member = await _kit.SessionAsync(MemberEmail, MemberPassword);
        var outsider = await _kit.SessionAsync(AdminEmail, AdminPassword);
        try
        {
            // Sin Balance activada (sin balance.access) no se puede conceder ni el nivel de lectura.
            Assert.Equal(HttpStatusCode.Forbidden, (await _kit.TryApproveAsync(outsider, ["read"])).StatusCode);

            await ActivateAsync(member);
            var grant = await ConnectAsync(member, All);
            var group = Id(await Ok(grant.Token, "balance_create_group", new { name = Unique("Vivo"), currencyCode = "USD" }));
            await Ok(grant.Token, "balance_add_expense", new { groupId = group, description = "Antes de quitar", amount = "5.00", date = "2026-12-03" });

            // Sin balance.groups.manage (conserva balance.access): la lectura sigue y toda escritura se niega, igual que en la web.
            await SetDenyAsync(MemberEmail, Manage, deny: true);
            Assert.Equal(1, (await Ok(grant.Token, "balance_list_expenses", new { groupId = group })).GetProperty("total").GetInt32());
            await Fail(grant.Token, "balance_create_group", new { name = Unique("Negado"), currencyCode = "USD" }, "agents.permission.missing");
            await Fail(grant.Token, "balance_add_expense", new { groupId = group, description = "Negado", amount = "5.00", date = "2026-12-03" }, "agents.permission.missing");
            await Fail(grant.Token, "balance_delete_group", new { groupId = group }, "agents.permission.missing");
            Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Post, "/api/balance/groups", new { name = "Web negado", currencyCode = "USD" }));
            Assert.Equal(1, (await Ok(grant.Token, "balance_get_group", new { groupId = group })).GetProperty("expenseCount").GetInt32());

            // Tampoco se puede conceder ahora un nivel que esa cuenta ya no puede ejercer; leer sí.
            Assert.Equal(HttpStatusCode.BadRequest, (await _kit.TryApproveAsync(member, ["read", "write"])).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await _kit.TryApproveAsync(member, ["read", "delete"])).StatusCode);
            var readOnly = await ConnectAsync(member, "read");
            Assert.Equal(ReadTools, (await _kit.ToolNamesAsync(readOnly.Token)).Order(StringComparer.Ordinal));

            // Al devolver el permiso, la misma concesión vuelve a escribir (nada se recuerda: se evalúa en cada llamada).
            await SetDenyAsync(MemberEmail, Manage, deny: false);
            await Ok(grant.Token, "balance_add_expense", new { groupId = group, description = "Después de devolver", amount = "6.00", date = "2026-12-03" });

            // Sin balance.access se niega hasta leer.
            await DeactivateAsync(member);
            await Fail(grant.Token, "balance_list_groups", new { }, "agents.permission.missing");
            await Fail(grant.Token, "balance_get_group", new { groupId = group }, "agents.permission.missing");
            Assert.Equal(HttpStatusCode.Forbidden, (await _kit.TryApproveAsync(member, ["read"])).StatusCode);
        }
        finally
        {
            await SetDenyAsync(MemberEmail, Manage, deny: false);
            await DeactivateAsync(member, outsider);
        }
    }

    // ───────────── Aislamiento entre cuentas y entre miembros de un grupo ─────────────

    [RequiresPostgresFact]
    public async Task An_agent_never_reaches_a_group_of_another_account_and_a_member_keeps_the_limits_of_the_role()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var member = await _kit.SessionAsync(MemberEmail, MemberPassword);
        var outsider = await _kit.SessionAsync(AdminEmail, AdminPassword);
        try
        {
            await ActivateAsync(member, outsider);
            var ownerAgent = (await ConnectAsync(owner, All)).Token;
            var memberAgent = (await ConnectAsync(member, All)).Token;
            var outsiderAgent = (await ConnectAsync(outsider, All)).Token;

            // C: la propietaria administra, la miembro participa y Ashley (sin cuenta) acompaña. B: de otra cuenta.
            var c = Id(await Ok(ownerAgent, "balance_create_group", new { name = Unique("Grupo C"), currencyCode = "USD", startDate = "2026-12-01" }));
            var ashley = Id(await Ok(ownerAgent, "balance_add_participant", new { groupId = c, displayName = "Ashley" }));
            await JoinAsync(owner, member, c);
            var ownerPerson = await MeAsync(ownerAgent, c);
            var memberPerson = await MeAsync(memberAgent, c);
            Assert.NotEqual(ownerPerson, memberPerson);
            var e1 = await Ok(ownerAgent, "balance_add_expense", new { groupId = c, description = "Gasto de la administración", amount = "60.00", date = "2026-12-03" });
            var e2 = await Ok(memberAgent, "balance_add_expense", new { groupId = c, description = "Gasto de la persona miembro", amount = "20.00", date = "2026-12-03" });
            var e1Id = Id(e1);
            var e2Id = Id(e2);
            Assert.Equal(ownerPerson, e1.GetProperty("payerId").GetString());
            Assert.Equal(memberPerson, e2.GetProperty("payerId").GetString()); // sin payerId, paga quien autorizó al agente

            var b = Id(await Ok(outsiderAgent, "balance_create_group", new { name = Unique("Grupo B"), currencyCode = "EUR" }));
            await Ok(outsiderAgent, "balance_add_expense", new { groupId = b, description = "Gasto secreto de otro grupo", amount = "55.00", date = "2026-12-03" });

            // Otra cuenta, fuera del grupo C: nada de C existe para ella, ni leyendo ni escribiendo ni eliminando.
            var intruder = new (string Tool, object Args)[]
            {
                ("balance_get_group", new { groupId = c }),
                ("balance_list_participants", new { groupId = c }),
                ("balance_list_expenses", new { groupId = c }),
                ("balance_get_expense_sheet", new { groupId = c }),
                ("balance_get_balances", new { groupId = c }),
                ("balance_get_settlement", new { groupId = c }),
                ("balance_get_group_history", new { groupId = c }),
                ("balance_update_group", new { groupId = c, name = "Robado", timeZone = "America/Costa_Rica", version = 0 }),
                ("balance_change_group_currency", new { groupId = c, currencyCode = "EUR" }),
                ("balance_close_group", new { groupId = c }),
                ("balance_reopen_group", new { groupId = c }),
                ("balance_delete_group", new { groupId = c }),
                ("balance_add_participant", new { groupId = c, displayName = "Intruso" }),
                ("balance_link_participant", new { groupId = c, participantId = ashley, intoParticipantId = ownerPerson }),
                ("balance_set_participant_role", new { groupId = c, participantId = ownerPerson, role = "member" }),
                ("balance_remove_participant", new { groupId = c, participantId = memberPerson }),
                ("balance_leave_group", new { groupId = c }),
                ("balance_add_expense", new { groupId = c, description = "Gasto intruso", amount = "1.00", date = "2026-12-03" }),
                ("balance_update_expense", new { groupId = c, expenseId = e1Id, description = "Gasto robado", amount = "1.00", date = "2026-12-03", version = 0 }),
                ("balance_delete_expense", new { groupId = c, expenseId = e1Id }),
                ("balance_save_expense_sheet", new { groupId = c, deletedIds = new[] { e1Id, e2Id } }),
            };
            foreach (var (tool, args) in intruder)
            {
                await Fail(outsiderAgent, tool, args, "balance.group.not_found");
            }

            // Y a la inversa: la propietaria no alcanza el grupo B.
            foreach (var (tool, args) in new (string, object)[]
            {
                ("balance_get_group", new { groupId = b }),
                ("balance_list_expenses", new { groupId = b }),
                ("balance_get_balances", new { groupId = b }),
                ("balance_add_expense", new { groupId = b, description = "Gasto intruso", amount = "1.00", date = "2026-12-03" }),
                ("balance_delete_group", new { groupId = b }),
            })
            {
                await Fail(ownerAgent, tool, args, "balance.group.not_found");
            }

            var ownerGroups = (await Ok(ownerAgent, "balance_list_groups", new { pageSize = 100 })).GetProperty("items").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToList();
            var outsiderGroups = (await Ok(outsiderAgent, "balance_list_groups", new { pageSize = 100 })).GetProperty("items").EnumerateArray().Select(g => g.GetProperty("id").GetString()).ToList();
            Assert.Contains(c, ownerGroups);
            Assert.DoesNotContain(b, ownerGroups);
            Assert.Contains(b, outsiderGroups);
            Assert.DoesNotContain(c, outsiderGroups);

            // Nada cambió por los intentos.
            var after = await Ok(ownerAgent, "balance_get_group", new { groupId = c });
            Assert.False(after.GetProperty("isClosed").GetBoolean());
            Assert.Equal(2, after.GetProperty("expenseCount").GetInt32());
            Assert.Equal(3, after.GetProperty("participantCount").GetInt32());
            Assert.Equal(1, (await Ok(outsiderAgent, "balance_get_group", new { groupId = b })).GetProperty("expenseCount").GetInt32());

            // La persona miembro de C conserva los límites de su rol, aunque su agente tenga todos los niveles.
            Assert.Equal("member", (await Ok(memberAgent, "balance_get_group", new { groupId = c })).GetProperty("myRole").GetString());
            var forbidden = new (string Tool, object Args)[]
            {
                ("balance_get_group_history", new { groupId = c }),
                ("balance_update_group", new { groupId = c, name = "Renombrado", timeZone = "America/Costa_Rica", version = 0 }),
                ("balance_change_group_currency", new { groupId = c, currencyCode = "EUR" }),
                ("balance_close_group", new { groupId = c }),
                ("balance_reopen_group", new { groupId = c }),
                ("balance_delete_group", new { groupId = c }),
                ("balance_add_participant", new { groupId = c, displayName = "Beto" }),
                ("balance_link_participant", new { groupId = c, participantId = ashley, intoParticipantId = memberPerson }),
                ("balance_set_participant_role", new { groupId = c, participantId = memberPerson, role = "admin" }),
                ("balance_remove_participant", new { groupId = c, participantId = ashley }),
                ("balance_add_expense", new { groupId = c, payerId = ownerPerson, description = "A nombre de otra persona", amount = "9.00", date = "2026-12-03" }),
                ("balance_update_expense", new { groupId = c, expenseId = e1Id, description = "Ajeno", amount = "1.00", date = "2026-12-03", version = e1.GetProperty("version").GetUInt32() }),
                ("balance_update_expense", new { groupId = c, expenseId = e2Id, payerId = ownerPerson, description = "Cambiar pagador", amount = "20.00", date = "2026-12-03", version = e2.GetProperty("version").GetUInt32() }),
                ("balance_delete_expense", new { groupId = c, expenseId = e1Id }),
                ("balance_save_expense_sheet", new { groupId = c, deletedIds = new[] { e1Id } }),
                ("balance_save_expense_sheet", new { groupId = c, rows = new object[] { new { id = e1Id, payerId = ownerPerson, description = "Cambiado", amount = "1.00", date = "2026-12-03", version = e1.GetProperty("version").GetUInt32() } } }),
            };
            foreach (var (tool, args) in forbidden)
            {
                var error = await Fail(memberAgent, tool, args, "balance.forbidden");
                Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
            }

            // Lo suyo sí, y la hoja de un miembro solo trae lo que pagó (la de quien administra, todo).
            var memberSheet = await Ok(memberAgent, "balance_get_expense_sheet", new { groupId = c });
            Assert.Equal([e2Id], memberSheet.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("id").GetString()));
            Assert.False(memberSheet.GetProperty("canChoosePayer").GetBoolean());
            var ownerSheet = await Ok(ownerAgent, "balance_get_expense_sheet", new { groupId = c });
            Assert.Equal(2, ownerSheet.GetProperty("rows").GetArrayLength());
            Assert.True(ownerSheet.GetProperty("canChoosePayer").GetBoolean());
            var memberList = (await Ok(memberAgent, "balance_list_expenses", new { groupId = c })).GetProperty("items").EnumerateArray().ToList();
            Assert.Equal(2, memberList.Count);
            Assert.False(memberList.Single(x => x.GetProperty("id").GetString() == e1Id).GetProperty("canEdit").GetBoolean());
            Assert.True(memberList.Single(x => x.GetProperty("id").GetString() == e2Id).GetProperty("canEdit").GetBoolean());
            await Ok(memberAgent, "balance_update_expense", new { groupId = c, expenseId = e2Id, description = "Gasto propio corregido", amount = "21.00", date = "2026-12-03", version = e2.GetProperty("version").GetUInt32() });

            // Cada agente es la persona que lo autorizó: lo ajeno sigue intacto.
            var ownerView = (await Ok(ownerAgent, "balance_list_expenses", new { groupId = c })).GetProperty("items").EnumerateArray().ToList();
            Assert.Equal("Gasto de la administración", ownerView.Single(x => x.GetProperty("id").GetString() == e1Id).GetProperty("description").GetString());
            Assert.Equal("21.00", ownerView.Single(x => x.GetProperty("id").GetString() == e2Id).GetProperty("amount").GetString());
            Assert.Equal("Grupo C", (await Ok(ownerAgent, "balance_get_group", new { groupId = c })).GetProperty("name").GetString()![..7]);
        }
        finally
        {
            await DeactivateAsync(member, outsider);
        }
    }

    // ───────────── Catálogos y ciclo de vida del grupo ─────────────

    [RequiresPostgresFact]
    public async Task Catalogs_and_the_group_lifecycle_go_through_the_real_handlers()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var agent = (await ConnectAsync(owner, All)).Token;

        // Catálogos: los mismos que sirve la web.
        var currencies = await Ok(agent, "balance_list_currencies");
        Assert.Equal(40, currencies.GetArrayLength());
        Assert.Equal(2, currencies.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "USD").GetProperty("decimals").GetInt32());
        Assert.Equal(0, currencies.EnumerateArray().Single(x => x.GetProperty("code").GetString() == "JPY").GetProperty("decimals").GetInt32());
        Assert.Equal(Canonical(await WebJsonAsync(owner, "/api/balance/currencies")), Canonical(currencies));
        var categories = await Ok(agent, "balance_list_categories");
        Assert.Contains(categories.EnumerateArray(), x => x.GetProperty("code").GetString() == "otros");
        Assert.Equal(Canonical(await WebJsonAsync(owner, "/api/balance/categories")), Canonical(categories));

        // Entradas inválidas: mismo código y mismos campos que la API web.
        await AssertSameAsWebAsync(
            owner, HttpMethod.Post, "/api/balance/groups", new { name = "   ", currencyCode = "XXX", timeZone = "Marte/Olimpo", startDate = "2026-99-99" },
            agent, "balance_create_group", new { name = "   ", currencyCode = "XXX", timeZone = "Marte/Olimpo", startDate = "2026-99-99" });
        await AssertSameAsWebAsync(
            owner, HttpMethod.Post, "/api/balance/groups", new { name = "Con moneda mala", currencyCode = "usdollar" },
            agent, "balance_create_group", new { name = "Con moneda mala", currencyCode = "usdollar" });

        var group = Id(await Ok(agent, "balance_create_group", new { name = Unique("Ciclo"), currencyCode = "USD", description = "Viaje", startDate = "2026-12-01" }));
        var detail = await Ok(agent, "balance_get_group", new { groupId = group });
        Assert.Equal("admin", detail.GetProperty("myRole").GetString());
        Assert.Equal("USD", detail.GetProperty("currencyCode").GetString());
        Assert.Equal("America/Costa_Rica", detail.GetProperty("timeZone").GetString());
        Assert.Equal(1, detail.GetProperty("participantCount").GetInt32());
        var people = await Ok(agent, "balance_list_participants", new { groupId = group });
        Assert.Equal(Canonical(await WebJsonAsync(owner, $"/api/balance/groups/{group}/participants")), Canonical(people));
        Assert.NotEqual("Persona sin nombre", people[0].GetProperty("displayName").GetString()); // el nombre sale de la cuenta que autorizó
        Assert.Equal((await WebJsonAsync(owner, $"/api/balance/groups/{group}")).GetProperty("version").GetUInt32(), detail.GetProperty("version").GetUInt32());

        // Editar con versión: la vieja da conflicto y una zona inválida se rechaza como en la web.
        var version = detail.GetProperty("version").GetUInt32();
        var renamed = await Ok(agent, "balance_update_group", new { groupId = group, name = Unique("Ciclo 2"), timeZone = "America/Costa_Rica", version, description = "Viaje a la playa" });
        Assert.NotEqual(version, renamed.GetProperty("version").GetUInt32());
        Assert.Equal("Viaje a la playa", renamed.GetProperty("description").GetString());
        await Fail(agent, "balance_update_group", new { groupId = group, name = "Con versión vieja", timeZone = "America/Costa_Rica", version }, "platform.concurrency_conflict");
        await AssertSameAsWebAsync(
            owner, HttpMethod.Patch, $"/api/balance/groups/{group}", new { name = "Zona mala", timeZone = "Marte/Olimpo", version = renamed.GetProperty("version").GetUInt32() },
            agent, "balance_update_group", new { groupId = group, name = "Zona mala", timeZone = "Marte/Olimpo", version = renamed.GetProperty("version").GetUInt32() });

        // Moneda: sin conversión, y se rechaza si hay montos con más decimales de los que admite la nueva.
        await Ok(agent, "balance_add_expense", new { groupId = group, description = "Cena con centavos", amount = "10.55", date = "2026-12-03" });
        var incompatible = await Fail(agent, "balance_change_group_currency", new { groupId = group, currencyCode = "JPY" }, "balance.group.currency_decimals_incompatible");
        Assert.Contains("JPY", incompatible.GetProperty("message").GetString(), StringComparison.Ordinal);
        await AssertSameAsWebAsync(
            owner, HttpMethod.Put, $"/api/balance/groups/{group}/currency", new { currencyCode = "XXX" },
            agent, "balance_change_group_currency", new { groupId = group, currencyCode = "XXX" });
        var euro = await Ok(agent, "balance_change_group_currency", new { groupId = group, currencyCode = "eur" });
        Assert.Equal("EUR", euro.GetProperty("currencyCode").GetString());
        Assert.Equal("10.55", euro.GetProperty("total").GetString());

        // Cerrar bloquea escrituras (409) hasta reabrir.
        var closed = await Ok(agent, "balance_close_group", new { groupId = group });
        Assert.True(closed.GetProperty("isClosed").GetBoolean());
        await Fail(agent, "balance_close_group", new { groupId = group }, "balance.group.already_closed");
        await Fail(agent, "balance_add_expense", new { groupId = group, description = "En grupo cerrado", amount = "1.00", date = "2026-12-03" }, "balance.group.closed");
        await Fail(agent, "balance_change_group_currency", new { groupId = group, currencyCode = "USD" }, "balance.group.closed");
        Assert.True((await Ok(agent, "balance_get_balances", new { groupId = group })).GetProperty("rows").GetArrayLength() == 1); // leer sigue permitido
        Assert.False((await Ok(agent, "balance_reopen_group", new { groupId = group })).GetProperty("isClosed").GetBoolean());
        await Fail(agent, "balance_reopen_group", new { groupId = group }, "balance.group.not_closed");

        // Historial de la administración.
        var history = await Ok(agent, "balance_get_group_history", new { groupId = group, pageSize = 100 });
        var kinds = history.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("kind").GetString()).ToList();
        Assert.All(
            ["group.created", "group.updated", "expense.created", "group.currency_changed", "group.closed", "group.reopened"],
            kind => Assert.Contains(kind, kinds));
        Assert.Equal((await WebJsonAsync(owner, $"/api/balance/groups/{group}/history?pageSize=100")).GetProperty("total").GetInt32(), history.GetProperty("total").GetInt32());

        // Un grupo con gastos no se borra; sin ellos sí, y deja de existir.
        await Fail(agent, "balance_delete_group", new { groupId = group }, "balance.group.has_expenses");
        var expense = (await Ok(agent, "balance_list_expenses", new { groupId = group })).GetProperty("items")[0];
        await Ok(agent, "balance_delete_expense", new { groupId = group, expenseId = expense.GetProperty("id").GetString(), version = expense.GetProperty("version").GetUInt32() });
        Assert.True((await Ok(agent, "balance_delete_group", new { groupId = group })).GetProperty("ok").GetBoolean());
        await Fail(agent, "balance_get_group", new { groupId = group }, "balance.group.not_found");
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/balance/groups/{group}")).StatusCode);
    }

    // ───────────── Personas, roles, asociar, quitar y salir ─────────────

    [RequiresPostgresFact]
    public async Task People_roles_linking_removal_and_leaving_keep_the_invariants_of_the_web()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var member = await _kit.SessionAsync(MemberEmail, MemberPassword);
        var second = await _kit.SessionAsync(AdminEmail, AdminPassword);
        try
        {
            await ActivateAsync(member, second);
            var agent = (await ConnectAsync(owner, All)).Token;
            var secondAgent = (await ConnectAsync(second, All)).Token;
            var group = Id(await Ok(agent, "balance_create_group", new { name = Unique("Personas"), currencyCode = "USD", startDate = "2026-12-01" }));
            var ownerPerson = await MeAsync(agent, group);

            // Persona sin cuenta: nombre único sin distinguir mayúsculas, nunca administra.
            var ashleyDto = await Ok(agent, "balance_add_participant", new { groupId = group, displayName = "  Ashley  " });
            var ashley = Id(ashleyDto);
            Assert.Equal("Ashley", ashleyDto.GetProperty("displayName").GetString());
            Assert.False(ashleyDto.GetProperty("hasAccount").GetBoolean());
            await AssertSameAsWebAsync(
                owner, HttpMethod.Post, $"/api/balance/groups/{group}/participants", new { displayName = "ASHLEY" },
                agent, "balance_add_participant", new { groupId = group, displayName = "ASHLEY" });
            await AssertSameAsWebAsync(
                owner, HttpMethod.Post, $"/api/balance/groups/{group}/participants", new { displayName = "   " },
                agent, "balance_add_participant", new { groupId = group, displayName = "   " });
            await Fail(agent, "balance_set_participant_role", new { groupId = group, participantId = ashley, role = "admin" }, "balance.participant.no_account");
            await AssertSameAsWebAsync(
                owner, HttpMethod.Put, $"/api/balance/groups/{group}/participants/{ashley}/role", new { role = "jefa" },
                agent, "balance_set_participant_role", new { groupId = group, participantId = ashley, role = "jefa" });

            // Con cuenta: entra por invitación (web), se le nombra y quita la administración; la última nunca se pierde.
            await JoinAsync(owner, member, group);
            var memberPerson = (await ParticipantsAsync(agent, group)).Single(p => p.GetProperty("displayName").GetString() != "Ashley" && !p.GetProperty("isMe").GetBoolean()).GetProperty("id").GetString()!;
            Assert.Equal("admin", (await Ok(agent, "balance_set_participant_role", new { groupId = group, participantId = memberPerson, role = "admin" })).GetProperty("role").GetString());
            Assert.Equal("member", (await Ok(agent, "balance_set_participant_role", new { groupId = group, participantId = memberPerson, role = "member" })).GetProperty("role").GetString());
            await Fail(agent, "balance_set_participant_role", new { groupId = group, participantId = ownerPerson, role = "member" }, "balance.group.last_admin");
            await Fail(agent, "balance_leave_group", new { groupId = group }, "balance.group.last_admin");
            await Fail(agent, "balance_remove_participant", new { groupId = group, participantId = Guid.NewGuid() }, "balance.participant.not_found");

            // Quien pagó no se quita; asociar mueve los gastos y deja los saldos en cero.
            await Ok(agent, "balance_add_expense", new { groupId = group, payerId = ashley, description = "Taxi de Ashley", amount = "30.00", date = "2026-12-03" });
            await Fail(agent, "balance_remove_participant", new { groupId = group, participantId = ashley }, "balance.participant.has_expenses");
            await Fail(agent, "balance_link_participant", new { groupId = group, participantId = ownerPerson, intoParticipantId = memberPerson }, "balance.participant.has_account");
            await Fail(agent, "balance_link_participant", new { groupId = group, participantId = ashley, intoParticipantId = ashley }, "balance.participant.link_target_needs_account");
            await Fail(agent, "balance_link_participant", new { groupId = group, participantId = ashley, intoParticipantId = Guid.NewGuid() }, "balance.participant.not_found");
            var linked = await Ok(agent, "balance_link_participant", new { groupId = group, participantId = ashley, intoParticipantId = memberPerson });
            Assert.Equal(memberPerson, Id(linked));
            Assert.Equal(1, linked.GetProperty("expenseCount").GetInt32());
            Assert.Equal(2, (await ParticipantsAsync(agent, group)).Count);
            var expense = (await Ok(agent, "balance_list_expenses", new { groupId = group })).GetProperty("items")[0];
            Assert.Equal(memberPerson, expense.GetProperty("payerId").GetString());
            var balances = await Ok(agent, "balance_get_balances", new { groupId = group });
            Assert.Equal("30.00", balances.GetProperty("total").GetString());
            Assert.Equal(0m, balances.GetProperty("rows").EnumerateArray().Sum(r => decimal.Parse(r.GetProperty("balance").GetString()!, System.Globalization.CultureInfo.InvariantCulture)));

            // Sin gastos se quita; la persona con cuenta sin gastos sale sola y pierde el acceso.
            var beto = Id(await Ok(agent, "balance_add_participant", new { groupId = group, displayName = "Beto" }));
            Assert.True((await Ok(agent, "balance_remove_participant", new { groupId = group, participantId = beto })).GetProperty("ok").GetBoolean());
            await Fail(agent, "balance_remove_participant", new { groupId = group, participantId = beto }, "balance.participant.not_found");
            await JoinAsync(owner, second, group);
            Assert.Equal(3, (await ParticipantsAsync(agent, group)).Count);
            Assert.True((await Ok(secondAgent, "balance_leave_group", new { groupId = group })).GetProperty("ok").GetBoolean());
            await Fail(secondAgent, "balance_get_group", new { groupId = group }, "balance.group.not_found");
            Assert.Equal(2, (await ParticipantsAsync(agent, group)).Count);
        }
        finally
        {
            await DeactivateAsync(member, second);
        }
    }

    // ───────────── Gastos: validación, filtros y concurrencia ─────────────

    [RequiresPostgresFact]
    public async Task Expenses_reject_bad_amounts_dates_and_categories_exactly_like_the_web_and_respect_versions()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var agent = (await ConnectAsync(owner, All)).Token;
        var group = Id(await Ok(agent, "balance_create_group", new { name = Unique("Gastos"), currencyCode = "USD", startDate = "2026-12-01" }));
        var ashley = Id(await Ok(agent, "balance_add_participant", new { groupId = group, displayName = "Ashley" }));
        var me = await MeAsync(agent, group);
        var path = $"/api/balance/groups/{group}/expenses";

        var cases = new (string Description, string? Category, string Amount, string Date)[]
        {
            ("Cena grupal", null, "abc", "2026-12-03"),
            ("Cena grupal", null, "0", "2026-12-03"),
            ("Cena grupal", null, "-5.00", "2026-12-03"),
            ("Cena grupal", null, "12.345", "2026-12-03"),
            ("Cena grupal", null, "12,50", "2026-12-03"),
            ("Cena grupal", null, "99999999999999999", "2026-12-03"),
            ("Cena grupal", null, "", "2026-12-03"),
            ("Cena grupal", null, "10.00", "2026-02-30"),
            ("Cena grupal", null, "10.00", "03/12/2026"),
            ("ab", null, "10.00", "2026-12-03"),
            ("Cena grupal", "inexistente", "10.00", "2026-12-03"),
        };
        foreach (var (description, category, amount, date) in cases)
        {
            var webBody = new { payerId = (Guid?)null, description, category, amount, date, version = 0 };
            object args = category is null
                ? new { groupId = group, description, amount, date }
                : new { groupId = group, description, amount, date, category };
            await AssertSameAsWebAsync(owner, HttpMethod.Post, path, webBody, agent, "balance_add_expense", args);
        }

        Assert.Equal(0, (await Ok(agent, "balance_list_expenses", new { groupId = group })).GetProperty("total").GetInt32()); // lo rechazado no se guardó
        await Fail(agent, "balance_add_expense", new { groupId = group, payerId = Guid.NewGuid(), description = "Pagador ajeno", amount = "5.00", date = "2026-12-03" }, "balance.validation_failed");

        // Altas válidas: el monto se normaliza a los decimales de la moneda; la categoría por omisión es «otros».
        var category1 = (await Ok(agent, "balance_list_categories")).EnumerateArray().Select(x => x.GetProperty("code").GetString()!).First(x => x != "otros");
        var first = await Ok(agent, "balance_add_expense", new { groupId = group, description = "Almuerzo de trabajo", amount = "100", date = "2026-12-03", category = category1 });
        Assert.Equal("100.00", first.GetProperty("amount").GetString());
        Assert.Equal(category1, first.GetProperty("category").GetString());
        var second = await Ok(agent, "balance_add_expense", new { groupId = group, payerId = ashley, description = "Entradas al museo", amount = "30.25", date = "2026-12-05" });
        Assert.Equal("otros", second.GetProperty("category").GetString());
        Assert.Equal(ashley, second.GetProperty("payerId").GetString());
        await Ok(agent, "balance_add_expense", new { groupId = group, payerId = me, description = "Café de la mañana", amount = "4.75", date = "2026-12-07" });

        // Filtros y paginación; un filtro inválido se rechaza como en la web.
        async Task<JsonElement> List(object args) => await Ok(agent, "balance_list_expenses", args);
        Assert.Equal(3, (await List(new { groupId = group })).GetProperty("total").GetInt32());
        Assert.Equal("135.00", (await List(new { groupId = group })).GetProperty("totalAmount").GetString());
        Assert.Equal(1, (await List(new { groupId = group, q = "museo" })).GetProperty("total").GetInt32());
        Assert.Equal(1, (await List(new { groupId = group, q = "ashley" })).GetProperty("total").GetInt32()); // también por nombre de quien pagó
        Assert.Equal(1, (await List(new { groupId = group, payerId = ashley })).GetProperty("total").GetInt32());
        Assert.Equal(1, (await List(new { groupId = group, category = category1 })).GetProperty("total").GetInt32());
        Assert.Equal(2, (await List(new { groupId = group, from = "2026-12-05", to = "2026-12-31" })).GetProperty("total").GetInt32());
        Assert.Equal("100.00", (await List(new { groupId = group, order = "amount_desc" })).GetProperty("items")[0].GetProperty("amount").GetString());
        Assert.Equal("4.75", (await List(new { groupId = group, order = "amount_asc" })).GetProperty("items")[0].GetProperty("amount").GetString());
        var paged = await List(new { groupId = group, page = 2, pageSize = 2 });
        Assert.Equal(1, paged.GetProperty("items").GetArrayLength());
        Assert.Equal(3, paged.GetProperty("total").GetInt32());
        await AssertSameAsWebAsync(owner, HttpMethod.Get, path + "?from=ayer", null, agent, "balance_list_expenses", new { groupId = group, from = "ayer" });

        // Editar exige la versión vigente; el conflicto no cambia nada.
        var id = Id(first);
        var version = first.GetProperty("version").GetUInt32();
        var edited = await Ok(agent, "balance_update_expense", new { groupId = group, expenseId = id, description = "Almuerzo corregido", amount = "110.00", date = "2026-12-03", version });
        Assert.Equal("110.00", edited.GetProperty("amount").GetString());
        Assert.Equal(category1, edited.GetProperty("category").GetString()); // sin category, se conserva
        Assert.Equal(me, edited.GetProperty("payerId").GetString());
        await Fail(agent, "balance_update_expense", new { groupId = group, expenseId = id, description = "Con versión vieja", amount = "1.00", date = "2026-12-03", version }, "platform.concurrency_conflict");
        await AssertSameAsWebAsync(
            owner, HttpMethod.Put, $"{path}/{id}", new { payerId = (Guid?)null, description = "Monto malo", category = (string?)null, amount = "1.234", date = "2026-12-03", version = edited.GetProperty("version").GetUInt32() },
            agent, "balance_update_expense", new { groupId = group, expenseId = id, description = "Monto malo", amount = "1.234", date = "2026-12-03", version = edited.GetProperty("version").GetUInt32() });
        var moved = await Ok(agent, "balance_update_expense", new { groupId = group, expenseId = id, payerId = ashley, description = "Almuerzo corregido", amount = "110.00", date = "2026-12-03", version = edited.GetProperty("version").GetUInt32() });
        Assert.Equal(ashley, moved.GetProperty("payerId").GetString());
        Assert.Equal("110.00", (await Ok(agent, "balance_list_expenses", new { groupId = group, q = "corregido" })).GetProperty("items")[0].GetProperty("amount").GetString());

        // Eliminar: con una versión vieja no; con la vigente sí, y el recálculo es inmediato.
        await Fail(agent, "balance_delete_expense", new { groupId = group, expenseId = id, version }, "platform.concurrency_conflict");
        Assert.True((await Ok(agent, "balance_delete_expense", new { groupId = group, expenseId = id, version = moved.GetProperty("version").GetUInt32() })).GetProperty("ok").GetBoolean());
        await Fail(agent, "balance_delete_expense", new { groupId = group, expenseId = id }, "balance.expense.not_found");
        await Fail(agent, "balance_update_expense", new { groupId = group, expenseId = id, description = "Ya no existe", amount = "1.00", date = "2026-12-03", version = 0 }, "balance.expense.not_found");
        Assert.Equal("35.00", (await Ok(agent, "balance_get_balances", new { groupId = group })).GetProperty("total").GetString());
    }

    // ───────────── Hoja en bloque, saldos y liquidación ─────────────

    [RequiresPostgresFact]
    public async Task The_expense_sheet_is_atomic_and_balances_and_settlement_match_the_web()
    {
        var owner = await _kit.SessionAsync(OwnerEmail, OwnerPassword);
        var agent = (await ConnectAsync(owner, All)).Token;
        var group = Id(await Ok(agent, "balance_create_group", new { name = Unique("Hoja"), currencyCode = "USD", startDate = "2026-12-01" }));
        var ashley = Id(await Ok(agent, "balance_add_participant", new { groupId = group, displayName = "Ashley" }));
        var beto = Id(await Ok(agent, "balance_add_participant", new { groupId = group, displayName = "Beto" }));
        var me = await MeAsync(agent, group);
        object Row(string description, string amount, string payer, string? id = null, uint version = 0) =>
            id is null
                ? new { payerId = payer, description, category = "otros", amount, date = "2026-12-03", version }
                : (object)new { id, payerId = payer, description, category = "otros", amount, date = "2026-12-03", version };

        // Una fila mala impide guardar todas, y el error dice cuál.
        var rejected = await Fail(agent, "balance_save_expense_sheet", new { groupId = group, rows = new[] { Row("Fila válida", "10.00", me), Row("Fila mala", "10.001", me) } }, "balance.validation_failed");
        Assert.True(rejected.GetProperty("fields").TryGetProperty("rows.1.amount", out _));
        Assert.Equal(0, (await Ok(agent, "balance_list_expenses", new { groupId = group })).GetProperty("total").GetInt32());

        // 100,00 entre tres: las unidades sobrantes van por orden de alta (D1).
        var created = await Ok(agent, "balance_save_expense_sheet", new { groupId = group, rows = new[] { Row("Hotel", "100.00", me) } });
        Assert.Equal((1, 0, 0), (created.GetProperty("created").GetInt32(), created.GetProperty("updated").GetInt32(), created.GetProperty("deleted").GetInt32()));
        var golden = (await Ok(agent, "balance_get_balances", new { groupId = group })).GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("participantId").GetString()!, r => r.GetProperty("share").GetString());
        Assert.Equal(("33.34", "33.33", "33.33"), (golden[me], golden[ashley], golden[beto]));

        // Crear, actualizar y eliminar en un solo guardado.
        var hotel = (await Ok(agent, "balance_get_expense_sheet", new { groupId = group })).GetProperty("rows")[0];
        var more = await Ok(agent, "balance_save_expense_sheet", new { groupId = group, rows = new[] { Row("Taxi", "30.00", ashley), Row("Café", "5.50", beto) } });
        Assert.Equal(2, more.GetProperty("created").GetInt32());
        var sheet = (await Ok(agent, "balance_get_expense_sheet", new { groupId = group })).GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(3, sheet.Count);
        var taxi = sheet.Single(r => r.GetProperty("description").GetString() == "Taxi");
        var cafe = sheet.Single(r => r.GetProperty("description").GetString() == "Café");
        var mixed = await Ok(agent, "balance_save_expense_sheet", new
        {
            groupId = group,
            rows = new[] { Row("Taxi", "40.00", ashley, Id(taxi), taxi.GetProperty("version").GetUInt32()), Row("Cena", "20.00", me) },
            deletedIds = new[] { Id(cafe) },
        });
        Assert.Equal((1, 1, 1), (mixed.GetProperty("created").GetInt32(), mixed.GetProperty("updated").GetInt32(), mixed.GetProperty("deleted").GetInt32()));
        Assert.Equal("160.00", (await Ok(agent, "balance_list_expenses", new { groupId = group })).GetProperty("totalAmount").GetString());

        // Versión vieja, filas repetidas y demasiados cambios: se rechazan sin tocar nada.
        await Fail(agent, "balance_save_expense_sheet", new { groupId = group, rows = new[] { Row("Taxi", "99.00", ashley, Id(taxi), taxi.GetProperty("version").GetUInt32()) } }, "platform.concurrency_conflict");
        var repeated = await Fail(agent, "balance_save_expense_sheet", new { groupId = group, rows = new[] { Row("Hotel", "100.00", me, Id(hotel), hotel.GetProperty("version").GetUInt32()) }, deletedIds = new[] { Id(hotel) } }, "balance.validation_failed");
        Assert.True(repeated.GetProperty("fields").TryGetProperty("rows", out _));
        var tooMany = await Fail(agent, "balance_save_expense_sheet", new { groupId = group, deletedIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray() }, "balance.validation_failed");
        Assert.True(tooMany.GetProperty("fields").TryGetProperty("rows", out _));
        await Fail(agent, "balance_save_expense_sheet", new { groupId = group, deletedIds = new[] { Guid.NewGuid() } }, "balance.expense.not_found");
        Assert.Equal("160.00", (await Ok(agent, "balance_list_expenses", new { groupId = group })).GetProperty("totalAmount").GetString());

        // Saldos y liquidación: lo que calcula el servidor, idéntico a lo que sirve la web.
        var balances = await Ok(agent, "balance_get_balances", new { groupId = group });
        Assert.Equal(Canonical(await WebJsonAsync(owner, $"/api/balance/groups/{group}/balances")), Canonical(balances));
        var byPerson = balances.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("participantId").GetString()!);
        Assert.Equal(("120.00", "53.34", "66.66"), (byPerson[me].GetProperty("paid").GetString(), byPerson[me].GetProperty("share").GetString(), byPerson[me].GetProperty("balance").GetString()));
        Assert.Equal("-13.33", byPerson[ashley].GetProperty("balance").GetString());
        Assert.Equal("-53.33", byPerson[beto].GetProperty("balance").GetString());
        var settlement = await Ok(agent, "balance_get_settlement", new { groupId = group });
        Assert.Equal(Canonical(await WebJsonAsync(owner, $"/api/balance/groups/{group}/settlement")), Canonical(settlement));
        Assert.False(settlement.GetProperty("isSettled").GetBoolean());
        var transfers = settlement.GetProperty("transfers").EnumerateArray().ToList();
        Assert.Equal(["13.33", "53.33"], transfers.Select(t => t.GetProperty("amount").GetString()).Order(StringComparer.Ordinal));
        Assert.All(transfers, t => Assert.Equal(me, t.GetProperty("toId").GetString()));

        // Sin gastos no hay nada que liquidar.
        var empty = Id(await Ok(agent, "balance_create_group", new { name = Unique("Vacío"), currencyCode = "CRC" }));
        Assert.True((await Ok(agent, "balance_get_settlement", new { groupId = empty })).GetProperty("isSettled").GetBoolean());
        Assert.Equal("0.00", (await Ok(agent, "balance_get_balances", new { groupId = empty })).GetProperty("total").GetString());
    }

    // ───────────── Ayudas ─────────────

    /// <summary>Aprueba un agente con los niveles dados y devuelve su concesión con el id correcto (la cuenta puede tener otras del módulo).</summary>
    private async Task<AgentsKit.Connected> ConnectAsync(HttpClient session, params string[] scopes)
    {
        var before = await GrantIdsAsync(session);
        var connected = await _kit.ConnectAsync(session, scopes);
        return connected with { GrantId = (await GrantIdsAsync(session)).Except(before).Single() };
    }

    private async Task<HashSet<string>> GrantIdsAsync(HttpClient session) =>
        (await _kit.GetJsonAsync(session, "/api/agents")).GetProperty("grants").EnumerateArray()
            .Where(g => g.GetProperty("module").GetString() == "balance")
            .Select(g => g.GetProperty("id").GetString()!)
            .ToHashSet(StringComparer.Ordinal);

    private async Task<JsonElement> Ok(string token, string tool, object? arguments = null)
    {
        var outcome = await _kit.CallAsync(token, tool, arguments);
        Assert.False(outcome.IsError, $"{tool}: {outcome.Text}");
        return JsonDocument.Parse(outcome.Text).RootElement.Clone();
    }

    /// <summary>La herramienta debe fallar con ese código; devuelve el <c>error</c> (code, message y, si hay, fields).</summary>
    private async Task<JsonElement> Fail(string token, string tool, object? arguments, string code)
    {
        var outcome = await _kit.CallAsync(token, tool, arguments);
        Assert.True(outcome.IsError, $"{tool} debía fallar con {code}: {outcome.Text}");
        var error = JsonDocument.Parse(outcome.Text).RootElement.GetProperty("error").Clone();
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.DoesNotContain("   at ", outcome.Text, StringComparison.Ordinal); // sin pila ni SQL
        Assert.DoesNotContain("Npgsql", outcome.Text, StringComparison.Ordinal);
        return error;
    }

    /// <summary>La misma entrada inválida da la API web (400, problem+json) y la herramienta: mismo código y mismos campos con los mismos mensajes.</summary>
    private async Task AssertSameAsWebAsync(HttpClient web, HttpMethod method, string path, object? body, string token, string tool, object arguments)
    {
        using var response = await QaSupport.SendAsync(web, method, path, body);
        var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
        var error = await Fail(token, tool, arguments, problem.GetProperty("code").GetString()!);
        Assert.Equal(
            problem.TryGetProperty("errors", out var webErrors) ? Fields(webErrors) : string.Empty,
            error.TryGetProperty("fields", out var toolFields) ? Fields(toolFields) : string.Empty);
    }

    private static string Fields(JsonElement element) => string.Join(
        '|', element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name + "=" + string.Join(';', p.Value.EnumerateArray().Select(v => v.GetString()))));

    private static async Task<JsonElement> WebJsonAsync(HttpClient web, string path)
    {
        using var response = await web.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<List<JsonElement>> ParticipantsAsync(string token, string group) =>
        (await Ok(token, "balance_list_participants", new { groupId = group })).EnumerateArray().ToList();

    /// <summary>El id de la persona del grupo que representa este agente.</summary>
    private async Task<string> MeAsync(string token, string group) =>
        (await ParticipantsAsync(token, group)).Single(p => p.GetProperty("isMe").GetBoolean()).GetProperty("id").GetString()!;

    /// <summary>Texto JSON canónico (mismo escape de caracteres): la herramienta y la web pueden escribir «ó» distinto y significar lo mismo.</summary>
    private static string Canonical(JsonElement element) => JsonSerializer.Serialize(element);

    private static string Id(JsonElement element) => element.GetProperty("id").GetString()!;

    private static string Unique(string prefix) => $"{prefix} {Guid.NewGuid().ToString("N")[..8]}";

    private static string[] RequiredOf(List<JsonElement> tools, string name)
    {
        var schema = tools.Single(t => t.GetProperty("name").GetString() == name).GetProperty("inputSchema");
        return schema.TryGetProperty("required", out var required) ? [.. required.EnumerateArray().Select(x => x.GetString()!)] : [];
    }

    /// <summary>La persona entra con el enlace y el código que solo ve quien administra (la API web; los agentes no tienen esa herramienta).</summary>
    private static async Task JoinAsync(HttpClient admin, HttpClient joiner, string group)
    {
        var credential = await WebJsonAsync(admin, $"/api/balance/groups/{group}/invitation");
        using var joined = await QaSupport.SendAsync(joiner, HttpMethod.Post, "/api/balance/join", new
        {
            token = credential.GetProperty("token").GetString(),
            code = credential.GetProperty("code").GetString(),
        });
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
    }

    private static async Task ActivateAsync(params HttpClient[] sessions)
    {
        foreach (var session in sessions)
        {
            Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(session, HttpMethod.Put, "/api/auth/apps/balance"));
        }
    }

    private static async Task DeactivateAsync(params HttpClient[] sessions)
    {
        foreach (var session in sessions)
        {
            await QaSupport.StatusOfAsync(session, HttpMethod.Delete, "/api/auth/apps/balance");
        }
    }

    /// <summary>Niega (o deja de negar) un permiso a una cuenta con una excepción individual, como lo hace la administración de accesos.</summary>
    private async Task SetDenyAsync(string email, string permissionCode, bool deny)
    {
        await using var scope = _kit.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var userId = await db.Users.Where(x => x.Email == email).Select(x => x.Id).SingleAsync();
        var permissionId = await db.Permissions.Where(x => x.Code == permissionCode).Select(x => x.Id).SingleAsync();
        db.UserPermissionOverrides.RemoveRange(await db.UserPermissionOverrides.Where(x => x.UserId == userId && x.PermissionId == permissionId).ToListAsync());
        if (deny)
        {
            db.UserPermissionOverrides.Add(new UserPermissionOverride { UserId = userId, PermissionId = permissionId, Effect = PermissionEffect.Deny });
        }

        await db.SaveChangesAsync();
    }
}
