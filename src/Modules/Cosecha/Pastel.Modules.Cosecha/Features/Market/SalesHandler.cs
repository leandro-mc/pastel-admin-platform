using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Features.Orders;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.Platform.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record SampleRequest(Guid LeadId, decimal? Kg, string? Courier, string? Tracking, decimal? CostCrc, DateOnly? RequestedOn);

internal sealed record SampleUpdate(SampleStatus Status, string? Courier, string? Tracking, decimal? CostCrc, DateOnly? SentOn, DateOnly? ReceivedOn, string? Feedback, uint Version);

internal sealed record SampleDto(
    Guid Id, Guid LeadId, string Organization, decimal Kg, string? Courier, string? Tracking, decimal? CostCrc, SampleStatus Status, DateOnly RequestedOn,
    DateOnly? SentOn, DateOnly? ReceivedOn, DateOnly? FeedbackOn, string? Feedback, bool NeedsFollowUp, uint Version);

internal sealed record SamplesDto(IReadOnlyList<SampleDto> Items, decimal TotalCostCrc, int Out, int AwaitingFeedback);

internal sealed record QuoteLineRequest(Guid? ProductId, string? Description, decimal? Kg, decimal? PricePerKg);

internal sealed record QuoteRequest(
    Guid LeadId, string? Language, Incoterm Incoterm, string? Currency, decimal? ExchangeRate, decimal? LogisticsPerKgCrc, DateOnly? ValidUntil,
    string? PaymentTerms, string? Place, string? Notes, IReadOnlyList<QuoteLineRequest>? Lines, uint Version);

internal sealed record QuoteStatusRequest(QuoteStatus Status, uint Version);

internal sealed record QuoteLineDto(Guid Id, Guid? ProductId, string Description, decimal Kg, decimal PricePerKg, decimal Subtotal, bool BelowMinimum);

internal sealed record QuoteDto(
    Guid Id, int Number, Guid LeadId, string Organization, string Country, string Language, Incoterm Incoterm, string Currency, decimal? ExchangeRate,
    decimal LogisticsPerKgCrc, decimal? MinPricePerKgCrc, decimal? MinPricePerKg, DateOnly ValidUntil, string? PaymentTerms, string? Place,
    QuoteStatus Status, bool Expired, string? Notes, Guid? OrderId, IReadOnlyList<QuoteLineDto> Lines, decimal Total, string SuggestedTerms,
    DateTimeOffset CreatedAt, uint Version);

