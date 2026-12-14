using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features.Reports;
using Pastel.Modules.Cosecha.Features.Settlements;

namespace Pastel.Modules.Cosecha.Agents;

internal sealed partial class CosechaTools
{
    [McpServerTool(Name = "cosecha_list_producer_balances", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.SettlementsRead, "GET /settlements/producers")]
    [Description("Lo que se debe a cada productor: total, pagado, saldo en colones, entregas pendientes y próxima fecha esperada de pago. «seasonId» (opcional) limita a una temporada. Solo entregas ya recibidas.")]
    public Task<CallToolResult> ListProducerBalances(Guid? seasonId = null, CancellationToken ct = default) =>
        RunValue(settlements.BalancesAsync(seasonId, ct));

    [McpServerTool(Name = "cosecha_get_producer_statement", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.SettlementsRead, "GET /settlements/producers/{producerId}")]
    [Description("Estado de cuenta de un productor: saldo, entregas con su monto y lo pagado, y sus últimos pagos (con su version, necesaria para anularlos). «seasonId» (opcional) limita a una temporada.")]
    public Task<CallToolResult> GetProducerStatement(Guid producerId, Guid? seasonId = null, CancellationToken ct = default) =>
        Run(settlements.StatementAsync(producerId, seasonId, ct));

    [McpServerTool(Name = "cosecha_register_payment", Destructive = false), CosechaTool(AgentScope.Write, CosechaPermissions.SettlementsManage, "POST /settlements/payments")]
    [Description("Registra un pago a un productor: «producerId», «paidOn» (no puede ser futura), «amountCrc» (colones), «method» (Cash, Sinpe o Transfer), «reference» y «note». Se aplica a las entregas recibidas más antiguas primero (o solo a «deliveryIds», también de la más antigua a la más nueva) y no puede exceder lo adeudado. No se edita: si hubo un error, se anula con cosecha_void_payment. Hágalo solo con los datos que dio la persona.")]
    public Task<CallToolResult> RegisterPayment(PaymentRequest request, CancellationToken ct) =>
        Run(settlements.RegisterAsync(request, ct));

    [McpServerTool(Name = "cosecha_void_payment", Destructive = true, Idempotent = true), CosechaTool(AgentScope.Delete, CosechaPermissions.SettlementsManage, "POST /settlements/payments/{id}/void")]
    [Description("ANULA un pago, con «reason» (obligatorio, máx. 500) y su «version». Lo anulado deja de contar en los saldos y no se puede reactivar: se registra otro pago.")]
    public Task<CallToolResult> VoidPayment(Guid paymentId, VoidPaymentRequest request, CancellationToken ct) =>
        Run(settlements.VoidAsync(paymentId, request, ct));

    // ───────────────────────────── Reportes ─────────────────────────────

    private const string ReportKinds = "«kind»: shipments, producers, buyers o season.";

    [McpServerTool(Name = "cosecha_get_report", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ReportsRead, "GET /reports/{kind}")]
    [Description("Reporte en filas y columnas (" + ReportKinds + " Incluye montos a productores y márgenes). Filtros opcionales: «seasonId» y «from»/«to» (AAAA-MM-DD).")]
    public Task<CallToolResult> GetReport(string kind, Guid? seasonId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        Run(reports.BuildAsync(kind, new ReportFilter(seasonId, from, to), ct));

    [McpServerTool(Name = "cosecha_export_report_csv", ReadOnly = true), CosechaTool(AgentScope.Read, CosechaPermissions.ReportsRead, "GET /reports/{kind}/csv")]
    [Description("El mismo reporte como archivo CSV para Excel (" + ReportKinds + " Separador «;», coma decimal y sin fórmulas inyectables), entregado como recurso incrustado.")]
    public async Task<CallToolResult> ExportReportCsv(string kind, Guid? seasonId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        var file = await reports.ExportCsvAsync(kind, new ReportFilter(seasonId, from, to), ct);
        return file.IsFailure ? AgentResults.Fail(file.Error) : AgentResults.File(file.Value.Content, "text/csv; charset=utf-8", file.Value.FileName);
    }
}
