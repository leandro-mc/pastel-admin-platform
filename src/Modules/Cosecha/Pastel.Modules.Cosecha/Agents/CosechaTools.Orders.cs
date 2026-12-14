using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Orders;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    private const string OrderStatusNote = "«status»: Draft, Confirmed, Cancelled, PartiallyDelivered o Delivered.";

    [McpServerTool(Name = "cosecha_list_orders", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.OrdersRead, "GET /orders")]
    [Description("Pedidos de todos los compradores con avance, kilos y total. Filtros opcionales: «seasonId», «buyerId», «status» (" + OrderStatusNote + "), «from»/«to» (fecha requerida del pedido, AAAA-MM-DD) y «search». Paginado.")]
    public Task<CallToolResult> ListOrders(
        Guid? seasonId = null,
        Guid? buyerId = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string? search = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken ct = default) =>
        Run(orders.ListAsync(new OrderFilter(seasonId, buyerId, status, from, to, search), PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_get_order", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.OrdersRead, "GET /orders/{id}")]
    [Description("Un pedido con sus líneas (producto, kilos, precio por kg), los envíos donde está, notas y el registro de cambios.")]
    public Task<CallToolResult> GetOrder(Guid orderId, CancellationToken ct) =>
        Run(orders.GetAsync(orderId, ct));

    [McpServerTool(Name = "cosecha_create_order", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.OrdersManage, "POST /orders")]
    [Description("Crea un pedido: «buyerId», «seasonId» (debe estar activa), «requiredOn», «notes» y hasta 10 líneas {productId, kilograms, pricePerKg}. «confirm»: true lo guarda ya confirmado; false, como borrador. Kilos y precios los da la persona; no los invente. " + VersionNote)]
    public Task<CallToolResult> CreateOrder(OrderRequest request, CancellationToken ct) =>
        Run(orders.CreateAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_order", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.OrdersManage, "PUT /orders/{id}")]
    [Description("Reemplaza los datos y las líneas de un pedido (envíe todo; lea antes con cosecha_get_order). Cada cambio queda en el registro de cambios; en un pedido ya entregado o de una temporada cerrada hace falta «note» que explique el cambio. " + VersionNote)]
    public Task<CallToolResult> UpdateOrder(Guid orderId, OrderRequest request, CancellationToken ct) =>
        Run(orders.UpdateAsync(orderId, request, ct));

    [McpServerTool(Name = "cosecha_confirm_order", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.OrdersManage, "POST /orders/{id}/confirm")]
    [Description("Confirma un pedido en borrador. Solo con la «version» leída; no sirve si la temporada está cerrada.")]
    public Task<CallToolResult> ConfirmOrder(Guid orderId, OrderVersionRequest request, CancellationToken ct) =>
        Run(orders.ConfirmAsync(orderId, request, ct));

    [McpServerTool(Name = "cosecha_cancel_order", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.OrdersManage, "POST /orders/{id}/cancel")]
    [Description("CANCELA un pedido, con «reason» (obligatorio, máx. 500). No se deshace. No se cancela uno con entregas registradas ni uno que está en un envío abierto.")]
    public Task<CallToolResult> CancelOrder(Guid orderId, CancelOrderRequest request, CancellationToken ct) =>
        Run(orders.CancelAsync(orderId, request, ct));

    // Vista del comprador: solo los pedidos de los compradores vinculados a la cuenta que autorizó (la cuenta sale del token).

    [McpServerTool(Name = "cosecha_list_my_orders", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.OrdersReadOwn, "GET /my/orders")]
    [Description("Para cuentas de comprador: SUS pedidos (los de los compradores vinculados a su cuenta) con avance, kilos y total. Nunca los de otros compradores. Paginado.")]
    public Task<CallToolResult> ListMyOrders(int? page = null, int? pageSize = null, CancellationToken ct = default) =>
        RunValue(myOrders.ListAsync(PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_get_my_order", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.OrdersReadOwn, "GET /my/orders/{id}")]
    [Description("Para cuentas de comprador: uno de SUS pedidos, con líneas y estado de sus envíos (sin notas internas ni productores). Si no es suyo, responde que no existe.")]
    public Task<CallToolResult> GetMyOrder(Guid orderId, CancellationToken ct) =>
        Run(myOrders.GetAsync(orderId, ct));
}
