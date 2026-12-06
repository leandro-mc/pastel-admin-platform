using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record ChecklistItem(string Text, bool Done);

internal sealed record FairRequest(
    string? Name, string? City, string? Country, DateOnly? StartsOn, DateOnly? EndsOn, string? Url, string? Notes, IReadOnlyList<ChecklistItem>? Checklist, uint Version);

internal sealed record FairDto(
    Guid Id, string Name, string? City, string Country, DateOnly StartsOn, DateOnly EndsOn, string? Url, string? Notes, IReadOnlyList<ChecklistItem> Checklist,
    int LeadsCaptured, uint Version);

internal sealed record CaptureRequest(string? Organization, string? Name, string? Email, string? Phone, string? Country, string? Type, string? Notes, bool Consent);

internal sealed record PriceRequest(DateOnly? ObservedOn, string? Channel, string? Place, string? Currency, decimal? PricePerKg, string? Source, string? Notes);

internal sealed record PriceDto(Guid Id, DateOnly ObservedOn, string Channel, string? Place, string Currency, decimal PricePerKg, string? Source, string? Notes);

internal sealed record PriceStat(string Channel, string Currency, int Count, decimal Min, decimal Max, decimal Average, decimal Last);

internal sealed record PricesDto(IReadOnlyList<PriceDto> Items, IReadOnlyList<PriceStat> Stats);

internal sealed record WeightsRequest(int Type, int Volume, int Season, int Requirements, int Channel, int Interest, uint Version);

internal sealed record CostsDto(CostModel Model, CostResult? Result, uint Version);

internal sealed record CostsRequest(
    decimal? ProducerPricePerKg, decimal? PackagingPerKg, decimal? FreightPerKg, decimal? ColdPerKg, decimal? OtherPerKg, decimal? ShrinkPct,
    decimal? ManagementPct, decimal? ClaimsFundPct, decimal? MarginPct, decimal? ExchangeRate, uint Version);

internal sealed record RoadmapDto(IReadOnlyList<RoadmapTask> Tasks, int CompletedPhases, int TargetRung, IReadOnlyDictionary<string, string> Requirements, IReadOnlyList<RoadmapSignal> Signals, uint Version);

internal sealed record RoadmapSignal(string TaskId, string Text, bool Met);

internal sealed record ListRequest<T>(IReadOnlyList<T>? Items, uint Version);

internal sealed record StageCount(LeadStage Stage, int Count);

internal sealed record Conversion(string Key, int Leads, int Replied, int Clients);

internal sealed record MarketAction(string Kind, string Title, string? Detail, DateOnly? DueOn, Guid? LeadId, Guid? ItemId, bool Overdue);

internal sealed record MarketDashboard(
    DateOnly Today, int Active, int Inbound30, int Clients, decimal ReplyRate, int SamplesOut, int SamplesFollowUp, int QuotesOpen, decimal QuotesOpenCrc,
    int OutreachDue, IReadOnlyList<StageCount> Stages, IReadOnlyList<StageCount> Funnel, IReadOnlyList<Conversion> BySource, IReadOnlyList<Conversion> ByType,
    IReadOnlyList<MarketAction> Actions, int TargetRung, int RoadmapDone, int RoadmapTotal, bool KitPublished);

/// <summary>Ferias, precios observados, configuración de Mercado, ruta de arranque y tablero.</summary>
internal sealed class MarketHandler(CosechaDbContext db, Stamper stamper, MarketContext market, MarketSettingsStore settings, LeadsHandler leads)
{
    private static readonly string[] DefaultChecklist =
    [
        "Kit comercial impreso con su código QR",
        "Muestras para degustar y bolsas para llevar",
        "Fichas de producto en español e inglés",
        "Lista de compradores a visitar en la feria",
        "Formulario de captura listo en el teléfono",
        "Precios mínimos y condiciones definidos",
    ];

