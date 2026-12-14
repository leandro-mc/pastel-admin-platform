using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    private const string BasisNote =
        "«emailBasis», «phoneBasis» y «whatsAppBasis» (None, LegitimateInterest, Consent, Requested o Customer) son la base legal para ese canal: " +
        "solo la que la persona le diga que existe; nunca presuma un consentimiento. «None» bloquea los envíos en frío.";

    [McpServerTool(Name = "cosecha_get_market_dashboard", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/dashboard")]
    [Description("Resumen de mercado: prospectos por etapa, conversión por canal y origen, acciones del día (seguimientos vencidos, muestras, cotizaciones) y avance de la ruta de mercados.")]
    public Task<CallToolResult> GetMarketDashboard(CancellationToken ct) =>
        RunValue(market.DashboardAsync(ct));

    // ───────────────────────────── Prospectos ─────────────────────────────

    [McpServerTool(Name = "cosecha_list_leads", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/leads")]
    [Description("Prospectos con su puntaje y siguiente acción. Filtros opcionales: «stage» (New, Researched, Contacted, Replied, Sample, Quoted, Negotiation, Client, Lost, DoNotContact), «type» (Fair, Fruteria, Restaurant, Processor, Wholesaler, Supermarket, Importer, ExportPartner, Other), «country», «source», «search», «includeClosed» (incluye Perdido y No contactar) y «sort». Paginado.")]
    public Task<CallToolResult> ListLeads(
        string? stage = null,
        LeadType? type = null,
        string? country = null,
        string? source = null,
        string? search = null,
        bool? includeClosed = null,
        string? sort = null,
        int? page = null,
        int? pageSize = null,
        CancellationToken ct = default) =>
        RunValue(leads.ListAsync(new LeadFilter(stage, type, country, source, search, includeClosed ?? false, sort), PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_get_leads_board", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/leads/board")]
    [Description("Tablero: los prospectos agrupados por etapa, con la cuenta de cada columna.")]
    public Task<CallToolResult> GetLeadsBoard(CancellationToken ct) =>
        RunValue(leads.BoardAsync(ct));

    [McpServerTool(Name = "cosecha_get_lead", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/leads/{id}")]
    [Description("Un prospecto completo: contactos con su base legal, actividades, muestras, cotizaciones, secuencias y puntaje. Contiene datos personales de contacto: úselos solo para la tarea de la persona.")]
    public Task<CallToolResult> GetLead(Guid leadId, CancellationToken ct) =>
        Run(leads.GetAsync(leadId, ct));

    [McpServerTool(Name = "cosecha_create_lead", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads")]
    [Description("Crea un prospecto: «organization» y «type» obligatorios; «country», «city», «website», «language» (es o en), «source», «estimatedKgPerWeek», «seasonMonths» (1 a 12), «requirementCodes», «paymentRisk» (Low, Medium, High), «nextAction», «nextActionOn», «notes» y «contacts» [{name, roleTitle, email, phone, emailBasis, phoneBasis, whatsAppBasis, basisSource, isPrimary}]. " + BasisNote)]
    public Task<CallToolResult> CreateLead(LeadRequest request, CancellationToken ct) =>
        Run(leads.CreateAsync(request, ct));

    [McpServerTool(Name = "cosecha_update_lead", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/leads/{id}")]
    [Description("Reemplaza los datos del prospecto (envíe todos; lea antes con cosecha_get_lead). La etapa se cambia con cosecha_set_lead_stage y los contactos con las herramientas de contacto. " + VersionNote)]
    public Task<CallToolResult> UpdateLead(Guid leadId, LeadRequest request, CancellationToken ct) =>
        Run(leads.UpdateAsync(leadId, request, ct));

    [McpServerTool(Name = "cosecha_set_lead_stage", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads/{id}/stage")]
    [Description("Mueve un prospecto a otra etapa: «stage», «note» y, al marcarlo Lost, «lostReason». Pasar a «DoNotContact» lo suprime de todo envío y detiene sus secuencias. «Client» se logra convirtiéndolo con cosecha_convert_lead.")]
    public Task<CallToolResult> SetLeadStage(Guid leadId, StageRequest request, CancellationToken ct) =>
        Run(leads.SetStageAsync(leadId, request, ct));

    [McpServerTool(Name = "cosecha_add_lead_activity", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads/{id}/activities")]
    [Description("Registra una actividad en un prospecto: «kind» (Note, Call, Email, WhatsApp o Meeting), «channel», «outcome», «text», y «nextAction» con «nextActionOn». Registre solo lo que la persona hizo o le dijo.")]
    public Task<CallToolResult> AddLeadActivity(Guid leadId, ActivityRequest request, CancellationToken ct) =>
        Run(leads.AddActivityAsync(leadId, request, ct));

    [McpServerTool(Name = "cosecha_add_lead_contact", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads/{id}/contacts")]
    [Description("Agrega un contacto a un prospecto: «name», «roleTitle», «email», «phone», «basisSource» (de dónde salió el dato) e «isPrimary». " + BasisNote)]
    public Task<CallToolResult> AddLeadContact(Guid leadId, LeadContactRequest request, CancellationToken ct) =>
        Run(leads.AddContactAsync(leadId, request, ct));

    [McpServerTool(Name = "cosecha_update_lead_contact", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/leads/{id}/contacts/{contactId}")]
    [Description("Reemplaza los datos de un contacto del prospecto (envíe todos). " + BasisNote)]
    public Task<CallToolResult> UpdateLeadContact(Guid leadId, Guid contactId, LeadContactRequest request, CancellationToken ct) =>
        Run(leads.UpdateContactAsync(leadId, contactId, request, ct));

    [McpServerTool(Name = "cosecha_forget_lead_contact", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.MarketManage, "POST /market/leads/{id}/contacts/{contactId}/forget")]
    [Description("OLVIDA a un contacto (derecho de supresión): borra su nombre, correo y teléfono y lo deja en la lista de supresión para que no se le escriba más. No se deshace.")]
    public Task<CallToolResult> ForgetLeadContact(Guid leadId, Guid contactId, CancellationToken ct) =>
        Run(leads.ForgetContactAsync(leadId, contactId, ct));

    [McpServerTool(Name = "cosecha_convert_lead", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads/{id}/convert")]
    [Description("Convierte un prospecto en comprador (queda en etapa Client y se crea el comprador con sus contactos). Requiere además el permiso de gestionar compradores. «version» es la del prospecto.")]
    public async Task<CallToolResult> ConvertLead(Guid leadId, uint version, CancellationToken ct) =>
        await LackingAsync(CosechaPermissions.BuyersManage, ct) ?? await Run(leads.ConvertAsync(leadId, version, ct));

    [McpServerTool(Name = "cosecha_enroll_lead", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads/{id}/enroll")]
    [Description("Inscribe contactos de un prospecto en una secuencia activa: «sequenceId» y «contactIds» (al menos uno). Solo prepara los pasos; no envía nada: las verificaciones (base legal, supresión, límites) se aplican en la cola y al marcar un paso como enviado. No admite prospectos perdidos, clientes o «No contactar».")]
    public Task<CallToolResult> EnrollLead(Guid leadId, EnrollRequest request, CancellationToken ct) =>
        Run(outreach.EnrollAsync(leadId, request, ct));

    [McpServerTool(Name = "cosecha_import_leads", Destructive = false, Idempotent = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/leads/import", Heavy = true)]
    [Description("Importa prospectos desde «rows» [{organization, website, email, name, roleTitle, phone, country, city, type}] (de 1 a 500) con «source» obligatorio (de dónde salió la lista), «defaultCountry» y «language». «basis» es la base legal de los correos (None, LegitimateInterest, Consent, Requested): solo la que la persona confirme. «checkMx» consulta DNS de los dominios (cuota externa, hasta 60). Use primero «dryRun»: true para ver el resultado por fila sin guardar nada; los duplicados y suprimidos se informan por fila.")]
    public Task<CallToolResult> ImportLeads(ImportRequest request, CancellationToken ct) =>
        Run(imports.RunAsync(request, ct));
}