/// <summary>Muestras (requisitos §6.7) y cotizaciones por Incoterm (§6.6). Una cotización aceptada se convierte en pedido.</summary>
internal sealed class SalesHandler(
    CosechaDbContext db, Stamper stamper, MarketContext market, MarketSettingsStore settings, LeadsHandler leads, OrdersHandler orders)
{
    private const int FollowUpDays = 3;
    private const int MaxLines = 10;

    public async Task<SamplesDto> SamplesAsync(string? status, CancellationToken ct)
    {
        var query = db.Samples.AsNoTracking();
        if (Enum.TryParse<SampleStatus>(status, out var filter))
        {
            query = query.Where(s => s.Status == filter);
        }

        var rows = await query.OrderByDescending(s => s.RequestedOn).Take(300)
            .Join(db.Leads.AsNoTracking(), s => s.LeadId, l => l.Id, (s, l) => new { s, l.Organization }).ToListAsync(ct);
        var items = rows.Select(x => ToDto(x.s, x.Organization)).ToList();
        var all = await db.Samples.AsNoTracking().ToListAsync(ct);
        return new SamplesDto(
            items, all.Sum(s => s.CostCrc ?? 0), all.Count(s => s.Status is SampleStatus.Requested or SampleStatus.Sent),
            all.Count(s => s.Status == SampleStatus.Received));
    }

    public async Task<Result<SampleDto>> CreateSampleAsync(SampleRequest request, CancellationToken ct)
    {
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == request.LeadId, ct);
        if (lead is null)
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        var kg = errors.RequiredDecimal("kg", request.Kg, 0.1m, 500);
        var cost = errors.OptionalDecimal("costCrc", request.CostCrc, 0, 10_000_000);
        var courier = errors.OptionalText("courier", request.Courier, 80);
        var tracking = errors.OptionalText("tracking", request.Tracking, 80);
        if (errors.Any)
        {
            return errors.ToError("cosecha.sample.invalid");
        }

        var sample = stamper.Created(new Sample
        {
            LeadId = lead.Id,
            Kg = kg!.Value,
            CostCrc = cost,
            Courier = courier,
            Tracking = tracking,
            Status = SampleStatus.Requested,
            RequestedOn = request.RequestedOn ?? market.Today,
        });
        db.Samples.Add(sample);
        if (lead.Stage < LeadStage.Sample)
        {
            lead.Stage = LeadStage.Sample;
            stamper.Updated(lead);
        }

        market.Log(lead.Id, ActivityKind.Sample, $"Muestra de {kg:0.##} kg solicitada.");
        await db.SaveChangesAsync(ct);
        return ToDto(sample, lead.Organization);
    }

    public async Task<Result<SampleDto>> UpdateSampleAsync(Guid id, SampleUpdate request, CancellationToken ct)
    {
        var sample = await db.Samples.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sample is null)
        {
            return CosechaErrors.NotFound;
        }

        var allowed = request.Status == sample.Status
            || request.Status == SampleStatus.Cancelled && sample.Status != SampleStatus.Feedback
            || (int)request.Status == (int)sample.Status + 1 && request.Status != SampleStatus.Cancelled;
        if (!allowed)
        {
            return MarketErrors.SampleTransition;
        }

        var errors = new FieldErrors();
        var feedback = errors.OptionalText("feedback", request.Feedback, 1000);
        if (request.Status == SampleStatus.Feedback && feedback is null)
        {
            errors.Add("feedback", "Anote lo que dijo: calidad, precio y puntualidad.");
        }

        var cost = errors.OptionalDecimal("costCrc", request.CostCrc, 0, 10_000_000);
        if (errors.Any)
        {
            return errors.ToError("cosecha.sample.invalid");
        }

        db.Expect(sample, request.Version);
        var changed = sample.Status != request.Status;
        sample.Status = request.Status;
        sample.Courier = Texts.Clean(request.Courier) is { } courier ? Texts.Truncate(courier, 80) : null;
        sample.Tracking = Texts.Clean(request.Tracking) is { } tracking ? Texts.Truncate(tracking, 80) : null;
        sample.CostCrc = cost;
        sample.SentOn = request.SentOn ?? (request.Status >= SampleStatus.Sent && request.Status != SampleStatus.Cancelled ? sample.SentOn ?? market.Today : sample.SentOn);
        sample.ReceivedOn = request.ReceivedOn ?? (request.Status >= SampleStatus.Received && request.Status != SampleStatus.Cancelled ? sample.ReceivedOn ?? market.Today : sample.ReceivedOn);
        if (request.Status == SampleStatus.Feedback)
        {
            sample.Feedback = feedback;
            sample.FeedbackOn ??= market.Today;
        }

        stamper.Updated(sample);
        if (changed)
        {
            var text = request.Status switch
            {
                SampleStatus.Sent => $"Muestra enviada{(sample.Courier is null ? string.Empty : $" por {sample.Courier}")}.",
                SampleStatus.Received => "Muestra recibida: pida su opinión en 3 días.",
                SampleStatus.Feedback => $"Opinión de la muestra: {feedback}",
                _ => "Muestra cancelada.",
            };
            market.Log(sample.LeadId, ActivityKind.Sample, text);
            if (request.Status == SampleStatus.Received)
            {
                var lead = await db.Leads.FirstAsync(l => l.Id == sample.LeadId, ct);
                lead.NextAction = "Pedir opinión de la muestra";
                lead.NextActionOn = (sample.ReceivedOn ?? market.Today).AddDays(FollowUpDays);
                stamper.Updated(lead);
            }
        }

        await db.SaveChangesAsync(ct);
        var organization = await db.Leads.AsNoTracking().Where(l => l.Id == sample.LeadId).Select(l => l.Organization).FirstAsync(ct);
        return ToDto(sample, organization);
    }

    public async Task<PagedResult<QuoteDto>> QuotesAsync(string? status, PageRequest page, CancellationToken ct)
    {
        var query = db.Quotes.AsNoTracking();
        if (Enum.TryParse<QuoteStatus>(status, out var filter))
        {
            query = query.Where(q => q.Status == filter);
        }

        var total = await query.CountAsync(ct);
        var quotes = await query.OrderByDescending(q => q.Number).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return new PagedResult<QuoteDto>(await ToDtosAsync(quotes, ct), page.Page, page.PageSize, total);
    }

    public async Task<Result<QuoteDto>> QuoteAsync(Guid id, CancellationToken ct)
    {
        var quote = await db.Quotes.AsNoTracking().FirstOrDefaultAsync(q => q.Id == id, ct);
        return quote is null ? CosechaErrors.NotFound : (await ToDtosAsync([quote], ct))[0];
    }

    public async Task<Result<QuoteDto>> CreateQuoteAsync(QuoteRequest request, CancellationToken ct)
    {
        var lead = await db.Leads.AsNoTracking().FirstOrDefaultAsync(l => l.Id == request.LeadId, ct);
        if (lead is null)
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        var quote = new Quote { Language = lead.Language, Currency = "CRC" };
        var lines = Validate(errors, quote, request);
        if (errors.Any)
        {
            return errors.ToError("cosecha.quote.invalid");
        }

        quote.LeadId = lead.Id;
        quote.Status = QuoteStatus.Draft;
        quote.PaymentTerms ??= SuggestedTerms(lead);
        quote.MinPricePerKgCrc = await MinimumAsync(quote.LogisticsPerKgCrc, ct);
        await TransactionRunner.RunSerializableAsync(
            db,
            async token =>
            {
                quote.Number = (await db.Quotes.MaxAsync(q => (int?)q.Number, token) ?? 0) + 1;
                db.Quotes.Add(stamper.Created(quote));
                AddLines(quote.Id, lines);
                market.Log(lead.Id, ActivityKind.Quote, $"Cotización N.º {quote.Number} preparada ({quote.Incoterm}).");
                await db.SaveChangesAsync(token);
                return true;
            },
            ct);
        return await QuoteAsync(quote.Id, ct);
    }

    public async Task<Result<QuoteDto>> UpdateQuoteAsync(Guid id, QuoteRequest request, CancellationToken ct)
    {
        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null)
        {
            return CosechaErrors.NotFound;
        }

        if (quote.Status is QuoteStatus.Accepted or QuoteStatus.Rejected)
        {
            return MarketErrors.QuoteLocked;
        }

        var errors = new FieldErrors();
        var lines = Validate(errors, quote, request);
        if (errors.Any)
        {
            return errors.ToError("cosecha.quote.invalid");
        }

        db.Expect(quote, request.Version);
        quote.MinPricePerKgCrc = await MinimumAsync(quote.LogisticsPerKgCrc, ct);
        stamper.Updated(quote);
        await db.QuoteLines.Where(l => l.QuoteId == id).ExecuteDeleteAsync(ct);
        AddLines(id, lines);
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(id, ct);
    }

    /// <summary>Enviada, rechazada o aceptada. Aceptar registra al prospecto como comprador (si hace falta) y crea el pedido confirmado.</summary>
    public async Task<Result<QuoteDto>> SetQuoteStatusAsync(Guid id, QuoteStatusRequest request, CancellationToken ct)
    {
        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct);
        if (quote is null)
        {
            return CosechaErrors.NotFound;
        }

        if (quote.Status is QuoteStatus.Accepted or QuoteStatus.Rejected)
        {
            return MarketErrors.QuoteLocked;
        }

        db.Expect(quote, request.Version);
        var lead = await db.Leads.FirstAsync(l => l.Id == quote.LeadId, ct);
        if (request.Status == QuoteStatus.Accepted)
        {
            if (quote.ValidUntil < market.Today)
            {
                return MarketErrors.QuoteExpired;
            }

            var lines = await db.QuoteLines.AsNoTracking().Where(l => l.QuoteId == id).OrderBy(l => l.SortOrder).ToListAsync(ct);
            if (lines.Any(l => l.ProductId is null))
            {
                return MarketErrors.QuoteNeedsProducts;
            }

            var season = await market.ActiveSeasonAsync(ct);
            if (season is null)
            {
                return MarketErrors.NoActiveSeason;
            }

            if (lead.BuyerId is null)
            {
                var converted = await leads.ConvertAsync(lead.Id, lead.Version, ct);
                if (converted.IsFailure)
                {
                    return converted.Error;
                }

                await db.Entry(lead).ReloadAsync(ct);
            }

            var rate = quote.Currency == "USD" ? quote.ExchangeRate ?? 1 : 1;
            var order = await orders.CreateAsync(
                new OrderRequest(
                    lead.BuyerId, season.Id, CostaRicaTime.NextWeekdayAfter(market.Today, DayOfWeek.Thursday), $"Desde la cotización N.º {quote.Number} ({quote.Incoterm}).",
                    lines.Select(l => new OrderLineInput(l.ProductId, l.Kg, Math.Round(l.PricePerKg * rate, 2, MidpointRounding.AwayFromZero))).ToList(), true, null, 0),
                ct);
            if (order.IsFailure)
            {
                return order.Error;
            }

            quote.OrderId = order.Value.Summary.Id;
            market.Log(lead.Id, ActivityKind.Quote, $"Cotización N.º {quote.Number} aceptada: se creó el pedido.");
        }
        else
        {
            market.Log(lead.Id, ActivityKind.Quote, request.Status == QuoteStatus.Sent ? $"Cotización N.º {quote.Number} enviada." : $"Cotización N.º {quote.Number} rechazada.");
            if (request.Status == QuoteStatus.Sent && lead.Stage < LeadStage.Quoted)
            {
                lead.Stage = LeadStage.Quoted;
                stamper.Updated(lead);
            }
        }

        quote.Status = request.Status;
        stamper.Updated(quote);
        await db.SaveChangesAsync(ct);
        return await QuoteAsync(id, ct);
    }

    public static string SuggestedTerms(Lead lead) =>
        lead.Country != MarketLadder.Home && lead.BuyerId is null
            ? lead.Language == "en"
                ? "Prepayment or letter of credit for a first export order (to be confirmed with our bank)."
                : "Prepago o carta de crédito en un primer pedido de exportación (verificar opciones con el banco)."
            : lead.PaymentRisk == PaymentRisk.High || lead.BuyerId is null
                ? lead.Language == "en" ? "Prepayment or cash on delivery." : "Prepago o pago contra entrega."
                : lead.Language == "en" ? "Payment within 15 days of delivery." : "Pago a 15 días de la entrega.";

    private async Task<decimal?> MinimumAsync(decimal logistics, CancellationToken ct) =>
        Costing.Compute(await settings.CostsAsync(ct)) is { } cost ? cost.MinPricePerKg + logistics : null;

    private void AddLines(Guid quoteId, List<QuoteLine> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            lines[i].QuoteId = quoteId;
            lines[i].SortOrder = i;
            db.QuoteLines.Add(lines[i]);
        }
    }

    private List<QuoteLine> Validate(FieldErrors errors, Quote quote, QuoteRequest request)
    {
        var language = Texts.Clean(request.Language) ?? quote.Language;
        if (language is not ("es" or "en"))
        {
            errors.Add("language", "El idioma es español o inglés.");
        }

        var currency = Texts.Clean(request.Currency)?.ToUpperInvariant() ?? "CRC";
        if (currency is not ("CRC" or "USD"))
        {
            errors.Add("currency", "La moneda es colones o dólares.");
        }

        var rate = errors.OptionalDecimal("exchangeRate", request.ExchangeRate, 1, 10_000);
        if (currency == "USD" && rate is null)
        {
            errors.Add("exchangeRate", "Indique el tipo de cambio (colones por dólar).");
        }

        if (!Enum.IsDefined(request.Incoterm))
        {
            errors.Add("incoterm", "Elija el Incoterm.");
        }

        var valid = request.ValidUntil ?? market.Today.AddDays(15);
        if (valid < market.Today)
        {
            errors.Add("validUntil", "La validez no puede ser una fecha pasada.");
        }

        quote.Language = language;
        quote.Currency = currency;
        quote.ExchangeRate = currency == "USD" ? rate : null;
        quote.Incoterm = request.Incoterm;
        quote.LogisticsPerKgCrc = errors.OptionalDecimal("logisticsPerKgCrc", request.LogisticsPerKgCrc, 0, 1_000_000) ?? 0;
        quote.ValidUntil = valid;
        quote.PaymentTerms = errors.OptionalText("paymentTerms", request.PaymentTerms, 300);
        quote.Place = errors.OptionalText("place", request.Place, 120);
        quote.Notes = errors.OptionalText("notes", request.Notes, 1000);

        var lines = new List<QuoteLine>();
        var input = request.Lines ?? [];
        if (input.Count is 0 or > MaxLines)
        {
            errors.Add("lines", $"Agregue entre 1 y {MaxLines} líneas.");
        }

        for (var i = 0; i < input.Count && i < MaxLines; i++)
        {
            var line = input[i];
            var description = errors.RequiredText($"lines[{i}].description", line.Description, 2, 200);
            var kg = errors.RequiredDecimal($"lines[{i}].kg", line.Kg, 0.1m, 1_000_000);
            var price = errors.RequiredDecimal($"lines[{i}].pricePerKg", line.PricePerKg, 0.01m, 10_000_000);
            lines.Add(new QuoteLine { ProductId = line.ProductId, Description = description ?? string.Empty, Kg = kg ?? 0, PricePerKg = price ?? 0 });
        }

        return lines;
    }

    private async Task<List<QuoteDto>> ToDtosAsync(IReadOnlyList<Quote> quotes, CancellationToken ct)
    {
        var ids = quotes.Select(q => q.Id).ToList();
        var leadIds = quotes.Select(q => q.LeadId).Distinct().ToList();
        var lines = await db.QuoteLines.AsNoTracking().Where(l => ids.Contains(l.QuoteId)).OrderBy(l => l.SortOrder).ToListAsync(ct);
        var leadMap = await db.Leads.AsNoTracking().Where(l => leadIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        return quotes.Select(q =>
        {
            var lead = leadMap[q.LeadId];
            var minimum = q.MinPricePerKgCrc is { } crc ? q.Currency == "USD" && q.ExchangeRate is { } rate ? Math.Round(crc / rate, 2) : crc : (decimal?)null;
            var own = lines.Where(l => l.QuoteId == q.Id).Select(l => new QuoteLineDto(
                l.Id, l.ProductId, l.Description, l.Kg, l.PricePerKg, Math.Round(l.Kg * l.PricePerKg, 2), minimum is { } min && l.PricePerKg < min)).ToList();
            return new QuoteDto(
                q.Id, q.Number, q.LeadId, lead.Organization, lead.Country, q.Language, q.Incoterm, q.Currency, q.ExchangeRate, q.LogisticsPerKgCrc,
                q.MinPricePerKgCrc, minimum, q.ValidUntil, q.PaymentTerms, q.Place, q.Status, q.Status is QuoteStatus.Draft or QuoteStatus.Sent && q.ValidUntil < market.Today,
                q.Notes, q.OrderId, own, own.Sum(l => l.Subtotal), SuggestedTerms(lead), q.CreatedAt, q.Version);
        }).ToList();
    }

    private SampleDto ToDto(Sample s, string organization) =>
        new(s.Id, s.LeadId, organization, s.Kg, s.Courier, s.Tracking, s.CostCrc, s.Status, s.RequestedOn, s.SentOn, s.ReceivedOn, s.FeedbackOn, s.Feedback,
            s.Status == SampleStatus.Received && s.ReceivedOn is { } received && received.AddDays(FollowUpDays) <= market.Today, s.Version);
}
