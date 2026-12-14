using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    private static CallToolResult Pdf(Result<byte[]> result, string fileName) =>
        result.IsFailure ? AgentResults.Fail(result.Error) : AgentResults.File(result.Value, "application/pdf", fileName);

    // ───────────────────────────── Ajustes de mercado ─────────────────────────────

    [McpServerTool(Name = "cosecha_get_score_weights", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/settings/weights")]
    [Description("Pesos con que se calcula el puntaje de un prospecto (tipo, volumen, temporada, requisitos, canal, interés) y su «version».")]
    public async Task<CallToolResult> GetScoreWeights(CancellationToken ct)
    {
        var (value, version) = await market.WeightsAsync(ct);
        return AgentResults.Ok(new { value, version });
    }

    [McpServerTool(Name = "cosecha_save_score_weights", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/settings/weights")]
    [Description("Guarda los pesos del puntaje: «type», «volume», «season», «requirements», «channel» e «interest» (enteros de 0 a 100, al menos uno mayor que cero). " + VersionNote)]
    public Task<CallToolResult> SaveScoreWeights(WeightsRequest request, CancellationToken ct) =>
        RunDone(market.SaveWeightsAsync(request, ct), "Pesos guardados.");

    [McpServerTool(Name = "cosecha_get_cost_model", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/settings/costs")]
    [Description("Modelo de costos de exportación (precio al productor, empaque, flete, frío, merma, gestión, fondo de reclamos, margen, tipo de cambio) y el precio resultante.")]
    public Task<CallToolResult> GetCostModel(CancellationToken ct) =>
        RunValue(market.CostsAsync(ct));

    [McpServerTool(Name = "cosecha_save_cost_model", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.CatalogManage, "PUT /market/settings/costs")]
    [Description("Guarda el modelo de costos (todos los campos; lea antes con cosecha_get_cost_model). Requiere el permiso de gestionar el catálogo, no el de mercado. Cifras de la persona; no las estime. " + VersionNote)]
    public Task<CallToolResult> SaveCostModel(CostsRequest request, CancellationToken ct) =>
        Run(market.SaveCostsAsync(request, ct));

    [McpServerTool(Name = "cosecha_get_roadmap", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/settings/roadmap")]
    [Description("Ruta de mercados: tareas por fase, fases completadas, peldaño objetivo, requisitos y señales que ya se cumplen.")]
    public Task<CallToolResult> GetRoadmap(CancellationToken ct) =>
        RunValue(market.RoadmapAsync(ct));

    [McpServerTool(Name = "cosecha_save_roadmap", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/settings/roadmap")]
    [Description("REEMPLAZA las tareas de la ruta: envíe la lista completa en «items» (lea antes con cosecha_get_roadmap); lo omitido se pierde. " + VersionNote)]
    public Task<CallToolResult> SaveRoadmap(ListRequest<RoadmapTask> request, CancellationToken ct) =>
        Run(market.SaveRoadmapAsync(request, ct));

    [McpServerTool(Name = "cosecha_get_sources", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/settings/sources")]
    [Description("Recetas de búsqueda de prospectos (dónde y cómo buscarlos) y la «version» de la lista.")]
    public async Task<CallToolResult> GetSources(CancellationToken ct)
    {
        var (items, version) = await market.SourcesAsync(ct);
        return AgentResults.Ok(new { items, version });
    }

    [McpServerTool(Name = "cosecha_save_sources", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/settings/sources")]
    [Description("REEMPLAZA las recetas de búsqueda: envíe la lista completa en «items» (lea antes con cosecha_get_sources); lo omitido se pierde. " + VersionNote)]
    public Task<CallToolResult> SaveSources(ListRequest<SourceRecipe> request, CancellationToken ct) =>
        RunDone(market.SaveSourcesAsync(request, ct), "Recetas guardadas.");

    [McpServerTool(Name = "cosecha_get_call_scripts", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/settings/scripts")]
    [Description("Guiones de llamada y la «version» de la lista.")]
    public async Task<CallToolResult> GetCallScripts(CancellationToken ct)
    {
        var (items, version) = await market.ScriptsAsync(ct);
        return AgentResults.Ok(new { items, version });
    }

    [McpServerTool(Name = "cosecha_save_call_scripts", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/settings/scripts")]
    [Description("REEMPLAZA los guiones de llamada: envíe la lista completa en «items» (lea antes con cosecha_get_call_scripts); lo omitido se pierde. " + VersionNote)]
    public Task<CallToolResult> SaveCallScripts(ListRequest<CallScript> request, CancellationToken ct) =>
        RunDone(market.SaveScriptsAsync(request, ct), "Guiones guardados.");

    // ───────────────────────────── Kit comercial ─────────────────────────────

    [McpServerTool(Name = "cosecha_get_kit", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/kit")]
    [Description("Kit comercial: textos en español e inglés, enlace público actual (capacidad de acceso; trátelo como una contraseña y no lo copie a otros lugares), código QR, oferta por semana y si el PDF está disponible.")]
    public Task<CallToolResult> GetKit(CancellationToken ct) =>
        RunValue(kit.AdminAsync(Origin(), ct));

    [McpServerTool(Name = "cosecha_save_kit", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/kit")]
    [Description("Guarda los textos del kit («kit»: título, subtítulo, descripción, tallas, empaque, pedido mínimo, vida útil, frío, incoterms, certificaciones, preguntas frecuentes, en es y en). Para publicarlo hace falta al menos el título. Lea antes con cosecha_get_kit y envíe todo. Es contenido que ve el público: use solo hechos que la persona confirmó (certificaciones, calidad, capacidad). " + VersionNote)]
    public Task<CallToolResult> SaveKit(KitSaveRequest request, CancellationToken ct) =>
        Run(kit.SaveAsync(request, Origin(), ct));

    [McpServerTool(Name = "cosecha_regenerate_kit_link", Destructive = true, Idempotent = false), CosechaTool(AgentScope.Delete, CosechaPermissions.MarketManage, "POST /market/kit/link")]
    [Description("GENERA un enlace público nuevo para el kit e INVALIDA el anterior: todo lo ya compartido (correos, QR impresos, PDF) deja de funcionar. No se deshace.")]
    public Task<CallToolResult> RegenerateKitLink(CancellationToken ct) =>
        RunValue(kit.RegenerateAsync(Origin(), ct));

    [McpServerTool(Name = "cosecha_get_kit_pdf", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/kit/pdf", Heavy = true)]
    [Description("La ficha del kit en PDF con su código QR (se genera en el servidor: consume cuota), entregada como recurso incrustado. «lang»: en para inglés; cualquier otro valor, español.")]
    public async Task<CallToolResult> GetKitPdf(string? lang = null, CancellationToken ct = default) =>
        Pdf(await kit.KitPdfAsync(Origin(), lang == "en" ? "en" : "es", ct), "kit-comercial.pdf");
}
