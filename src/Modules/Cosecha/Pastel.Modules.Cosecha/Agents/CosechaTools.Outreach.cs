using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    [McpServerTool(Name = "cosecha_list_sequences", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/outreach/sequences")]
    [Description("Secuencias de contacto (pasos con su espera, canal y plantilla), idioma, si están activas y cuántos prospectos hay inscritos.")]
    public Task<CallToolResult> ListSequences(CancellationToken ct) =>
        RunValue(outreach.ListAsync(ct));

    [McpServerTool(Name = "cosecha_create_sequence", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/outreach/sequences")]
    [Description("Crea una secuencia: «name», «language» (es o en), «isActive» y «steps» (hasta 8; cada paso con su día, canal y plantilla).")]
    public Task<CallToolResult> CreateSequence(SequenceRequest request, CancellationToken ct) =>
        Run(outreach.CreateAsync(request, ct));

    [McpServerTool(Name = "cosecha_create_standard_sequence", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/outreach/sequences/standard")]
    [Description("Crea la secuencia estándar de cuatro pasos de la app en «language» (es por defecto, o en), lista para ajustar.")]
    public Task<CallToolResult> CreateStandardSequence(string? language = null, CancellationToken ct = default) =>
        Run(outreach.CreateStandardAsync(language == "en" ? "en" : "es", ct));

    [McpServerTool(Name = "cosecha_update_sequence", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/outreach/sequences/{id}")]
    [Description("Reemplaza una secuencia (envíe todos sus pasos; lea antes con cosecha_list_sequences). No se pueden cambiar el número de pasos ni sus días mientras haya inscripciones activas. " + VersionNote)]
    public Task<CallToolResult> UpdateSequence(Guid sequenceId, SequenceRequest request, CancellationToken ct) =>
        Run(outreach.UpdateAsync(sequenceId, request, ct));

    [McpServerTool(Name = "cosecha_get_outreach_queue", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/outreach/queue")]
    [Description("Cola de hoy: los pasos que tocan, con el mensaje ya redactado (enlace de baja incluido) y las verificaciones que los frenan (sin base legal, suprimido, sin dirección física, límite diario, pausa por rebotes). La app NO envía correos: la persona los envía desde su propio correo y luego los marca. Contiene datos de contacto.")]
    public Task<CallToolResult> GetOutreachQueue(CancellationToken ct) =>
        RunValue(outreach.QueueAsync(Origin(), ct));

    [McpServerTool(Name = "cosecha_record_outreach_step", Idempotent = false, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/outreach/enrollments/{id}/step")]
    [Description("Marca el resultado de un paso de la cola: «step» (índice del paso que toca, desde 0) y «outcome»: Sent u omitido (Skipped) avanzan la secuencia; Bounced, Replied, Unsubscribed o Complaint la detienen. Marque «Sent» SOLO cuando la persona confirme que ya lo envió; esta herramienta no envía nada y se rechaza si una verificación (base legal, supresión, límite) lo bloquea.")]
    public Task<CallToolResult> RecordOutreachStep(Guid enrollmentId, StepOutcomeRequest request, CancellationToken ct) =>
        RunDone(outreach.RecordAsync(enrollmentId, request, Origin(), ct), "Paso registrado.");

    [McpServerTool(Name = "cosecha_record_outreach_outcome", Idempotent = false, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/outreach/enrollments/{id}/outcome")]
    [Description("Registra el resultado de una inscripción completa (por ejemplo «Replied» cuando el contacto responde, que detiene la secuencia) con una «note» opcional.")]
    public Task<CallToolResult> RecordOutreachOutcome(Guid enrollmentId, OutcomeRequest request, CancellationToken ct) =>
        RunDone(outreach.OutcomeAsync(enrollmentId, request, ct), "Resultado registrado.");

    [McpServerTool(Name = "cosecha_get_sender", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/outreach/sender")]
    [Description("Remitente de los correos: nombre, correo, organización, dirección física, selector DKIM, estado de las verificaciones de dominio (SPF, DKIM, DMARC), métricas de envío y si la cola está en pausa por rebotes o quejas.")]
    public Task<CallToolResult> GetSender(CancellationToken ct) =>
        RunValue(outreach.SenderAsync(ct));

    [McpServerTool(Name = "cosecha_save_sender", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "PUT /market/outreach/sender")]
    [Description("Guarda el remitente: «name», «email», «organization», «physicalAddress» (obligatoria por ley en los correos de prospección) y «dkimSelector». Datos que da la persona; no los invente. " + VersionNote)]
    public Task<CallToolResult> SaveSender(SenderRequest request, CancellationToken ct) =>
        Run(outreach.SaveSenderAsync(request, ct));

    [McpServerTool(Name = "cosecha_check_sender_domain", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/outreach/sender/check", Heavy = true)]
    [Description("Verifica por DNS el dominio del remitente guardado (SPF, DKIM con su selector y DMARC) y guarda el resultado. Solo consulta el dominio ya guardado, con el mismo resolutor fijo de la web. Consume cuota externa.")]
    public Task<CallToolResult> CheckSenderDomain(CancellationToken ct) =>
        Run(outreach.CheckDomainAsync(ct));

    [McpServerTool(Name = "cosecha_resume_sending", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.MarketManage, "POST /market/outreach/sender/resume")]
    [Description("REANUDA la cola tras una pausa automática por rebotes o quejas: las tasas vuelven a contarse desde ahora. Hágalo solo si la persona depuró la lista; sin ese freno se pierde la protección de la reputación del remitente.")]
    public Task<CallToolResult> ResumeSending(CancellationToken ct) =>
        RunValue(outreach.ResumeAsync(ct));

    [McpServerTool(Name = "cosecha_list_suppressions", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.MarketRead, "GET /market/outreach/suppressions")]
    [Description("Lista de supresión (correos y dominios a los que no se escribe) con el motivo: bajas, rebotes, quejas, no contactar y olvidados. «search» opcional. Paginado.")]
    public Task<CallToolResult> ListSuppressions(string? search = null, int? page = null, int? pageSize = null, CancellationToken ct = default) =>
        RunValue(outreach.SuppressionsAsync(search, PageRequest.Normalize(page, pageSize), ct));

    [McpServerTool(Name = "cosecha_add_suppression", Idempotent = true, Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.MarketManage, "POST /market/outreach/suppressions")]
    [Description("Agrega un correo o un @dominio («value») a la lista de supresión, con «note». Detiene sus secuencias activas.")]
    public Task<CallToolResult> AddSuppression(SuppressionRequest request, CancellationToken ct) =>
        Run(outreach.AddSuppressionAsync(request, ct));

    [McpServerTool(Name = "cosecha_remove_suppression", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.MarketManage, "DELETE /market/outreach/suppressions/{id}")]
    [Description("QUITA una entrada manual («No contactar») de la lista de supresión: esa dirección podría volver a recibir mensajes. Las bajas, rebotes, quejas y personas olvidadas no se pueden quitar.")]
    public Task<CallToolResult> RemoveSuppression(Guid suppressionId, CancellationToken ct) =>
        RunDone(outreach.RemoveSuppressionAsync(suppressionId, ct), "Supresión quitada.");
}
