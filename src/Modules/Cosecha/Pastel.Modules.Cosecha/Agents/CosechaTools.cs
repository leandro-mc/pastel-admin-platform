using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Features;
using Pastel.Modules.Cosecha.Features.Buyers;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.Modules.Cosecha.Features.Orders;
using Pastel.Modules.Cosecha.Features.Policy;
using Pastel.Modules.Cosecha.Features.Producers;
using Pastel.Modules.Cosecha.Features.Products;
using Pastel.Modules.Cosecha.Features.Reports;
using Pastel.Modules.Cosecha.Features.Seasons;
using Pastel.Modules.Cosecha.Features.Settlements;
using Pastel.Modules.Cosecha.Features.Shipments;
using Pastel.Modules.Cosecha.Features.Today;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;
using Npgsql;
using SharedResult = Pastel.SharedKernel.Result;

namespace Pastel.Modules.Cosecha.Agents;

/// <summary>
/// Herramientas MCP de Cosecha, una por endpoint autenticado de la API web (cada una declara cuál en <see cref="CosechaToolAttribute"/>).
/// Son envolturas delgadas: llaman al mismo manejador, con las mismas validaciones, reglas de estado y control de concurrencia, y la
/// persona sale siempre de la cuenta que autorizó al agente (<c>sub</c> del token), nunca de un argumento. El nivel y el permiso
/// exacto de cada herramienta los hace cumplir <see cref="AgentGateway"/> en cada llamada. Se divide por áreas en archivos parciales.
/// Deliberadamente NO se exponen: las rutas anónimas (kit público, formulario entrante y baja de correo), y la vinculación de una
/// cuenta de usuario a un comprador o productor (administración de acceso: <see cref="BuyerInput"/> y <see cref="ProducerInput"/>
/// no la tienen y las ediciones conservan la que ya existe).
/// </summary>
[McpServerToolType]
internal sealed partial class CosechaTools(
    ProductsHandler products,
    SeasonsHandler seasons,
    PolicyHandler policy,
    ProducersHandler producers,
    BuyersHandler buyers,
    OrdersHandler orders,
    MyOrdersHandler myOrders,
    ShipmentsHandler shipments,
    AllocationHandler allocation,
    ReceptionHandler reception,
    SettlementsHandler settlements,
    ReportsHandler reports,
    TodayHandler today,
    LeadsHandler leads,
    LeadImportHandler imports,
    OutreachHandler outreach,
    SalesHandler sales,
    MarketHandler market,
    KitHandler kit,
    ICurrentUser currentUser,
    IHttpContextAccessor http,
    IOptions<PublicBaseUrlOptions> publicBase)
{
    private const string VersionNote = "Para editar, «version» es la del último dato leído (0 al crear).";

    /// <summary>Origen de los enlaces que salen de la app (kit, baja de correo): el mismo cálculo que la API web.</summary>
    private string Origin() => MarketEndpoints.Origin(http.HttpContext!, publicBase.Value);

    /// <summary>
    /// Segundo permiso de las rutas que la web protege con dos (convertir un prospecto, aceptar una cotización). El nivel ya exigió
    /// el primero; este se consulta en vivo igual que en cada llamada, para que el agente nunca pueda más que su persona.
    /// </summary>
    private async Task<CallToolResult?> LackingAsync(string permission, CancellationToken ct) =>
        await currentUser.HasPermissionAsync(permission, ct)
            ? null
            : AgentResults.Denied("agents.permission.missing", "La cuenta que autorizó a este agente no tiene permiso para esta acción en Cosecha.");

    private static CallToolResult Done(Result<bool> result, string message) =>
        result.IsFailure ? AgentResults.Fail(result.Error) : AgentResults.Ok(new { ok = true, message });

    // Las herramientas que guardan pasan por aquí. En la web, la versión desfasada (409) y el valor duplicado los traduce el manejador
    // global de excepciones; el guardián de agentes solo conoce un fallo genérico, que no le diría al agente que debe releer. Se traducen
    // igual que en la web (mismo código); cualquier otra excepción sigue su camino (registro y aviso genérico), sin pila ni SQL.

    private static Task<CallToolResult> Run<T>(Task<Result<T>> call) => Guard(async () => AgentResults.From(await call));

    private static Task<CallToolResult> RunPlain(Task<SharedResult> call, string message) => Guard(async () => AgentResults.From(await call, message));

    private static Task<CallToolResult> RunDone(Task<Result<bool>> call, string message) => Guard(async () => Done(await call, message));

    private static Task<CallToolResult> RunValue<T>(Task<T> call) => Guard(async () => AgentResults.Ok(await call));

    private static async Task<CallToolResult> Guard(Func<Task<CallToolResult>> body)
    {
        try
        {
            return await body();
        }
        catch (DbUpdateConcurrencyException)
        {
            return AgentResults.Fail(PlatformErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation)
        {
            foreach (var (fragment, field, message) in CosechaUniqueViolations.Entries)
            {
                if (violation.ConstraintName?.Contains(fragment, StringComparison.OrdinalIgnoreCase) == true)
                {
                    return AgentResults.Fail(Error.Conflict(PlatformErrors.Duplicate.Code, message, new Dictionary<string, string[]> { [field] = [message] }));
                }
            }

            return AgentResults.Fail(PlatformErrors.Duplicate);
        }
    }
}

/// <summary>
/// Datos de un comprador tal como los edita el agente: los de <see cref="BuyerRequest"/> sin <c>userId</c>. Vincular la cuenta de
/// un comprador decide quién ve sus pedidos (administración de acceso) y no se maneja desde un agente.
/// </summary>
internal sealed record BuyerInput(
    string? Name, string? Address, string? Zone, decimal? Latitude, decimal? Longitude, string? MapUrl, string? DeliveryConditions, string? Notes,
    IReadOnlyList<ContactInput>? Contacts, uint Version)
{
    public BuyerRequest ToRequest(Guid? linkedUserId) =>
        new(Name, Address, Zone, Latitude, Longitude, MapUrl, DeliveryConditions, Notes, linkedUserId, Contacts, Version);
}

/// <summary>Datos de un productor tal como los edita el agente: los de <see cref="ProducerRequest"/> sin <c>userId</c> (ver <see cref="BuyerInput"/>).</summary>
internal sealed record ProducerInput(
    string? Name, string? PickupPoint, decimal? Latitude, decimal? Longitude, string? MapUrl, string? Notes, IReadOnlyList<PhoneInput>? Phones, uint Version)
{
    public ProducerRequest ToRequest(Guid? linkedUserId) => new(Name, PickupPoint, Latitude, Longitude, MapUrl, Notes, linkedUserId, Phones, Version);
}
