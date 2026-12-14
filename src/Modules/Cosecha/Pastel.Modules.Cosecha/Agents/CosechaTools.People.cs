using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Buyers;
using Pastel.Modules.Cosecha.Features.Producers;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    // ───────────────────────────── Productores ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_producers", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ProducersRead, "GET /producers")]
    [Description("Productores (id, nombre, punto de acopio, teléfonos, capacidad estimada de la temporada si se indica «seasonId», version). Paginado.")]
    public Task<CallToolResult> ListProducers(
        [Description("Texto a buscar en el nombre.")] string? search = null,
        [Description("true para incluir archivados.")] bool? includeArchived = null,
        [Description("Temporada cuya capacidad estimada se muestra.")] Guid? seasonId = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken ct = default) =>
        RunValue(producers.ListAsync(search, includeArchived ?? false, seasonId, PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_get_producer", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ProducersRead, "GET /producers/{id}")]
    [Description("Una ficha de productor: contacto, punto de acopio, ubicación, notas, capacidades por temporada y version.")]
    public Task<CallToolResult> GetProducer(Guid producerId, CancellationToken ct) =>
        Run(producers.GetAsync(producerId, ct));

    [McpServerTool(Name = "cosecha_create_producer", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ProducersManage, "POST /producers")]
    [Description("Crea un productor: «name», «pickupPoint», ubicación, «notes» y hasta 5 teléfonos costarricenses (uno principal). No vincula cuentas de usuario. " + VersionNote)]
    public Task<CallToolResult> CreateProducer(ProducerInput input, CancellationToken ct) =>
        Run(producers.CreateAsync(input.ToRequest(null), ct));

    [McpServerTool(Name = "cosecha_update_producer", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ProducersManage, "PUT /producers/{id}")]
    [Description("Reemplaza los datos de un productor, incluidos sus teléfonos (envíe todo; lea antes con cosecha_get_producer). Conserva la cuenta de usuario vinculada. " + VersionNote)]
    public async Task<CallToolResult> UpdateProducer(Guid producerId, ProducerInput input, CancellationToken ct)
    {
        var current = await producers.GetAsync(producerId, ct);
        return current.IsFailure
            ? AgentResults.Fail(current.Error)
            : await Run(producers.UpdateAsync(producerId, input.ToRequest(current.Value.UserId), ct));
    }

    [McpServerTool(Name = "cosecha_archive_producer", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ProducersManage, "POST /producers/{id}/archive")]
    [Description("Archiva («archived»: true) o restaura («archived»: false) un productor. No se borra: el historial se conserva.")]
    public Task<CallToolResult> ArchiveProducer(Guid producerId, ArchiveRequest request, CancellationToken ct) =>
        Run(producers.ArchiveAsync(producerId, request, ct));

    [McpServerTool(Name = "cosecha_set_producer_capacity", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.ProducersManage, "PUT /producers/{id}/capacities/{seasonId}")]
    [Description("Fija la capacidad estimada en kg (y una nota) de un productor en una temporada. El reparto de los envíos se apoya en ella; la da la persona, no la estime.")]
    public Task<CallToolResult> SetProducerCapacity(Guid producerId, Guid seasonId, CapacityRequest request, CancellationToken ct) =>
        Run(producers.SetCapacityAsync(producerId, seasonId, request, ct));

    // ───────────────────────────── Compradores ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_buyers", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.BuyersRead, "GET /buyers")]
    [Description("Compradores (id, nombre, zona, contacto principal, archivado, version). Paginado.")]
    public Task<CallToolResult> ListBuyers(
        [Description("Texto a buscar en el nombre.")] string? search = null,
        [Description("true para incluir archivados.")] bool? includeArchived = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken ct = default) =>
        RunValue(buyers.ListAsync(search, includeArchived ?? false, PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_get_buyer", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.BuyersRead, "GET /buyers/{id}")]
    [Description("Una ficha de comprador: dirección, zona, ubicación, condiciones de entrega, notas, contactos y version.")]
    public Task<CallToolResult> GetBuyer(Guid buyerId, CancellationToken ct) =>
        Run(buyers.GetAsync(buyerId, ct));

    [McpServerTool(Name = "cosecha_create_buyer", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.BuyersManage, "POST /buyers")]
    [Description("Crea un comprador: «name», dirección, zona, ubicación, condiciones de entrega, notas y hasta 10 contactos (uno principal). No vincula cuentas de usuario. " + VersionNote)]
    public Task<CallToolResult> CreateBuyer(BuyerInput input, CancellationToken ct) =>
        Run(buyers.CreateAsync(input.ToRequest(null), ct));

    [McpServerTool(Name = "cosecha_update_buyer", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.BuyersManage, "PUT /buyers/{id}")]
    [Description("Reemplaza los datos de un comprador, incluidos sus contactos (envíe todo; lea antes con cosecha_get_buyer). Conserva la cuenta de usuario vinculada. " + VersionNote)]
    public async Task<CallToolResult> UpdateBuyer(Guid buyerId, BuyerInput input, CancellationToken ct)
    {
        var current = await buyers.GetAsync(buyerId, ct);
        return current.IsFailure
            ? AgentResults.Fail(current.Error)
            : await Run(buyers.UpdateAsync(buyerId, input.ToRequest(current.Value.UserId), ct));
    }

    [McpServerTool(Name = "cosecha_archive_buyer", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.BuyersManage, "POST /buyers/{id}/archive")]
    [Description("Archiva («archived»: true) o restaura («archived»: false) un comprador. No se borra: sus pedidos se conservan.")]
    public Task<CallToolResult> ArchiveBuyer(Guid buyerId, ArchiveRequest request, CancellationToken ct) =>
        Run(buyers.ArchiveAsync(buyerId, request, ct));
}
