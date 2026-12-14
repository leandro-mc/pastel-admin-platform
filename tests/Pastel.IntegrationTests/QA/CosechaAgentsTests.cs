using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Agents;
using Pastel.Modules.Identity.Persistence;
using Xunit;
using static Pastel.IntegrationTests.QA.CosechaQa;
using static Pastel.IntegrationTests.QA.QaSupport;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Servidor MCP de Cosecha (<c>/mcp/cosecha</c>) por HTTP contra PostgreSQL: herramientas visibles por nivel, permiso exacto por
/// herramienta (vivo, no el de la aprobación), aislamiento del comprador, una llamada representativa de cada área con los mismos
/// códigos de error que la API web, el segundo permiso de las rutas que la web protege con dos, y la revocación inmediata.
/// El flujo del servidor (OAuth, PKCE, rotación) lo prueban <see cref="AgentsMcpTests"/> y <see cref="AgentsKitTests"/>.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class CosechaAgentsTests : IClassFixture<IdentityApiFactory>, IDisposable
{
    private static readonly string[] AllLevels = ["read", "write", "delete"];

    private readonly AgentsKit _kit;

    public CosechaAgentsTests(IdentityApiFactory factory) => _kit = new AgentsKit(factory, "cosecha");

    public void Dispose() => _kit.Dispose();

    // ───────────────────────────── (a) Herramientas por nivel ─────────────────────────────

    [RequiresPostgresFact]
    public async Task Visible_tools_follow_the_granted_levels_exactly()
    {
        var read = await ConnectAsync(await PersonAsync(AllPermissions), "read");
        var withoutDelete = await ConnectAsync(await PersonAsync(AllPermissions), "read", "write");
        var everything = await ConnectAsync(await PersonAsync(AllPermissions), AllLevels);

        var readNames = await _kit.ToolNamesAsync(read.Token);
        Assert.Equal(ToolsOf(AgentScope.Read), readNames.Order());
        Assert.Contains("cosecha_list_products", readNames);
        Assert.Contains("cosecha_list_my_orders", readNames);
        Assert.DoesNotContain(readNames, name => ToolsOf(AgentScope.Write).Contains(name) || ToolsOf(AgentScope.Delete).Contains(name));

        // Sin «eliminar» no hay ninguna herramienta de eliminar, anular, cancelar ni olvidar, ni se pueden llamar por su nombre.
        var withoutDeleteNames = await _kit.ToolNamesAsync(withoutDelete.Token);
        Assert.Equal(ToolsOf(AgentScope.Read).Concat(ToolsOf(AgentScope.Write)).Order(), withoutDeleteNames.Order());
        Assert.Contains("cosecha_create_product", withoutDeleteNames);
        Assert.DoesNotContain(withoutDeleteNames, name => ToolsOf(AgentScope.Delete).Contains(name));
        foreach (var hidden in new[] { "cosecha_cancel_order", "cosecha_delete_shipment", "cosecha_void_payment", "cosecha_forget_lead_contact", "cosecha_publish_payment_policy" })
        {
            var reply = await _kit.McpAsync(withoutDelete.Token, "tools/call", new { name = hidden, arguments = new { } });
            Assert.True(AgentsKit.IsFailure(reply), $"{hidden} no debería poder llamarse sin el nivel «eliminar».");
        }

        var all = await _kit.ToolNamesAsync(everything.Token);
        Assert.Equal(ToolsOf(AgentScope.Read).Concat(ToolsOf(AgentScope.Write)).Concat(ToolsOf(AgentScope.Delete)).Order(), all.Order());
        Assert.All(all, name => Assert.StartsWith("cosecha_", name, StringComparison.Ordinal));
        Assert.Equal(all.Length, all.Distinct().Count());
    }

    [RequiresPostgresFact]
    public async Task A_person_can_only_grant_levels_their_account_can_use_and_needs_access_to_connect()
    {
        var reader = await PersonAsync("cosecha.access", "cosecha.market.read");
        using (var tooWide = await _kit.TryApproveAsync(reader.Session, ["read", "write"]))
        {
            Assert.True(tooWide.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError, $"Se aprobó un nivel sin permiso: {tooWide.StatusCode}");
        }

        using (var tooWideDelete = await _kit.TryApproveAsync(reader.Session, ["read", "delete"]))
        {
            Assert.True(tooWideDelete.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError);
        }

        var granted = await ConnectAsync(reader, "read");
        Assert.Contains("cosecha_list_leads", await _kit.ToolNamesAsync(granted.Token));

        // Un permiso funcional sin el acceso a la aplicación no basta para conectar un agente.
        var noAccess = await PersonAsync("cosecha.orders.read");
        using var refused = await _kit.TryApproveAsync(noAccess.Session, ["read"]);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    // ───────────────────────────── (b) Permisos finos y en vivo ─────────────────────────────

    [RequiresPostgresFact]
    public async Task Each_tool_needs_its_own_permission_and_losing_it_denies_it_at_once()
    {
        using var manager = await SignedInAsync(ManagerPermissions);
        var seed = await SeedAsync(manager, Guid.NewGuid(), Guid.NewGuid());
        var order = await GetJsonAsync(manager, $"/api/cosecha/orders/{seed.OrderAId}");
        var buyerId = order.GetProperty("summary").GetProperty("buyerId").GetGuid();
        var productId = order.GetProperty("lines")[0].GetProperty("productId").GetGuid();

        // Solo «gestionar pedidos»: el nivel «crear y editar» lo concede, pero cada herramienta exige SU permiso.
        var person = await PersonAsync("cosecha.access", "cosecha.orders.manage");
        var agent = await ConnectAsync(person, AllLevels);
        object NewOrder() => new { request = new { buyerId, seasonId = seed.SeasonId, requiredOn = "2026-11-25", confirm = false, lines = new[] { new { productId, kilograms = 40m, pricePerKg = 900m } }, version = 0 } };

        var created = await OkAsync(agent, "cosecha_create_order", NewOrder());
        var orderId = created.GetProperty("summary").GetProperty("id").GetGuid();

        // Otras áreas: negadas aunque el nivel sea el mismo. Y la lectura de pedidos pide «ver pedidos», que esta cuenta no tiene.
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_create_product", new { request = new { name = "No debería crearse" } })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_register_payment", new { request = new { producerId = seed.ProducerId, paidOn = "2026-11-01", amountCrc = 1000m, method = "Cash" } })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_void_payment", new { paymentId = Guid.NewGuid(), request = new { reason = "No aplica", version = 0 } })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_delete_shipment", new { shipmentId = Guid.NewGuid(), version = 0 })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_create_lead", new { request = new { organization = "No debería crearse", type = "Fruteria", version = 0 } })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_list_orders")));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_list_producer_balances")));

        // Su permiso sí sirve en el nivel «eliminar»: cancelar exige «gestionar pedidos» y nada más.
        Assert.False((await _kit.CallAsync(agent.Token, "cosecha_cancel_order", new { orderId, request = new { reason = "Prueba", version = created.GetProperty("summary").GetProperty("version").GetUInt32() } })).IsError);

        // Se le quita el permiso DESPUÉS de aprobar: la siguiente llamada ya se niega, sin esperar ni renovar el token.
        await RemovePermissionAsync(person.Id, "cosecha.orders.manage");
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_create_order", NewOrder())));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_cancel_order", new { orderId, request = new { reason = "Otra", version = 0 } })));
    }

    // ───────────────────────────── (c) Aislamiento de datos propios ─────────────────────────────

    [RequiresPostgresFact]
    public async Task A_buyer_agent_sees_only_the_orders_of_its_own_buyers()
    {
        var accountA = await CreateAccountAsync(_kit.Factory.Services, BuyerPermissions);
        var accountB = await CreateAccountAsync(_kit.Factory.Services, BuyerPermissions);
        using var manager = await SignedInAsync(ManagerPermissions);
        var seed = await SeedAsync(manager, accountA.Id, accountB.Id);

        var buyerA = await _kit.SessionAsync(accountA.Email, accountA.Password);
        var agent = await _kit.ConnectAsync(buyerA, "read");

        var list = await OkAsync(agent, "cosecha_list_my_orders");
        var ids = list.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(seed.OrderAId, ids);
        Assert.DoesNotContain(seed.OrderBId, ids);

        var own = await _kit.CallAsync(agent.Token, "cosecha_get_my_order", new { orderId = seed.OrderAId });
        Assert.False(own.IsError, own.Text);
        foreach (var hidden in new[] { "producer", "margin", "settlement", "payment" })
        {
            Assert.DoesNotContain(hidden, own.Text, StringComparison.OrdinalIgnoreCase);
        }

        // El pedido del otro comprador responde igual que si no existiera, con el mismo código que la API web.
        var foreign = await FailAsync(agent, "cosecha_get_my_order", new { orderId = seed.OrderBId });
        using var web = await SendAsync(buyerA, HttpMethod.Get, $"/api/cosecha/my/orders/{seed.OrderBId}");
        Assert.Equal(HttpStatusCode.NotFound, web.StatusCode);
        Assert.Equal((await AssertProblemAsync(web, HttpStatusCode.NotFound)).GetProperty("code").GetString(), Code(foreign));

        // Ni los pedidos de todos, ni productores, ni pagos, ni envíos: el agente de un comprador nunca supera a su persona.
        foreach (var tool in new[] { "cosecha_list_orders", "cosecha_list_producers", "cosecha_list_producer_balances", "cosecha_list_shipments", "cosecha_get_today", "cosecha_get_report" })
        {
            Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, tool, tool == "cosecha_get_report" ? new { kind = "season" } : null)));
        }
    }

    // ───────────────────────────── (d) Una llamada representativa por área ─────────────────────────────

    [RequiresPostgresFact]
    public async Task Operation_tools_run_the_same_handlers_and_rules_as_the_web_api()
    {
        var person = await PersonAsync(AllPermissions);
        var web = person.Session;
        var agent = await ConnectAsync(person, AllLevels);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        // Catálogo: crear, el mismo rechazo que la web por datos inválidos y por duplicado (409 con campo y mensaje).
        var product = await OkAsync(agent, "cosecha_create_product", new { request = new { name = $"Piña {suffix}" } });
        var productId = product.GetProperty("id").GetGuid();
        var invalidProduct = await FailAsync(agent, "cosecha_create_product", new { request = new { name = "" } });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/products", new { name = "" })), Code(invalidProduct));
        var duplicateProduct = await FailAsync(agent, "cosecha_create_product", new { request = new { name = $"Piña {suffix}" } });
        var duplicateWeb = await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/products", new { name = $"Piña {suffix}" });
        Assert.Equal(Code(duplicateWeb), Code(duplicateProduct));
        Assert.Equal(duplicateWeb.GetProperty("detail").GetString(), duplicateProduct.GetProperty("message").GetString());
        Assert.Contains(
            (await OkAsync(agent, "cosecha_list_products")).EnumerateArray(),
            item => item.GetProperty("id").GetGuid() == productId);

        var season = await OkAsync(agent, "cosecha_create_season", new { request = new { name = $"Temporada {suffix}", productId, startsOn = "2026-07-01", endsOn = "2026-12-31", defaultProducerPricePerKg = 650m } });
        var seasonId = season.GetProperty("id").GetGuid();

        // Productores: crear con teléfono, capacidad; teléfono inválido rechazado con el mismo código que la web.
        var producer = await OkAsync(agent, "cosecha_create_producer", new { input = new { name = $"Productor {suffix}", phones = new[] { new { phone = "88881234", isPrimary = true } } } });
        var producerId = producer.GetProperty("id").GetGuid();
        var badPhone = await FailAsync(agent, "cosecha_create_producer", new { input = new { name = $"Otro {suffix}", phones = new[] { new { phone = "123", isPrimary = true } } } });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/producers", new { name = $"Otro {suffix}", phones = new[] { new { phone = "123", isPrimary = true } } })), Code(badPhone));
        await OkAsync(agent, "cosecha_set_producer_capacity", new { producerId, seasonId, request = new { estimatedCapacityKg = 100m } });

        // Compradores: la identidad no viene de un argumento. Un «userId» enviado se ignora, y editar conserva la cuenta vinculada.
        var linked = await CreateAccountAsync(_kit.Factory.Services, BuyerPermissions);
        var smuggled = await OkAsync(agent, "cosecha_create_buyer", new { input = new { name = $"Comprador libre {suffix}", userId = linked.Id, contacts = new[] { new { name = "Ana", phone = "88885678", isPrimary = true } } } });
        Assert.Equal(JsonValueKind.Null, (await GetJsonAsync(web, $"/api/cosecha/buyers/{smuggled.GetProperty("id").GetGuid()}")).GetProperty("userId").ValueKind);

        using var linkedBuyer = await SendAsync(web, HttpMethod.Post, "/api/cosecha/buyers", new { name = $"Comprador vinculado {suffix}", userId = linked.Id, contacts = new[] { new { name = "Luis", phone = "88887777", isPrimary = true } } });
        var buyer = await ReadJsonAsync(linkedBuyer, HttpStatusCode.Created);
        var buyerId = buyer.GetProperty("id").GetGuid();
        var renamed = await OkAsync(agent, "cosecha_update_buyer", new { buyerId, input = new { name = $"Comprador renombrado {suffix}", contacts = new[] { new { name = "Luis", phone = "88887777", isPrimary = true } }, version = buyer.GetProperty("version").GetUInt32() } });
        Assert.Equal(linked.Id, renamed.GetProperty("userId").GetGuid());

        // Pedidos: crear, confirmar; sin líneas se rechaza con el código de la web.
        var order = await OkAsync(agent, "cosecha_create_order", new { request = new { buyerId, seasonId, requiredOn = "2026-11-20", confirm = false, lines = new[] { new { productId, kilograms = 100m, pricePerKg = 900m } }, version = 0 } });
        Assert.Equal("Draft", order.GetProperty("summary").GetProperty("status").GetString());
        var orderId = order.GetProperty("summary").GetProperty("id").GetGuid();
        var noLines = await FailAsync(agent, "cosecha_create_order", new { request = new { buyerId, seasonId, requiredOn = "2026-11-20", confirm = false, lines = Array.Empty<object>(), version = 0 } });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/orders", new { buyerId, seasonId, requiredOn = "2026-11-20", confirm = false, lines = Array.Empty<object>() })), Code(noLines));
        var confirmed = await OkAsync(agent, "cosecha_confirm_order", new { orderId, request = new { version = order.GetProperty("summary").GetProperty("version").GetUInt32() } });
        Assert.Equal("Confirmed", confirmed.GetProperty("summary").GetProperty("status").GetString());
        Assert.Equal(1, (await OkAsync(agent, "cosecha_list_orders", new { seasonId })).GetProperty("items").GetArrayLength());

        // Envíos: planear, sugerir (no guarda), aplicar el reparto, registrar lo recibido; una edición con versión vieja es un 409 claro.
        Assert.Equal(1, (await OkAsync(agent, "cosecha_list_pending_orders", new { seasonId })).GetArrayLength());
        var shipment = await OkAsync(agent, "cosecha_create_shipment", new { request = new { seasonId, shipmentDate = "2026-11-20", bufferPercent = 0, orders = new[] { new { orderId } } } });
        var shipmentId = shipment.GetProperty("summary").GetProperty("id").GetGuid();
        await OkAsync(agent, "cosecha_get_allocation_candidates", new { shipmentId });
        var suggestion = await OkAsync(agent, "cosecha_suggest_allocation", new { shipmentId, request = new { participants = new[] { new { producerId, included = true, availableKg = 100m } } } });
        Assert.Equal(100m, suggestion.GetProperty("allocatedKg").GetDecimal());
        Assert.Empty((await OkAsync(agent, "cosecha_get_shipment", new { shipmentId })).GetProperty("deliveries").EnumerateArray());
        var applied = await OkAsync(agent, "cosecha_apply_allocation", new { shipmentId, request = new { deliveries = new[] { new { producerId, requestedKg = 100m } }, version = shipment.GetProperty("summary").GetProperty("version").GetUInt32() } });
        var delivery = applied.GetProperty("deliveries")[0];
        var deliveryId = delivery.GetProperty("id").GetGuid();
        var deliveryVersion = delivery.GetProperty("version").GetUInt32();
        await OkAsync(agent, "cosecha_record_reception", new { shipmentId, deliveryId, request = new { receivedKg = 100m, rejectedKg = 0m, quality = "Good", version = deliveryVersion } });
        var stale = await FailAsync(agent, "cosecha_record_reception", new { shipmentId, deliveryId, request = new { receivedKg = 90m, rejectedKg = 10m, quality = "Good", version = deliveryVersion } });
        Assert.Equal("platform.concurrency_conflict", Code(stale));
        var shipmentNow = await OkAsync(agent, "cosecha_get_shipment", new { shipmentId });
        var orderLine = shipmentNow.GetProperty("orders")[0];
        await OkAsync(agent, "cosecha_record_order_delivery", new { shipmentId, shipmentOrderId = orderLine.GetProperty("id").GetGuid(), request = new { deliveredKg = 100m, version = orderLine.GetProperty("version").GetUInt32() } });
        Assert.Contains((await OkAsync(agent, "cosecha_list_shipments", new { seasonId })).GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == shipmentId);
        Assert.NotEmpty((await OkAsync(agent, "cosecha_get_today")).GetProperty("shipments").EnumerateArray());

        // Con una recepción registrada el envío no se elimina: el mismo rechazo que la web.
        var notDeletable = await FailAsync(agent, "cosecha_delete_shipment", new { shipmentId, version = shipmentNow.GetProperty("summary").GetProperty("version").GetUInt32() });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Delete, $"/api/cosecha/shipments/{shipmentId}?version={shipmentNow.GetProperty("summary").GetProperty("version").GetUInt32()}")), Code(notDeletable));

        // Pagos: se debe lo recibido; no se paga de más; anular (nivel «eliminar») devuelve el saldo.
        var balance = (await OkAsync(agent, "cosecha_list_producer_balances", new { seasonId })).EnumerateArray().Single(b => b.GetProperty("producerId").GetGuid() == producerId);
        Assert.Equal(65000m, balance.GetProperty("balanceCrc").GetDecimal());
        var overpay = await FailAsync(agent, "cosecha_register_payment", new { request = new { producerId, paidOn = "2026-11-21", amountCrc = 70000m, method = "Sinpe" } });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/settlements/payments", new { producerId, paidOn = "2026-11-21", amountCrc = 70000m, method = "Sinpe" })), Code(overpay));
        var payment = await OkAsync(agent, "cosecha_register_payment", new { request = new { producerId, paidOn = "2026-11-21", amountCrc = 30000m, method = "Sinpe", reference = "SINPE-1" } });
        var statement = await OkAsync(agent, "cosecha_get_producer_statement", new { producerId, seasonId });
        Assert.Equal(35000m, statement.GetProperty("balance").GetProperty("balanceCrc").GetDecimal());
        await OkAsync(agent, "cosecha_void_payment", new { paymentId = payment.GetProperty("id").GetGuid(), request = new { reason = "Error de digitación", version = payment.GetProperty("version").GetUInt32() } });
        Assert.Equal(65000m, (await OkAsync(agent, "cosecha_get_producer_statement", new { producerId, seasonId })).GetProperty("balance").GetProperty("balanceCrc").GetDecimal());

        // Reportes: filas, CSV como archivo incrustado y el mismo rechazo que la web por un reporte desconocido.
        Assert.True((await OkAsync(agent, "cosecha_get_report", new { kind = "producers", seasonId })).GetProperty("rows").GetArrayLength() >= 1);
        var csv = await _kit.CallAsync(agent.Token, "cosecha_export_report_csv", new { kind = "shipments", seasonId });
        Assert.False(csv.IsError, csv.Text);
        Assert.Contains("text/csv", csv.Text, StringComparison.Ordinal);
        var unknownReport = await FailAsync(agent, "cosecha_get_report", new { kind = "no-existe" });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Get, "/api/cosecha/reports/no-existe")), Code(unknownReport));

        // «Eliminar»: un pedido que no está en un envío abierto se cancela con motivo, y no se cancela dos veces.
        var second = await OkAsync(agent, "cosecha_create_order", new { request = new { buyerId, seasonId, requiredOn = "2026-11-27", confirm = true, lines = new[] { new { productId, kilograms = 10m, pricePerKg = 900m } }, version = 0 } });
        var secondId = second.GetProperty("summary").GetProperty("id").GetGuid();
        var secondVersion = second.GetProperty("summary").GetProperty("version").GetUInt32();
        var noReason = await FailAsync(agent, "cosecha_cancel_order", new { orderId = secondId, request = new { reason = "", version = secondVersion } });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, $"/api/cosecha/orders/{secondId}/cancel", new { reason = "", version = secondVersion })), Code(noReason));
        var cancelled = await OkAsync(agent, "cosecha_cancel_order", new { orderId = secondId, request = new { reason = "El comprador desistió", version = secondVersion } });
        Assert.Equal("Cancelled", cancelled.GetProperty("summary").GetProperty("status").GetString());
        Assert.Equal("Cancelled", (await OkAsync(agent, "cosecha_get_order", new { orderId = secondId })).GetProperty("summary").GetProperty("status").GetString());
    }

    [RequiresPostgresFact]
    public async Task Market_tools_cover_the_prospect_flow_and_check_the_second_permission_of_two_permission_routes()
    {
        var commercial = await PersonAsync(CommercialPermissions);
        var web = commercial.Session;
        var agent = await ConnectAsync(commercial, AllLevels);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"compras@frutas-{suffix}.cr";

        // Prospectos: crear con su base legal, buscar, y el mismo rechazo que la web por datos inválidos.
        var lead = await OkAsync(agent, "cosecha_create_lead", new { request = new { organization = $"Frutas {suffix}", type = "Fruteria", country = "CR", language = "es", contacts = new[] { new { name = "Compras", email, emailBasis = "LegitimateInterest", phoneBasis = "None", whatsAppBasis = "None", isPrimary = true } }, version = 0 } });
        var leadId = lead.GetProperty("id").GetGuid();
        var contactId = lead.GetProperty("contacts")[0].GetProperty("id").GetGuid();
        var invalid = await FailAsync(agent, "cosecha_create_lead", new { request = new { organization = "", type = "Fruteria", version = 0 } });
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/market/leads", new { organization = "", type = "Fruteria", version = 0 })), Code(invalid));
        Assert.Contains((await OkAsync(agent, "cosecha_list_leads", new { search = suffix })).GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == leadId);
        var noted = await OkAsync(agent, "cosecha_add_lead_activity", new { leadId, request = new { kind = "Note", text = "Primer contacto por teléfono." } });
        var staleStage = await FailAsync(agent, "cosecha_set_lead_stage", new { leadId, request = new { stage = "Researched", version = lead.GetProperty("version").GetUInt32() + 99 } });
        Assert.Equal("platform.concurrency_conflict", Code(staleStage));
        Assert.Equal("Researched", (await OkAsync(agent, "cosecha_set_lead_stage", new { leadId, request = new { stage = "Researched", version = noted.GetProperty("version").GetUInt32() } })).GetProperty("stage").GetString());

        // Secuencias y cola: el servidor solo prepara los mensajes (con su baja); lo envía la persona.
        var sequence = await OkAsync(agent, "cosecha_create_standard_sequence", new { language = "es" });
        await OkAsync(agent, "cosecha_enroll_lead", new { leadId, request = new { sequenceId = sequence.GetProperty("id").GetGuid(), contactIds = new[] { contactId } } });
        var queued = (await OkAsync(agent, "cosecha_get_outreach_queue")).GetProperty("items").EnumerateArray().Single(item => item.GetProperty("leadId").GetGuid() == leadId);
        Assert.Contains("/cosecha/baja#", queued.GetProperty("footer").GetString(), StringComparison.Ordinal);

        // Remitente: sin correo guardado, la verificación de DNS se rechaza igual que en la web (y no sale a la red).
        var sender = await FailAsync(agent, "cosecha_check_sender_domain");
        Assert.Equal(Code(await WebFailAsync(web, HttpMethod.Post, "/api/cosecha/market/outreach/sender/check")), Code(sender));

        // Importación en seco: no guarda nada y exige la fuente.
        var dry = await OkAsync(agent, "cosecha_import_leads", new { request = new { rows = new[] { new { organization = $"Importada {suffix}", email = $"hola@importada-{suffix}.cr" } }, source = "Directorio de prueba", basis = "LegitimateInterest", dryRun = true, checkMx = false } });
        Assert.True(dry.GetProperty("dryRun").GetBoolean());
        Assert.Empty((await OkAsync(agent, "cosecha_list_leads", new { search = $"Importada {suffix}" })).GetProperty("items").EnumerateArray());

        // Ferias, precios y kit: crear, captar, y el enlace público se regenera (nivel «eliminar»).
        var fair = await OkAsync(agent, "cosecha_create_fair", new { request = new { name = $"Feria {suffix}", city = "San José", country = "CR", startsOn = "2026-12-01", endsOn = "2026-12-02", version = 0 } });
        var captured = await OkAsync(agent, "cosecha_capture_fair_lead", new { fairId = fair.GetProperty("id").GetGuid(), request = new { organization = $"Stand {suffix}", name = "Marta", email = $"marta@stand-{suffix}.cr", country = "CR", consent = false } });
        Assert.Equal($"Feria {suffix}", captured.GetProperty("fairName").GetString());
        var prices = await OkAsync(agent, "cosecha_add_market_price", new { request = new { channel = "Mayorista", currency = "CRC", pricePerKg = 1200m, source = "Visita al mercado" } });
        Assert.NotEmpty(prices.GetProperty("items").EnumerateArray());
        // El enlace público solo existe con el kit publicado: la prueba lo publica en vez de depender de lo que dejó otra clase en la base.
        var current = await OkAsync(agent, "cosecha_get_kit");
        await OkAsync(agent, "cosecha_save_kit", new { request = new { kit = new { published = true, title = new { es = "Kit comercial" }, reliabilityFactor = 0.8m, weeks = 8 }, version = current.GetProperty("version").GetUInt32() } });
        var kit = await OkAsync(agent, "cosecha_get_kit");
        var regenerated = await OkAsync(agent, "cosecha_regenerate_kit_link");
        Assert.NotEqual(kit.GetProperty("url").GetString(), regenerated.GetProperty("url").GetString());
        await OkAsync(agent, "cosecha_delete_fair", new { fairId = fair.GetProperty("id").GetGuid() });

        // Dos permisos en la web, dos en el agente: convertir en comprador pide también «gestionar compradores»; aceptar una cotización, «gestionar pedidos».
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_convert_lead", new { leadId, version = 0 })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_set_quote_status", new { quoteId = Guid.NewGuid(), request = new { status = "Sent", version = 0 } })));
        Assert.Equal("agents.permission.missing", Code(await FailAsync(agent, "cosecha_save_cost_model", new { request = new { version = 0 } })));

        var withBuyers = await PersonAsync([.. CommercialPermissions, "cosecha.buyers.manage"]);
        var buyersAgent = await ConnectAsync(withBuyers, AllLevels);
        var convertible = await OkAsync(buyersAgent, "cosecha_get_lead", new { leadId });
        var converted = await OkAsync(buyersAgent, "cosecha_convert_lead", new { leadId, version = convertible.GetProperty("version").GetUInt32() });
        Assert.Equal("Client", converted.GetProperty("stage").GetString());
        Assert.NotNull(converted.GetProperty("buyerId").GetString());
    }

    // ───────────────────────────── (e) Revocación inmediata ─────────────────────────────

    [RequiresPostgresFact]
    public async Task Revoking_the_grant_cuts_the_agent_off_at_once()
    {
        var person = await PersonAsync(AllPermissions);
        var agent = await ConnectAsync(person, "read", "write");
        Assert.False((await _kit.CallAsync(agent.Token, "cosecha_list_products")).IsError);

        using var revoke = await _kit.RevokeGrantAsync(person.Session, agent.GrantId);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        using var list = await _kit.PostMcpAsync(agent.Token, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        using var call = await _kit.PostMcpAsync(agent.Token, "tools/call", new { name = "cosecha_create_product", arguments = new { request = new { name = "No debería crearse" } } });
        Assert.Equal(HttpStatusCode.Unauthorized, call.StatusCode);

        // Y no se creó nada.
        using var web = await SendAsync(person.Session, HttpMethod.Get, "/api/cosecha/products");
        Assert.DoesNotContain("No debería crearse", await web.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // ───────────────────────────── Ayudas ─────────────────────────────

    private sealed record Person(Guid Id, string Email, string Password, HttpClient Session);

    private async Task<Person> PersonAsync(params string[] permissions)
    {
        var account = await CreateAccountAsync(_kit.Factory.Services, permissions);
        return new Person(account.Id, account.Email, account.Password, await _kit.SessionAsync(account.Email, account.Password));
    }

    private Task<HttpClient> SignedInAsync(string[] permissions) => PersonAsync(permissions).ContinueWith(task => task.Result.Session, TaskScheduler.Default);

    private Task<AgentsKit.Connected> ConnectAsync(Person person, params string[] scopes) => _kit.ConnectAsync(person.Session, scopes);

    /// <summary>Los nombres de herramienta que el servidor declara para un nivel (la fuente de verdad es el atributo de cada una).</summary>
    private static string[] ToolsOf(string scope) => typeof(CosechaTools).GetMethods()
        .Select(m => (Tool: m.GetCustomAttribute<McpServerToolAttribute>(), Declared: m.GetCustomAttribute<CosechaToolAttribute>()))
        .Where(x => x.Tool is not null && x.Declared?.Scope == scope)
        .Select(x => x.Tool!.Name!)
        .Order()
        .ToArray();

    private async Task<JsonElement> OkAsync(AgentsKit.Connected agent, string tool, object? arguments = null)
    {
        var outcome = await _kit.CallAsync(agent.Token, tool, arguments);
        Assert.False(outcome.IsError, $"{tool}: {outcome.Text}");
        return JsonDocument.Parse(outcome.Text).RootElement.Clone();
    }

    /// <summary>Una llamada que debe fallar: devuelve el <c>error</c> con <c>code</c>, <c>message</c> y <c>fields</c>.</summary>
    private async Task<JsonElement> FailAsync(AgentsKit.Connected agent, string tool, object? arguments = null)
    {
        var outcome = await _kit.CallAsync(agent.Token, tool, arguments);
        Assert.True(outcome.IsError, $"{tool}: se esperaba un error y llegó {outcome.Text}");
        return JsonDocument.Parse(outcome.Text).RootElement.GetProperty("error").Clone();
    }

    private static string Code(JsonElement error) => error.GetProperty("code").GetString()!;

    /// <summary>La respuesta de error de la API web (<c>code</c>, <c>message</c>): lo que el agente debe igualar.</summary>
    private static async Task<JsonElement> WebFailAsync(HttpClient web, HttpMethod method, string path, object? body = null)
    {
        using var response = await SendAsync(web, method, path, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode is >= 400 and < 500, $"{path}: se esperaba un error de la persona y llegó {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task RemovePermissionAsync(Guid userId, string code)
    {
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var permissionId = await db.Permissions.Where(permission => permission.Code == code).Select(permission => permission.Id).SingleAsync();
        Assert.Equal(1, await db.UserPermissionOverrides.Where(o => o.UserId == userId && o.PermissionId == permissionId).ExecuteDeleteAsync());
    }
}

/// <summary>
/// Cómo se ofrece Cosecha al asistente integrado (reflexión, sin base de datos): qué herramientas piden confirmación aparte de las
/// de «eliminar», cuáles no se ofrecen en un chat y que la guía exista y quepa. Si alguien cambia una marca, esta lista lo dice.
/// </summary>
public sealed class CosechaAssistantDefinitionTests
{
    /// <summary>Alto impacto sin ser «eliminar»: cierres y reaperturas, dinero, importación masiva, estados definitivos y publicar el kit.</summary>
    private static readonly string[] HighImpact =
    [
        "cosecha_close_shipment", "cosecha_import_leads", "cosecha_register_payment", "cosecha_save_kit", "cosecha_set_quote_status",
        "cosecha_set_season_status",
    ];

    /// <summary>Lecturas que solo entregan archivos (PDF, CSV) o un tablero sin paginar: inservibles en un chat.</summary>
    private static readonly string[] Hidden =
    [
        "cosecha_export_report_csv", "cosecha_get_kit_pdf", "cosecha_get_leads_board", "cosecha_get_quote_pdf",
    ];

    private static readonly IReadOnlyList<(string Name, AgentToolAttribute Mark, McpServerToolAttribute Tool)> Tools = typeof(CosechaTools)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Select(m => (Tool: m.GetCustomAttribute<McpServerToolAttribute>(), Mark: m.GetCustomAttribute<AgentToolAttribute>()))
        .Where(x => x.Tool is not null && x.Mark is not null)
        .Select(x => (x.Tool!.Name!, x.Mark!, x.Tool!))
        .ToList();

    [Fact]
    public void Only_the_expected_tools_ask_for_confirmation_beyond_the_delete_level()
    {
        Assert.Equal(HighImpact.Order(), Tools.Where(t => t.Mark.HighImpact).Select(t => t.Name).Order());
        Assert.All(Tools.Where(t => t.Mark.HighImpact), t =>
        {
            Assert.NotEqual(AgentScope.Delete, t.Mark.Scope);
            Assert.False(t.Tool.ReadOnly, $"{t.Name}: una lectura no pide confirmación.");
        });
    }

    [Fact]
    public void Only_file_and_oversized_reads_are_hidden_and_no_write_or_delete_is_ever_hidden()
    {
        Assert.Equal(Hidden.Order(), Tools.Where(t => t.Mark.AssistantHidden).Select(t => t.Name).Order());
        Assert.All(Tools.Where(t => t.Mark.AssistantHidden), t => Assert.Equal(AgentScope.Read, t.Mark.Scope));
        Assert.All(Tools.Where(t => t.Mark.Scope == AgentScope.Delete), t => Assert.False(t.Mark.AssistantHidden || t.Mark.HighImpact));
    }

    [Fact]
    public void Cosecha_has_no_real_undo_and_any_undo_tool_would_exist_in_the_module()
    {
        var names = Tools.Select(t => t.Name).ToHashSet();

        Assert.Empty(Tools.Where(t => t.Mark.UndoTool is not null).Select(t => t.Name));
        Assert.All(Tools.Where(t => t.Mark.UndoTool is not null), t => Assert.Contains(t.Mark.UndoTool!, names));
    }

    [Fact]
    public void The_assistant_guide_exists_and_fits_the_prompt_budget()
    {
        var guide = CosechaAgent.Definition.AssistantGuide;

        Assert.False(string.IsNullOrWhiteSpace(guide));
        Assert.True(guide!.Length <= 1500, $"La guía mide {guide.Length} caracteres.");
        Assert.DoesNotContain("`", guide, StringComparison.Ordinal);
    }
}
