using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Policy;
using Pastel.Modules.Cosecha.Features.Products;
using Pastel.Modules.Cosecha.Features.Seasons;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    // ───────────────────────────── Productos ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_products", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.CatalogRead, "GET /products")]
    [Description("Productos que se venden (id, nombre, unidad, activo, version). Por defecto solo los activos.")]
    public Task<CallToolResult> ListProducts([Description("true para incluir también los inactivos.")] bool? includeInactive = null, CancellationToken ct = default) =>
        RunValue(products.ListAsync(includeInactive ?? false, ct));

    [McpServerTool(Name = "cosecha_create_product", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.CatalogManage, "POST /products")]
    [Description("Crea un producto: «name» (2 a 120 caracteres, único) y «isActive». " + VersionNote)]
    public Task<CallToolResult> CreateProduct(ProductRequest request, CancellationToken ct) =>
        Run(products.CreateAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_product", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.CatalogManage, "PUT /products/{id}")]
    [Description("Cambia el nombre o si un producto está activo. Envíe «version» leída antes; si otra edición ganó, responde un conflicto.")]
    public Task<CallToolResult> UpdateProduct(Guid productId, ProductRequest request, CancellationToken ct) =>
        Run(products.UpdateAsync(productId, request, ct));

    // ───────────────────────────── Temporadas ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_seasons", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.CatalogRead, "GET /seasons")]
    [Description("Temporadas con su producto, fechas, estado (Active o Closed), precio base al productor por kg y version. Una cerrada no admite pedidos ni envíos nuevos.")]
    public Task<CallToolResult> ListSeasons(CancellationToken ct) =>
        RunValue(seasons.ListAsync(ct));

    [McpServerTool(Name = "cosecha_create_season", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.CatalogManage, "POST /seasons")]
    [Description("Crea una temporada: «name» (único), «productId», «startsOn» y «endsOn» (AAAA-MM-DD), «defaultProducerPricePerKg» en colones y «note». El precio lo da la persona; no lo invente.")]
    public Task<CallToolResult> CreateSeason(SeasonRequest request, CancellationToken ct) =>
        Run(seasons.CreateAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_season", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.CatalogManage, "PUT /seasons/{id}")]
    [Description("Reemplaza los datos de una temporada (envíe todos los campos, lea antes con cosecha_list_seasons). Cambiar el precio base queda en el registro de cambios. " + VersionNote)]
    public Task<CallToolResult> UpdateSeason(Guid seasonId, SeasonRequest request, CancellationToken ct) =>
        Run(seasons.UpdateAsync(seasonId, request, ct));

    [McpServerTool(Name = "cosecha_set_season_status", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.CatalogManage, "POST /seasons/{id}/status")]
    [Description("Cierra o reabre una temporada: «status» es «Active» o «Closed». Queda en la auditoría. Cerrarla bloquea pedidos y envíos nuevos; se puede reabrir.")]
    public Task<CallToolResult> SetSeasonStatus(Guid seasonId, SeasonStatusRequest request, CancellationToken ct) =>
        Run(seasons.SetStatusAsync(seasonId, request, ct));

    // ───────────────────────────── Políticas de pago y reclamos ─────────────────────────────

    [McpServerTool(Name = "cosecha_get_policy", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.CatalogRead, "GET /policy")]
    [Description("Parámetros vigentes del modelo de pago y de la política de reclamos, con su historial. Valen null mientras nadie registre valores: no se asume ninguno.")]
    public Task<CallToolResult> GetPolicy(CancellationToken ct) =>
        RunValue(policy.GetAsync(ct));

    [McpServerTool(Name = "cosecha_publish_payment_policy", Destructive = true), CosechaTool(AgentScope.Delete, CosechaPermissions.CatalogManage, "POST /policy/payment")]
    [Description("PUBLICA una versión nueva de los parámetros del modelo de pago, con su vigencia («effectiveFrom»). Las versiones no se editan ni se borran: solo se agrega otra. «ratified» solo si la persona confirmó que la asamblea lo aprobó. Use solo valores que ella dé.")]
    public Task<CallToolResult> PublishPaymentPolicy(PaymentPolicyRequest request, CancellationToken ct) =>
        Run(policy.PublishPaymentAsync(request, ct));

    [McpServerTool(Name = "cosecha_publish_claims_policy", Destructive = true), CosechaTool(AgentScope.Delete, CosechaPermissions.CatalogManage, "POST /policy/claims")]
    [Description("PUBLICA una versión nueva de los parámetros de la política de reclamos, con su vigencia («effectiveFrom»). Las versiones no se editan ni se borran: solo se agrega otra. «ratified» solo si la persona confirmó que la asamblea lo aprobó. Use solo valores que ella dé.")]
    public Task<CallToolResult> PublishClaimsPolicy(ClaimsPolicyRequest request, CancellationToken ct) =>
        Run(policy.PublishClaimsAsync(request, ct));
}
