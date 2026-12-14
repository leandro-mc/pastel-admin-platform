using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

/// <summary>
/// <c>/api/cosecha/market/*</c>: prospectos, importación, secuencias, muestras, cotizaciones, ferias, precios, kit y ruta. Lectura
/// con <c>market.read</c>; cambios con <c>market.manage</c>; el modelo de costos, con <c>catalog.manage</c>. Las rutas públicas
/// (<c>/api/cosecha/public/*</c>: kit y baja) son anónimas de forma explícita, con límite por IP y el token en una cabecera.
/// </summary>
internal static class MarketEndpoints
{
    public const string KitHeader = "X-Cosecha-Kit";
    public const string PublicReadLimit = "cosecha-public-read";
    public const string PublicWriteLimit = "cosecha-public-write";

    public static IServiceCollection AddCosechaMarket(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<MarketSettingsStore>();
        services.AddScoped<MarketContext>();
        services.AddScoped<LeadsHandler>();
        services.AddScoped<LeadImportHandler>();
        services.AddScoped<OutreachHandler>();
        services.AddScoped<SalesHandler>();
        services.AddScoped<MarketHandler>();
        services.AddScoped<KitHandler>();
        services.AddScoped<DnsLookup>();
        services.AddHttpClient(DnsLookup.ClientName, client =>
        {
            client.BaseAddress = new Uri(configuration["Cosecha:DnsResolverUrl"] is { Length: > 0 } url ? url : "https://cloudflare-dns.com/dns-query");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/dns-json");
            client.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(PublicReadLimit, context => PerIp(context, 60));
            options.AddPolicy(PublicWriteLimit, context => PerIp(context, 5));
        });
        return services;
    }

