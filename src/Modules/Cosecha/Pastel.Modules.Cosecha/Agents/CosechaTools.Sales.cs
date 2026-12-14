using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    // ───────────────────────────── Muestras ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_samples", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/samples")]
    [Description("Muestras enviadas a prospectos, con costo total y cuántas están afuera o esperan respuesta. «status» opcional: Requested, Sent, Received, Feedback o Cancelled.")]
    public Task<CallToolResult> ListSamples(string? status = null, CancellationToken ct = default) =>
        RunValue(sales.SamplesAsync(status, ct));

    [McpServerTool(Name = "cosecha_create_sample", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/samples")]
    [Description("Registra una muestra para un prospecto: «leadId», «kg», «courier», «tracking», «costCrc» (colones) y «requestedOn». Datos que da la persona.")]
    public Task<CallToolResult> CreateSample(SampleRequest request, CancellationToken ct) =>
        Run(sales.CreateSampleAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_sample", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/samples/{id}")]
    [Description("Actualiza una muestra: «status» (Requested, Sent, Received, Feedback, Cancelled), «courier», «tracking», «costCrc», «sentOn», «receivedOn» y «feedback» del comprador. " + VersionNote)]
    public Task<CallToolResult> UpdateSample(Guid sampleId, SampleUpdate request, CancellationToken ct) =>
        Run(sales.UpdateSampleAsync(sampleId, request, ct));

    // ───────────────────────────── Cotizaciones ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_quotes", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/quotes")]
    [Description("Cotizaciones con su número, prospecto, incoterm, total y vigencia. «status» opcional: Draft, Sent, Accepted o Rejected. Paginado.")]
    public Task<CallToolResult> ListQuotes(string? status = null, int? page = null, int? pageSize = null, CancellationToken ct = default) =>
        RunValue(sales.QuotesAsync(status, PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_get_quote", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/quotes/{id}")]
    [Description("Una cotización con sus líneas (kilos, precio por kg, subtotal y aviso si queda bajo el piso de precio) y su estado.")]
    public Task<CallToolResult> GetQuote(Guid quoteId, CancellationToken ct) =>
        Run(sales.QuoteAsync(quoteId, ct));

    [McpServerTool(Name = "cosecha_get_quote_pdf", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/quotes/{id}/pdf", Heavy = true)]
    [Description("La cotización como PDF (se genera en el servidor: consume cuota), entregada como recurso incrustado.")]
    public async Task<CallToolResult> GetQuotePdf(Guid quoteId, CancellationToken ct) => Pdf(await kit.QuotePdfAsync(quoteId, ct), "cotizacion.pdf");

    [McpServerTool(Name = "cosecha_create_quote", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/quotes")]
    [Description("Crea una cotización en borrador: «leadId», «language» (es o en), «incoterm» (EXW, FCA, FOB, CIP), «currency», «exchangeRate», «logisticsPerKgCrc», «validUntil», «paymentTerms», «place», «notes» y «lines» [{productId o description, kg, pricePerKg}]. Precios y kilos los define la persona; no los invente (la app avisa si un precio queda bajo el piso).")]
    public Task<CallToolResult> CreateQuote(QuoteRequest request, CancellationToken ct) =>
        Run(sales.CreateQuoteAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_quote", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/quotes/{id}")]
    [Description("Reemplaza los datos y las líneas de una cotización (envíe todo; lea antes con cosecha_get_quote); hasta 10 líneas. No se edita una ya aceptada o rechazada. " + VersionNote)]
    public Task<CallToolResult> UpdateQuote(Guid quoteId, QuoteRequest request, CancellationToken ct) =>
        Run(sales.UpdateQuoteAsync(quoteId, request, ct));

    [McpServerTool(Name = "cosecha_set_quote_status", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/quotes/{id}/status")]
    [Description("Cambia el estado de una cotización: Draft, Sent, Accepted o Rejected. Accepted y Rejected son DEFINITIVOS (la cotización queda bloqueada): úselos solo si la persona lo indica. Aceptar crea el pedido confirmado en la temporada activa (y registra al prospecto como comprador si hace falta); no se acepta una cotización vencida ni con líneas sin producto. Por eso exige además el permiso de gestionar pedidos. «version» es la de la cotización.")]
    public async Task<CallToolResult> SetQuoteStatus(Guid quoteId, QuoteStatusRequest request, CancellationToken ct) =>
        await LackingAsync(CosechaPermissions.OrdersManage, ct) ?? await Run(sales.SetQuoteStatusAsync(quoteId, request, ct));

    // ───────────────────────────── Ferias ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_fairs", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/fairs")]
    [Description("Ferias y eventos con fechas, lista de preparación y cuántos prospectos se captaron.")]
    public Task<CallToolResult> ListFairs(CancellationToken ct) =>
        RunValue(market.FairsAsync(ct));

    [McpServerTool(Name = "cosecha_create_fair", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/fairs")]
    [Description("Crea una feria: «name», «city», «country», «startsOn», «endsOn», «url», «notes» y «checklist» [{text, done}].")]
    public Task<CallToolResult> CreateFair(FairRequest request, CancellationToken ct) =>
        Run(market.SaveFairAsync(null, request, ct));

    [McpServerTool(Name = "cosecha_update_fair", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/fairs/{id}")]
    [Description("Reemplaza los datos y la lista de preparación de una feria (envíe todo). " + VersionNote)]
    public Task<CallToolResult> UpdateFair(Guid fairId, FairRequest request, CancellationToken ct) =>
        Run(market.SaveFairAsync(fairId, request, ct));

    [McpServerTool(Name = "cosecha_delete_fair", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.MarketManage, "DELETE /market/fairs/{id}")]
    [Description("ELIMINA una feria. Los prospectos captados en ella se conservan.")]
    public Task<CallToolResult> DeleteFair(Guid fairId, CancellationToken ct) =>
        RunDone(market.DeleteFairAsync(fairId, ct), "Feria eliminada.");

    [McpServerTool(Name = "cosecha_capture_fair_lead", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/fairs/{id}/capture")]
    [Description("Capta un prospecto en una feria: «organization», «name», «email», «phone», «country», «type», «notes» y «consent». «consent» es true SOLO si la persona dice que el contacto aceptó ser contactado; no lo presuma.")]
    public Task<CallToolResult> CaptureFairLead(Guid fairId, CaptureRequest request, CancellationToken ct) =>
        Run(market.CaptureAsync(fairId, request, ct));

    // ───────────────────────────── Precios de mercado ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_market_prices", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/prices")]
    [Description("Precios de referencia observados en el mercado (fecha, canal, lugar, moneda, precio por kg, fuente) y mínimo, máximo y promedio por canal.")]
    public Task<CallToolResult> ListMarketPrices(CancellationToken ct) =>
        RunValue(market.PricesAsync(ct));

    [McpServerTool(Name = "cosecha_add_market_price", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/prices")]
    [Description("Agrega un precio observado: «observedOn», «channel», «place», «currency», «pricePerKg», «source» y «notes». Debe ser un dato real que la persona vio o consiguió; con su fuente.")]
    public Task<CallToolResult> AddMarketPrice(PriceRequest request, CancellationToken ct) =>
        Run(market.AddPriceAsync(request, ct));

    [McpServerTool(Name = "cosecha_delete_market_price", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.MarketManage, "DELETE /market/prices/{id}")]
    [Description("ELIMINA un precio observado; cambia los promedios.")]
    public Task<CallToolResult> DeleteMarketPrice(Guid priceId, CancellationToken ct) =>
        Run(market.DeletePriceAsync(priceId, ct));
}
