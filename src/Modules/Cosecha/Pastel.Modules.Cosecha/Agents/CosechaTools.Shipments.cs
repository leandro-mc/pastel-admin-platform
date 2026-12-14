using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Shipments;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    [McpServerTool(Name = "cosecha_get_today", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ShipmentsRead, "GET /today")]
    [Description("Lo que requiere atención ahora: hasta 20 envíos abiertos con su diferencia contra la meta, productores sin confirmar y recepciones o entregas pendientes; y los pagos de los próximos 7 días (vacío si su cuenta no puede ver pagos).")]
    public Task<CallToolResult> GetToday(CancellationToken ct) =>
        RunValue(today.GetAsync(ct));

    [McpServerTool(Name = "cosecha_list_shipments", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ShipmentsRead, "GET /shipments")]
    [Description("Envíos con estado, meta, kilos pedidos y avance. Filtros opcionales: «seasonId», «status» (Planned, Collecting, Collected, Delivered o Closed) y «from»/«to» (fecha del envío, AAAA-MM-DD). Paginado.")]
    public Task<CallToolResult> ListShipments(
        Guid? seasonId = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken ct = default) =>
        Run(shipments.ListAsync(new ShipmentFilter(seasonId, status, from, to), PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_list_pending_orders", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ShipmentsRead, "GET /shipments/pending-orders")]
    [Description("Pedidos confirmados de una temporada con lo que aún falta planificar en un envío; «date» (opcional) ordena por cercanía a esa fecha.")]
    public Task<CallToolResult> ListPendingOrders(Guid seasonId, DateOnly? date = null, CancellationToken ct = default) =>
        RunValue(shipments.PendingOrdersAsync(seasonId, date, ct));

    [McpServerTool(Name = "cosecha_get_shipment", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ShipmentsRead, "GET /shipments/{id}")]
    [Description("Un envío completo: pedidos incluidos, entregas por productor (solicitado, recibido, rechazado, calidad, precio), totales, estado y registro de cambios.")]
    public Task<CallToolResult> GetShipment(Guid shipmentId, CancellationToken ct) =>
        Run(shipments.GetAsync(shipmentId, ct));

    [McpServerTool(Name = "cosecha_create_shipment", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "POST /shipments")]
    [Description("Planea un envío: «seasonId», «shipmentDate», «bufferPercent» de holgura, «notes» y los pedidos {orderId, plannedKg} (plannedKg vacío = todo lo pendiente de ese pedido).")]
    public Task<CallToolResult> CreateShipment(ShipmentRequest request, CancellationToken ct) =>
        Run(shipments.CreateAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_shipment", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "PUT /shipments/{id}")]
    [Description("Cambia fecha, holgura («bufferPercent») y notas de un envío. «note» explica el cambio (obligatoria si ya está cerrado). " + VersionNote)]
    public Task<CallToolResult> UpdateShipment(Guid shipmentId, ShipmentUpdateRequest request, CancellationToken ct) =>
        Run(shipments.UpdateAsync(shipmentId, request, ct));

    [McpServerTool(Name = "cosecha_delete_shipment", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.ShipmentsManage, "DELETE /shipments/{id}")]
    [Description("ELIMINA un envío. Solo si está en «Planned» y sin recepciones ni entregas registradas. «version» es la leída.")]
    public Task<CallToolResult> DeleteShipment(Guid shipmentId, uint version, CancellationToken ct) =>
        RunPlain(shipments.DeleteAsync(shipmentId, version, ct), "Envío eliminado.");

    [McpServerTool(Name = "cosecha_set_shipment_orders", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "PUT /shipments/{id}/orders")]
    [Description("REEMPLAZA los pedidos de un envío: envíe la lista completa {orderId, plannedKg}; lo omitido sale del envío (salvo los pedidos que ya tienen entrega registrada). «note» explica el cambio (obligatoria con el envío cerrado). " + VersionNote)]
    public Task<CallToolResult> SetShipmentOrders(Guid shipmentId, SetShipmentOrdersRequest request, CancellationToken ct) =>
        Run(shipments.SetOrdersAsync(shipmentId, request, ct));

    [McpServerTool(Name = "cosecha_set_shipment_status", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "POST /shipments/{id}/status")]
    [Description("Mueve el estado de un envío un paso: Planned, Collecting, Collected o Delivered. Retroceder (o reabrir uno cerrado) exige «reason». Para cerrar use cosecha_close_shipment.")]
    public Task<CallToolResult> SetShipmentStatus(Guid shipmentId, ShipmentStatusRequest request, CancellationToken ct) =>
        Run(shipments.SetStatusAsync(shipmentId, request, ct));

    [McpServerTool(Name = "cosecha_close_shipment", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "POST /shipments/{id}/close")]
    [Description("Cierra un envío. Con recepciones o entregas sin registrar exige «reason» y queda en la auditoría lo que faltaba. Se puede reabrir con cosecha_set_shipment_status.")]
    public Task<CallToolResult> CloseShipment(Guid shipmentId, CloseShipmentRequest request, CancellationToken ct) =>
        Run(shipments.CloseAsync(shipmentId, request, ct));

    // Planificación del reparto. Las dos primeras no guardan nada, pero la web las protege con el permiso de gestionar envíos; por eso van en «crear y editar».

    [McpServerTool(Name = "cosecha_get_allocation_candidates", ReadOnly = true), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "GET /shipments/{id}/allocation/candidates")]
    [Description("Productores que pueden entregar en un envío: capacidad estimada de la temporada, lo ya comprometido y el paso de kilos. No guarda nada.")]
    public Task<CallToolResult> GetAllocationCandidates(Guid shipmentId, CancellationToken ct) =>
        Run(allocation.CandidatesAsync(shipmentId, ct));

    [McpServerTool(Name = "cosecha_suggest_allocation", ReadOnly = true), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "POST /shipments/{id}/allocation/suggest")]
    [Description("Sugiere cuántos kg pedir a cada productor para llegar a la meta del envío: «participants» [{producerId, included, availableKg}] y «stepKg». NO guarda; aplique la propuesta con cosecha_apply_allocation si la persona la aprueba.")]
    public Task<CallToolResult> SuggestAllocation(Guid shipmentId, SuggestRequest request, CancellationToken ct) =>
        Run(allocation.SuggestAsync(shipmentId, request, ct));

    [McpServerTool(Name = "cosecha_apply_allocation", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "PUT /shipments/{id}/deliveries")]
    [Description("REEMPLAZA el reparto de un envío: la lista completa «deliveries» [{producerId, requestedKg, availableKg}] y «note». Crea, ajusta o quita entregas aún no recibidas; las ya recibidas no se tocan (cambiar sus kilos se rechaza). Con el envío cerrado hace falta «note». " + VersionNote)]
    public Task<CallToolResult> ApplyAllocation(Guid shipmentId, ApplyAllocationRequest request, CancellationToken ct) =>
        Run(allocation.ApplyAsync(shipmentId, request, ct));

    [McpServerTool(Name = "cosecha_set_delivery_status", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "POST /shipments/{id}/deliveries/{deliveryId}/status")]
    [Description("Cambia el estado de la entrega de un productor: Requested, Confirmed o NoDelivery (la recepción se registra con cosecha_record_reception). En un envío cerrado hace falta «note».")]
    public Task<CallToolResult> SetDeliveryStatus(Guid shipmentId, Guid deliveryId, DeliveryStatusRequest request, CancellationToken ct) =>
        Run(reception.SetDeliveryStatusAsync(shipmentId, deliveryId, request, ct));

    [McpServerTool(Name = "cosecha_record_reception", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "PUT /shipments/{id}/deliveries/{deliveryId}/reception")]
    [Description("Registra lo recibido de un productor: «receivedKg», «rejectedKg», «quality» (Good, WithObservations o Bad), «notes» y «pricePerKg» (vacío conserva el de la entrega; defina el monto a pagar, no lo invente). Lo ya registrado se puede corregir (queda antes y después en el registro de cambios; con el envío cerrado hace falta «note»), pero no por debajo de lo ya pagado. " + VersionNote)]
    public Task<CallToolResult> RecordReception(Guid shipmentId, Guid deliveryId, ReceptionRequest request, CancellationToken ct) =>
        Run(reception.RecordReceptionAsync(shipmentId, deliveryId, request, ct));

    [McpServerTool(Name = "cosecha_record_order_delivery", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ShipmentsManage, "PUT /shipments/{id}/orders/{shipmentOrderId}/delivery")]
    [Description("Registra lo entregado a un comprador de un envío («shipmentOrderId» es el id de la línea del pedido dentro del envío): «deliveredKg», «deliveryNote» y «note» (obligatoria con el envío cerrado). " + VersionNote)]
    public Task<CallToolResult> RecordOrderDelivery(Guid shipmentId, Guid shipmentOrderId, OrderDeliveryRequest request, CancellationToken ct) =>
        Run(reception.RecordOrderDeliveryAsync(shipmentId, shipmentOrderId, request, ct));
}