    public static void Map(IEndpointRouteBuilder api)
    {
        const string read = CosechaPermissions.MarketRead;
        const string manage = CosechaPermissions.MarketManage;
        var market = api.MapGroup("/market");

        market.MapGet("/dashboard", async (MarketHandler h, CancellationToken ct) => Results.Json(await h.DashboardAsync(ct))).RequirePermission(read);

        var leads = market.MapGroup("/leads");
        leads.MapGet("/", async (string? stage, LeadType? type, string? country, string? source, string? search, bool? includeClosed, string? sort, int? page, int? pageSize, LeadsHandler h, CancellationToken ct) =>
            Results.Json(await h.ListAsync(new LeadFilter(stage, type, country, source, search, includeClosed ?? false, sort), PageRequest.Normalize(page, pageSize), ct))).RequirePermission(read);
        leads.MapGet("/board", async (LeadsHandler h, CancellationToken ct) => Results.Json(await h.BoardAsync(ct))).RequirePermission(read);
        leads.MapGet("/{id:guid}", async (Guid id, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.GetAsync(id, ct)).ToResponse(http)).RequirePermission(read);
        leads.MapPost("/", async (LeadRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.CreateAsync(r, ct)).ToResponse(http, StatusCodes.Status201Created)).RequirePermission(manage);
        leads.MapPut("/{id:guid}", async (Guid id, LeadRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.UpdateAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPost("/{id:guid}/stage", async (Guid id, StageRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.SetStageAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPost("/{id:guid}/activities", async (Guid id, ActivityRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.AddActivityAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPost("/{id:guid}/contacts", async (Guid id, LeadContactRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.AddContactAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPut("/{id:guid}/contacts/{contactId:guid}", async (Guid id, Guid contactId, LeadContactRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) =>
            (await h.UpdateContactAsync(id, contactId, r, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPost("/{id:guid}/contacts/{contactId:guid}/forget", async (Guid id, Guid contactId, LeadsHandler h, HttpContext http, CancellationToken ct) =>
            (await h.ForgetContactAsync(id, contactId, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPost("/{id:guid}/convert", async (Guid id, VersionRequest r, LeadsHandler h, HttpContext http, CancellationToken ct) => (await h.ConvertAsync(id, r.Version, ct)).ToResponse(http))
            .RequirePermission(manage).RequirePermission(CosechaPermissions.BuyersManage);
        leads.MapPost("/{id:guid}/enroll", async (Guid id, EnrollRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.EnrollAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        leads.MapPost("/import", async (ImportRequest r, LeadImportHandler h, HttpContext http, CancellationToken ct) => (await h.RunAsync(r, ct)).ToResponse(http)).RequirePermission(manage);

        var outreach = market.MapGroup("/outreach");
        outreach.MapGet("/sequences", async (OutreachHandler h, CancellationToken ct) => Results.Json(await h.ListAsync(ct))).RequirePermission(read);
        outreach.MapPost("/sequences", async (SequenceRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.CreateAsync(r, ct)).ToResponse(http, StatusCodes.Status201Created)).RequirePermission(manage);
        outreach.MapPost("/sequences/standard", async (string? language, OutreachHandler h, HttpContext http, CancellationToken ct) =>
            (await h.CreateStandardAsync(language == "en" ? "en" : "es", ct)).ToResponse(http, StatusCodes.Status201Created)).RequirePermission(manage);
        outreach.MapPut("/sequences/{id:guid}", async (Guid id, SequenceRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.UpdateAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        outreach.MapGet("/queue", async (OutreachHandler h, HttpContext http, IOptions<PublicBaseUrlOptions> origin, CancellationToken ct) =>
            Results.Json(await h.QueueAsync(Origin(http, origin.Value), ct))).RequirePermission(read);
        outreach.MapPost("/enrollments/{id:guid}/step", async (Guid id, StepOutcomeRequest r, OutreachHandler h, HttpContext http, IOptions<PublicBaseUrlOptions> origin, CancellationToken ct) =>
            (await h.RecordAsync(id, r, Origin(http, origin.Value), ct)).ToResponse(http)).RequirePermission(manage);
        outreach.MapPost("/enrollments/{id:guid}/outcome", async (Guid id, OutcomeRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.OutcomeAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        outreach.MapGet("/sender", async (OutreachHandler h, CancellationToken ct) => Results.Json(await h.SenderAsync(ct))).RequirePermission(read);
        outreach.MapPut("/sender", async (SenderRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.SaveSenderAsync(r, ct)).ToResponse(http)).RequirePermission(manage);
        outreach.MapPost("/sender/check", async (OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.CheckDomainAsync(ct)).ToResponse(http)).RequirePermission(manage);
        outreach.MapPost("/sender/resume", async (OutreachHandler h, CancellationToken ct) => Results.Json(await h.ResumeAsync(ct))).RequirePermission(manage);
        outreach.MapGet("/suppressions", async (string? search, int? page, int? pageSize, OutreachHandler h, CancellationToken ct) =>
            Results.Json(await h.SuppressionsAsync(search, PageRequest.Normalize(page, pageSize), ct))).RequirePermission(read);
        outreach.MapPost("/suppressions", async (SuppressionRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.AddSuppressionAsync(r, ct)).ToResponse(http)).RequirePermission(manage);
        outreach.MapDelete("/suppressions/{id:guid}", async (Guid id, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.RemoveSuppressionAsync(id, ct)).ToResponse(http)).RequirePermission(manage);

        var samples = market.MapGroup("/samples");
        samples.MapGet("/", async (string? status, SalesHandler h, CancellationToken ct) => Results.Json(await h.SamplesAsync(status, ct))).RequirePermission(read);
        samples.MapPost("/", async (SampleRequest r, SalesHandler h, HttpContext http, CancellationToken ct) => (await h.CreateSampleAsync(r, ct)).ToResponse(http, StatusCodes.Status201Created)).RequirePermission(manage);
        samples.MapPut("/{id:guid}", async (Guid id, SampleUpdate r, SalesHandler h, HttpContext http, CancellationToken ct) => (await h.UpdateSampleAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);

        var quotes = market.MapGroup("/quotes");
        quotes.MapGet("/", async (string? status, int? page, int? pageSize, SalesHandler h, CancellationToken ct) => Results.Json(await h.QuotesAsync(status, PageRequest.Normalize(page, pageSize), ct))).RequirePermission(read);
        quotes.MapGet("/{id:guid}", async (Guid id, SalesHandler h, HttpContext http, CancellationToken ct) => (await h.QuoteAsync(id, ct)).ToResponse(http)).RequirePermission(read);
        quotes.MapGet("/{id:guid}/pdf", async (Guid id, KitHandler h, HttpContext http, CancellationToken ct) => Pdf(await h.QuotePdfAsync(id, ct), http, "cotizacion.pdf")).RequirePermission(read);
        quotes.MapPost("/", async (QuoteRequest r, SalesHandler h, HttpContext http, CancellationToken ct) => (await h.CreateQuoteAsync(r, ct)).ToResponse(http, StatusCodes.Status201Created)).RequirePermission(manage);
        quotes.MapPut("/{id:guid}", async (Guid id, QuoteRequest r, SalesHandler h, HttpContext http, CancellationToken ct) => (await h.UpdateQuoteAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        quotes.MapPost("/{id:guid}/status", async (Guid id, QuoteStatusRequest r, SalesHandler h, HttpContext http, CancellationToken ct) => (await h.SetQuoteStatusAsync(id, r, ct)).ToResponse(http))
            .RequirePermission(manage).RequirePermission(CosechaPermissions.OrdersManage);

        var fairs = market.MapGroup("/fairs");
        fairs.MapGet("/", async (MarketHandler h, CancellationToken ct) => Results.Json(await h.FairsAsync(ct))).RequirePermission(read);
        fairs.MapPost("/", async (FairRequest r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveFairAsync(null, r, ct)).ToResponse(http, StatusCodes.Status201Created)).RequirePermission(manage);
        fairs.MapPut("/{id:guid}", async (Guid id, FairRequest r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveFairAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);
        fairs.MapDelete("/{id:guid}", async (Guid id, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.DeleteFairAsync(id, ct)).ToResponse(http)).RequirePermission(manage);
        fairs.MapPost("/{id:guid}/capture", async (Guid id, CaptureRequest r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.CaptureAsync(id, r, ct)).ToResponse(http)).RequirePermission(manage);

        var prices = market.MapGroup("/prices");
        prices.MapGet("/", async (MarketHandler h, CancellationToken ct) => Results.Json(await h.PricesAsync(ct))).RequirePermission(read);
        prices.MapPost("/", async (PriceRequest r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.AddPriceAsync(r, ct)).ToResponse(http)).RequirePermission(manage);
        prices.MapDelete("/{id:guid}", async (Guid id, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.DeletePriceAsync(id, ct)).ToResponse(http)).RequirePermission(manage);

        var settings = market.MapGroup("/settings");
        settings.MapGet("/weights", async (MarketHandler h, CancellationToken ct) => { var (value, version) = await h.WeightsAsync(ct); return Results.Json(new { value, version }); }).RequirePermission(read);
        settings.MapPut("/weights", async (WeightsRequest r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveWeightsAsync(r, ct)).ToResponse(http)).RequirePermission(manage);
        settings.MapGet("/costs", async (MarketHandler h, CancellationToken ct) => Results.Json(await h.CostsAsync(ct))).RequirePermission(read);
        settings.MapPut("/costs", async (CostsRequest r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveCostsAsync(r, ct)).ToResponse(http)).RequirePermission(CosechaPermissions.CatalogManage);
        settings.MapGet("/roadmap", async (MarketHandler h, CancellationToken ct) => Results.Json(await h.RoadmapAsync(ct))).RequirePermission(read);
        settings.MapPut("/roadmap", async (ListRequest<RoadmapTask> r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveRoadmapAsync(r, ct)).ToResponse(http)).RequirePermission(manage);
        settings.MapGet("/sources", async (MarketHandler h, CancellationToken ct) => { var (items, version) = await h.SourcesAsync(ct); return Results.Json(new { items, version }); }).RequirePermission(read);
        settings.MapPut("/sources", async (ListRequest<SourceRecipe> r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveSourcesAsync(r, ct)).ToResponse(http)).RequirePermission(manage);
        settings.MapGet("/scripts", async (MarketHandler h, CancellationToken ct) => { var (items, version) = await h.ScriptsAsync(ct); return Results.Json(new { items, version }); }).RequirePermission(read);
        settings.MapPut("/scripts", async (ListRequest<CallScript> r, MarketHandler h, HttpContext http, CancellationToken ct) => (await h.SaveScriptsAsync(r, ct)).ToResponse(http)).RequirePermission(manage);

        var kit = market.MapGroup("/kit");
        kit.MapGet("/", async (KitHandler h, HttpContext http, IOptions<PublicBaseUrlOptions> origin, CancellationToken ct) => Results.Json(await h.AdminAsync(Origin(http, origin.Value), ct))).RequirePermission(read);
        kit.MapPut("/", async (KitSaveRequest r, KitHandler h, HttpContext http, IOptions<PublicBaseUrlOptions> origin, CancellationToken ct) =>
            (await h.SaveAsync(r, Origin(http, origin.Value), ct)).ToResponse(http)).RequirePermission(manage);
        kit.MapPost("/link", async (KitHandler h, HttpContext http, IOptions<PublicBaseUrlOptions> origin, CancellationToken ct) => Results.Json(await h.RegenerateAsync(Origin(http, origin.Value), ct))).RequirePermission(manage);
        kit.MapGet("/pdf", async (string? lang, KitHandler h, HttpContext http, IOptions<PublicBaseUrlOptions> origin, CancellationToken ct) =>
            Pdf(await h.KitPdfAsync(Origin(http, origin.Value), lang == "en" ? "en" : "es", ct), http, "kit-comercial.pdf")).RequirePermission(read);

        var open = api.MapGroup("/public");
        open.MapGet("/kit", async (KitHandler h, HttpContext http, CancellationToken ct) => (await h.PublicAsync(Header(http), ct)).ToResponse(http))
            .AllowAnonymousExplicit().RequireRateLimiting(PublicReadLimit);
        open.MapPost("/kit/requests", async (InboundRequest r, KitHandler h, HttpContext http, CancellationToken ct) => (await h.InboundAsync(Header(http), r, ct)).ToNoContent(http))
            .AllowAnonymousExplicit().RequireRateLimiting(PublicWriteLimit);
        open.MapPost("/unsubscribe", async (UnsubscribeRequest r, OutreachHandler h, HttpContext http, CancellationToken ct) => (await h.UnsubscribeAsync(r.Token, ct)).ToNoContent(http))
            .AllowAnonymousExplicit().RequireRateLimiting(PublicWriteLimit);
        open.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
            context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
    }

    private static IResult ToNoContent(this Result<bool> result, HttpContext http) =>
        result.IsFailure ? PastelProblem.From(result.Error, http) : Results.NoContent();

    private static IResult Pdf(Result<byte[]> result, HttpContext http, string name)
    {
        if (result.IsFailure)
        {
            return PastelProblem.From(result.Error, http);
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.File(result.Value, "application/pdf", name);
    }

    private static string? Header(HttpContext http) => http.Request.Headers[KitHeader].FirstOrDefault();

    /// <summary>Origen público para los enlaces que salen de la app (kit, baja): <c>App:PublicBaseUrl</c> o el de la petición.</summary>
    internal static string Origin(HttpContext http, PublicBaseUrlOptions options) =>
        options.BaseUri is { } uri ? uri.GetLeftPart(UriPartial.Authority) : $"{http.Request.Scheme}://{http.Request.Host}";

    private static RateLimitPartition<string> PerIp(HttpContext context, int permitsPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            (context.Connection.RemoteIpAddress?.ToString() ?? "unknown") + ":cosecha:" + permitsPerMinute,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true });
}

internal sealed record VersionRequest(uint Version);

internal sealed record UnsubscribeRequest(string? Token);