    private static readonly LeadStage[] Pipeline =
        [LeadStage.New, LeadStage.Researched, LeadStage.Contacted, LeadStage.Replied, LeadStage.Sample, LeadStage.Quoted, LeadStage.Negotiation, LeadStage.Client];

    // ------------------------------------------------------------------ ferias

    public async Task<IReadOnlyList<FairDto>> FairsAsync(CancellationToken ct)
    {
        var fairs = await db.FairEvents.AsNoTracking().OrderBy(f => f.StartsOn).ToListAsync(ct);
        var counts = await db.Leads.AsNoTracking().Where(l => l.FairEventId != null).GroupBy(l => l.FairEventId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return fairs.Select(f => ToDto(f, counts.FirstOrDefault(c => c.Key == f.Id)?.Count ?? 0)).ToList();
    }

    public async Task<Result<FairDto>> SaveFairAsync(Guid? id, FairRequest request, CancellationToken ct)
    {
        var errors = new FieldErrors();
        var name = errors.RequiredText("name", request.Name, 2, 150);
        var country = LeadImportHandler.ParseCountry(request.Country);
        if (country is null)
        {
            errors.Add("country", "Elija el país.");
        }

        var starts = errors.RequiredDate("startsOn", request.StartsOn);
        var ends = request.EndsOn ?? starts;
        if (starts is not null && ends < starts)
        {
            errors.Add("endsOn", "Termina el mismo día o después de empezar.");
        }

        var checklist = (request.Checklist ?? DefaultChecklist.Select(t => new ChecklistItem(t, false)).ToList())
            .Where(i => Texts.Clean(i.Text) is not null).Take(30).Select(i => i with { Text = Texts.Truncate(i.Text.Trim(), 200) }).ToList();
        var city = errors.OptionalText("city", request.City, 100);
        var url = errors.OptionalHttpUrl("url", request.Url, 300);
        var notes = errors.OptionalText("notes", request.Notes, 1000);
        if (errors.Any)
        {
            return errors.ToError("cosecha.fair.invalid");
        }

        FairEvent fair;
        if (id is { } existing)
        {
            var found = await db.FairEvents.FirstOrDefaultAsync(f => f.Id == existing, ct);
            if (found is null)
            {
                return CosechaErrors.NotFound;
            }

            fair = found;
            db.Expect(fair, request.Version);
            stamper.Updated(fair);
        }
        else
        {
            fair = stamper.Created(new FairEvent { Name = string.Empty, Country = country!, ChecklistJson = "[]" });
            db.FairEvents.Add(fair);
        }

        fair.Name = name!;
        fair.City = city;
        fair.Country = country!;
        fair.StartsOn = starts!.Value;
        fair.EndsOn = ends!.Value;
        fair.Url = url;
        fair.Notes = notes;
        fair.ChecklistJson = JsonSerializer.Serialize(checklist, MarketSettingsStore.Json);
        await db.SaveChangesAsync(ct);
        return (await FairsAsync(ct)).First(f => f.Id == fair.Id);
    }

    public async Task<Result<bool>> DeleteFairAsync(Guid id, CancellationToken ct)
    {
        var deleted = await db.FairEvents.Where(f => f.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? CosechaErrors.NotFound : true;
    }

    /// <summary>Captura rápida en el stand: crea el prospecto con la feria como fuente, o suma el contacto si ya existía.</summary>
    public async Task<Result<LeadDetail>> CaptureAsync(Guid fairId, CaptureRequest request, CancellationToken ct)
    {
        var fair = await db.FairEvents.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fairId, ct);
        if (fair is null)
        {
            return CosechaErrors.NotFound;
        }

        var basis = request.Consent ? ContactBasis.Consent : ContactBasis.LegitimateInterest;
        var contact = new LeadContactRequest(request.Name, null, request.Email, request.Phone, basis, basis, request.Consent ? ContactBasis.Consent : ContactBasis.None, $"Feria: {fair.Name}", true);
        var errors = new FieldErrors();
        var organization = errors.RequiredText("organization", request.Organization, 2, 150);
        LeadsHandler.ParseContacts(errors, [contact], allowEmpty: false);
        if (errors.Any)
        {
            return errors.ToError("cosecha.lead.invalid");
        }

        var normalized = Texts.Normalize(organization!);
        var existing = await db.Leads.FirstOrDefaultAsync(l => l.NormalizedName == normalized, ct);
        if (existing is not null)
        {
            var added = await leads.AddContactAsync(existing.Id, contact, ct);
            if (added.IsSuccess)
            {
                market.Log(existing.Id, ActivityKind.Meeting, $"Lo conocimos en {fair.Name}. {Texts.Clean(request.Notes)}".Trim(), MarketChannel.Visit);
                await db.SaveChangesAsync(ct);
            }

            return added.IsFailure ? added.Error : await leads.GetAsync(existing.Id, ct);
        }

        var created = await leads.CreateAsync(
            new LeadRequest(organization, LeadImportHandler.ParseType(request.Type) ?? LeadType.Other, LeadImportHandler.ParseCountry(request.Country) ?? fair.Country, fair.City, null,
                null, fair.Name, null, null, null, null, null, "Escribirle después de la feria", fair.EndsOn.AddDays(2), null, request.Notes, [contact], 0),
            ct);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var lead = await db.Leads.FirstAsync(l => l.Id == created.Value.Id, ct);
        lead.FairEventId = fair.Id;
        market.Log(lead.Id, ActivityKind.Meeting, $"Lo conocimos en {fair.Name}.", MarketChannel.Visit);
        await db.SaveChangesAsync(ct);
        return await leads.GetAsync(lead.Id, ct);
    }

    // ------------------------------------------------------------------ precios

    public async Task<PricesDto> PricesAsync(CancellationToken ct)
    {
        var since = market.Today.AddDays(-365);
        var rows = await db.PriceObservations.AsNoTracking().Where(p => p.ObservedOn >= since).OrderByDescending(p => p.ObservedOn).ThenByDescending(p => p.CreatedAt).ToListAsync(ct);
        var stats = rows.GroupBy(p => new { p.Channel, p.Currency })
            .Select(g => new PriceStat(g.Key.Channel, g.Key.Currency, g.Count(), g.Min(p => p.PricePerKg), g.Max(p => p.PricePerKg), Math.Round(g.Average(p => p.PricePerKg), 2), g.First().PricePerKg))
            .OrderBy(s => s.Channel).ToList();
        return new PricesDto(rows.Select(p => new PriceDto(p.Id, p.ObservedOn, p.Channel, p.Place, p.Currency, p.PricePerKg, p.Source, p.Notes)).ToList(), stats);
    }

    public async Task<Result<PricesDto>> AddPriceAsync(PriceRequest request, CancellationToken ct)
    {
        var errors = new FieldErrors();
        var channel = errors.RequiredText("channel", request.Channel, 2, 60);
        var currency = Texts.Clean(request.Currency)?.ToUpperInvariant() ?? "CRC";
        if (currency is not ("CRC" or "USD"))
        {
            errors.Add("currency", "La moneda es colones o dólares.");
        }

        var price = errors.RequiredDecimal("pricePerKg", request.PricePerKg, 0.01m, 10_000_000);
        var observed = request.ObservedOn ?? market.Today;
        if (observed > market.Today)
        {
            errors.Add("observedOn", "La fecha no puede ser futura.");
        }

        var place = errors.OptionalText("place", request.Place, 120);
        var source = errors.OptionalText("source", request.Source, 150);
        var notes = errors.OptionalText("notes", request.Notes, 500);
        if (errors.Any)
        {
            return errors.ToError("cosecha.price.invalid");
        }

        db.PriceObservations.Add(new PriceObservation
        {
            ObservedOn = observed,
            Channel = channel!,
            Place = place,
            Currency = currency,
            PricePerKg = price!.Value,
            Source = source,
            Notes = notes,
            CreatedAt = stamper.Now,
            CreatedBy = stamper.UserId,
        });
        await db.SaveChangesAsync(ct);
        return await PricesAsync(ct);
    }

    public async Task<Result<PricesDto>> DeletePriceAsync(Guid id, CancellationToken ct)
    {
        var deleted = await db.PriceObservations.Where(p => p.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? CosechaErrors.NotFound : await PricesAsync(ct);
    }

    // ------------------------------------------------------------------ configuración

    public async Task<(ScoreWeights Value, uint Version)> WeightsAsync(CancellationToken ct) =>
        await settings.GetVersionedAsync(MarketSettingsStore.Weights, () => new ScoreWeights(), ct);

    public async Task<Result<bool>> SaveWeightsAsync(WeightsRequest request, CancellationToken ct)
    {
        int[] values = [request.Type, request.Volume, request.Season, request.Requirements, request.Channel, request.Interest];
        if (values.Any(v => v is < 0 or > 100) || values.Sum() == 0)
        {
            return Error.Validation("cosecha.market.weights_invalid", "Cada peso va de 0 a 100 y al menos uno debe ser mayor que cero.");
        }

        await settings.SaveAsync(MarketSettingsStore.Weights, new ScoreWeights(request.Type, request.Volume, request.Season, request.Requirements, request.Channel, request.Interest), request.Version, ct);
        return true;
    }

    public async Task<CostsDto> CostsAsync(CancellationToken ct)
    {
        var (model, version) = await settings.GetVersionedAsync(MarketSettingsStore.Costs, () => new CostModel(), ct);
        return new CostsDto(model, Costing.Compute(model), version);
    }

    public async Task<Result<CostsDto>> SaveCostsAsync(CostsRequest request, CancellationToken ct)
    {
        var errors = new FieldErrors();
        var model = new CostModel(
            errors.OptionalDecimal("producerPricePerKg", request.ProducerPricePerKg, 0, 1_000_000),
            errors.OptionalDecimal("packagingPerKg", request.PackagingPerKg, 0, 1_000_000),
            errors.OptionalDecimal("freightPerKg", request.FreightPerKg, 0, 1_000_000),
            errors.OptionalDecimal("coldPerKg", request.ColdPerKg, 0, 1_000_000),
            errors.OptionalDecimal("otherPerKg", request.OtherPerKg, 0, 1_000_000),
            errors.OptionalDecimal("shrinkPct", request.ShrinkPct, 0, 60),
            errors.OptionalDecimal("managementPct", request.ManagementPct, 0, 60),
            errors.OptionalDecimal("claimsFundPct", request.ClaimsFundPct, 0, 60),
            errors.OptionalDecimal("marginPct", request.MarginPct, 0, 60),
            errors.OptionalDecimal("exchangeRate", request.ExchangeRate, 1, 10_000));
        if ((model.ManagementPct ?? 0) + (model.ClaimsFundPct ?? 0) + (model.MarginPct ?? 0) >= 90)
        {
            errors.Add("marginPct", "Gestión, fondo y margen juntos deben sumar menos de 90 %.");
        }

        if (errors.Any)
        {
            return errors.ToError("cosecha.market.costs_invalid");
        }

        await settings.SaveAsync(MarketSettingsStore.Costs, model, request.Version, ct);
        return await CostsAsync(ct);
    }

    public async Task<RoadmapDto> RoadmapAsync(CancellationToken ct)
    {
        var (tasks, version) = await settings.GetVersionedAsync(MarketSettingsStore.Roadmap, () => MarketDefaults.Roadmap, ct);
        var phases = MarketContext.CompletedPhases(tasks);
        var leadsCount = await db.Leads.CountAsync(ct);
        var calls = await db.LeadActivities.CountAsync(a => a.Kind == ActivityKind.Call, ct);
        var samples = await db.Samples.CountAsync(s => s.Status != SampleStatus.Cancelled, ct);
        var feedback = await db.Samples.CountAsync(s => s.Status == SampleStatus.Feedback, ct);
        var clients = await db.Leads.CountAsync(l => l.Stage == LeadStage.Client, ct);
        var producers = await db.ProducerCapacities.Select(c => c.ProducerId).Distinct().CountAsync(ct);
        var kit = await settings.KitAsync(ct);
        var costs = Costing.Compute(await settings.CostsAsync(ct)) is not null;
        IReadOnlyList<RoadmapSignal> signals =
        [
            new("a2", $"Productores con capacidad registrada: {producers}.", producers > 0),
            new("a3", costs ? "Precio mínimo calculado." : "Falta completar el modelo de costos.", costs),
            new("a6", kit.Published ? "Kit publicado." : "El kit todavía no está publicado.", kit.Published),
            new("b1", $"Prospectos registrados: {leadsCount} de 30.", leadsCount >= 30),
            new("b2", $"Llamadas registradas: {calls}.", calls > 0),
            new("b3", $"Muestras registradas: {samples}.", samples > 0),
            new("b4", $"Clientes ganados desde Mercado: {clients}.", clients > 0),
            new("b5", $"Opiniones de muestras: {feedback}.", feedback > 0),
        ];
        return new RoadmapDto(tasks, phases, MarketLadder.TargetRung(phases), RequirementCatalog.Labels, signals, version);
    }

    public async Task<Result<RoadmapDto>> SaveRoadmapAsync(ListRequest<RoadmapTask> request, CancellationToken ct)
    {
        var items = request.Items ?? [];
        var errors = new FieldErrors();
        if (items.Count is 0 or > 60)
        {
            errors.Add("items", "La ruta debe tener entre 1 y 60 tareas.");
        }

        var clean = new List<RoadmapTask>();
        foreach (var (task, i) in items.Select((t, i) => (t, i)))
        {
            var title = errors.RequiredText($"items[{i}].title", task.Title, 3, 150);
            if (task.Phase is not ("A" or "B" or "C" or "D" or "E"))
            {
                errors.Add($"items[{i}].phase", "La fase va de A a E.");
            }

            if (task.Gives is not null && !RequirementCatalog.Labels.ContainsKey(task.Gives))
            {
                errors.Add($"items[{i}].gives", "Requisito desconocido.");
            }

            clean.Add(new RoadmapTask(
                Texts.Clean(task.Id) is { } id ? Texts.Truncate(id, 20) : $"t{i}", task.Phase, title ?? string.Empty,
                Texts.Truncate(task.Why?.Trim() ?? string.Empty, 500), Texts.Truncate(task.How?.Trim() ?? string.Empty, 500), task.Gives, task.Done));
        }

        if (errors.Any)
        {
            return errors.ToError("cosecha.market.roadmap_invalid");
        }

        await settings.SaveAsync(MarketSettingsStore.Roadmap, clean, request.Version, ct);
        return await RoadmapAsync(ct);
    }

    public async Task<(IReadOnlyList<SourceRecipe> Items, uint Version)> SourcesAsync(CancellationToken ct) =>
        await settings.GetVersionedAsync(MarketSettingsStore.Sources, () => MarketDefaults.Sources, ct);

    public async Task<Result<bool>> SaveSourcesAsync(ListRequest<SourceRecipe> request, CancellationToken ct)
    {
        var items = (request.Items ?? []).Take(40).Select((s, i) => new SourceRecipe(
            Texts.Clean(s.Id) ?? $"f{i}", Texts.Truncate(s.Title?.Trim() ?? string.Empty, 120), Texts.Truncate(s.Steps?.Trim() ?? string.Empty, 1000),
            Texts.Clean(s.Example) is { } e ? Texts.Truncate(e, 200) : null, Texts.Truncate(s.DataToKeep?.Trim() ?? string.Empty, 300), Texts.Truncate(s.LegalBasis?.Trim() ?? string.Empty, 300))).ToList();
        if (items.Any(s => s.Title.Length < 3 || s.Steps.Length < 3))
        {
            return Error.Validation("cosecha.market.sources_invalid", "Cada fuente necesita título y pasos.");
        }

        await settings.SaveAsync(MarketSettingsStore.Sources, items, request.Version, ct);
        return true;
    }

    public async Task<(IReadOnlyList<CallScript> Items, uint Version)> ScriptsAsync(CancellationToken ct) =>
        await settings.GetVersionedAsync(MarketSettingsStore.Scripts, () => MarketDefaults.Scripts, ct);

    public async Task<Result<bool>> SaveScriptsAsync(ListRequest<CallScript> request, CancellationToken ct)
    {
        var items = (request.Items ?? []).Take(20).Select((s, i) => new CallScript(
            Texts.Clean(s.Id) ?? $"g{i}", Texts.Truncate(s.Title?.Trim() ?? string.Empty, 100), s.Language is "en" ? "en" : "es", Texts.Truncate(s.Body?.Trim() ?? string.Empty, 3000))).ToList();
        if (items.Any(s => s.Title.Length < 3 || s.Body.Length < 10))
        {
            return Error.Validation("cosecha.market.scripts_invalid", "Cada guion necesita título y texto.");
        }

        await settings.SaveAsync(MarketSettingsStore.Scripts, items, request.Version, ct);
        return true;
    }

    // ------------------------------------------------------------------ tablero

    public async Task<MarketDashboard> DashboardAsync(CancellationToken ct)
    {
        var today = market.Today;
        var all = await db.Leads.AsNoTracking().Select(l => new { l.Id, l.Organization, l.Stage, l.Source, l.Type, l.IsInbound, l.CreatedAt, l.NextAction, l.NextActionOn }).ToListAsync(ct);
        var stages = Enum.GetValues<LeadStage>().Select(s => new StageCount(s, all.Count(l => l.Stage == s))).ToList();
        int Reached(LeadStage stage) => all.Count(l => Array.IndexOf(Pipeline, l.Stage) >= Array.IndexOf(Pipeline, stage) && Array.IndexOf(Pipeline, l.Stage) >= 0);
        var funnel = Pipeline.Select(s => new StageCount(s, Reached(s))).ToList();
        bool Replied(LeadStage s) => s is LeadStage.Replied or LeadStage.Sample or LeadStage.Quoted or LeadStage.Negotiation or LeadStage.Client;
        var contacted = all.Count(l => l.Stage is not (LeadStage.New or LeadStage.Researched));
        var replied = all.Count(l => Replied(l.Stage));
        var bySource = all.GroupBy(l => l.Source ?? "Sin fuente")
            .Select(g => new Conversion(g.Key, g.Count(), g.Count(l => Replied(l.Stage)), g.Count(l => l.Stage == LeadStage.Client))).OrderByDescending(c => c.Leads).Take(10).ToList();
        var byType = all.GroupBy(l => l.Type.ToString())
            .Select(g => new Conversion(g.Key, g.Count(), g.Count(l => Replied(l.Stage)), g.Count(l => l.Stage == LeadStage.Client))).OrderByDescending(c => c.Leads).ToList();

        var samples = await db.Samples.AsNoTracking().Where(s => s.Status != SampleStatus.Cancelled && s.Status != SampleStatus.Feedback)
            .Join(db.Leads.AsNoTracking(), s => s.LeadId, l => l.Id, (s, l) => new { s.Id, s.LeadId, s.Status, s.ReceivedOn, l.Organization }).ToListAsync(ct);
        var followUps = samples.Where(s => s.Status == SampleStatus.Received && s.ReceivedOn is { } r && r.AddDays(3) <= today).ToList();
        var quotes = await db.Quotes.AsNoTracking().Where(q => q.Status == QuoteStatus.Draft || q.Status == QuoteStatus.Sent).ToListAsync(ct);
        var quoteIds = quotes.Select(q => q.Id).ToList();
        var quoteLines = await db.QuoteLines.AsNoTracking().Where(l => quoteIds.Contains(l.QuoteId)).ToListAsync(ct);
        var openCrc = quotes.Sum(q => quoteLines.Where(l => l.QuoteId == q.Id).Sum(l => l.Kg * l.PricePerKg) * (q.Currency == "USD" ? q.ExchangeRate ?? 1 : 1));
        var outreachDue = await db.Enrollments.CountAsync(e => e.Status == EnrollmentStatus.Active && e.NextDueOn != null && e.NextDueOn <= today, ct);

        var actions = new List<MarketAction>();
        if (outreachDue > 0)
        {
            var due = outreachDue == 1 ? "1 mensaje de secuencia para hoy" : $"{outreachDue} mensajes de secuencia para hoy";
            actions.Add(new MarketAction("outreach", due, "Revise las guardas y envíe desde su correo.", today, null, null, false));
        }

        actions.AddRange(followUps.Select(s => new MarketAction("sample", $"Pedir opinión de la muestra a {s.Organization}", "Recibida hace 3 días o más.", s.ReceivedOn!.Value.AddDays(3), s.LeadId, s.Id, true)));
        var leadNames = all.ToDictionary(l => l.Id, l => l.Organization);
        actions.AddRange(quotes.Where(q => q.Status == QuoteStatus.Sent && q.ValidUntil <= today.AddDays(3))
            .Select(q => new MarketAction("quote", $"Cotización N.º {q.Number} vence el {q.ValidUntil:dd/MM}", leadNames.GetValueOrDefault(q.LeadId), q.ValidUntil, q.LeadId, q.Id, q.ValidUntil < today)));
        actions.AddRange(all.Where(l => l.NextActionOn is { } d && d <= today.AddDays(7) && l.Stage is not (LeadStage.Lost or LeadStage.DoNotContact))
            .OrderBy(l => l.NextActionOn)
            .Select(l => new MarketAction("lead", l.NextAction ?? "Siguiente paso", l.Organization, l.NextActionOn, l.Id, null, l.NextActionOn < today)));

        var roadmap = await settings.RoadmapAsync(ct);
        var kit = await settings.KitAsync(ct);
        return new MarketDashboard(
            today, all.Count(l => l.Stage is not (LeadStage.Lost or LeadStage.DoNotContact or LeadStage.Client)),
            all.Count(l => l.IsInbound && l.CreatedAt >= stamper.Now.AddDays(-30)), all.Count(l => l.Stage == LeadStage.Client),
            contacted == 0 ? 0 : Math.Round(replied * 100m / contacted, 1), samples.Count(s => s.Status is SampleStatus.Requested or SampleStatus.Sent), followUps.Count,
            quotes.Count, Math.Round(openCrc, 2), outreachDue, stages, funnel, bySource, byType,
            actions.OrderByDescending(a => a.Overdue).ThenBy(a => a.DueOn ?? DateOnly.MaxValue).Take(12).ToList(),
            MarketLadder.TargetRung(MarketContext.CompletedPhases(roadmap)), roadmap.Count(t => t.Done), roadmap.Count, kit.Published);
    }

    private static FairDto ToDto(FairEvent f, int count) => new(
        f.Id, f.Name, f.City, f.Country, f.StartsOn, f.EndsOn, f.Url, f.Notes,
        JsonSerializer.Deserialize<List<ChecklistItem>>(f.ChecklistJson, MarketSettingsStore.Json) ?? [], count, f.Version);
}
