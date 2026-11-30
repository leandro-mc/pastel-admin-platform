using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Features.Buyers;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.Platform.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record LeadContactRequest(
    string? Name, string? RoleTitle, string? Email, string? Phone, ContactBasis EmailBasis, ContactBasis PhoneBasis, ContactBasis WhatsAppBasis,
    string? BasisSource, bool IsPrimary);

internal sealed record LeadRequest(
    string? Organization, LeadType Type, string? Country, string? City, string? Website, string? Language, string? Source,
    decimal? EstimatedKgPerWeek, IReadOnlyList<int>? SeasonMonths, IReadOnlyList<string>? RequirementCodes, string? RequirementsNote,
    PaymentRisk? PaymentRisk, string? NextAction, DateOnly? NextActionOn, string? Owner, string? Notes, IReadOnlyList<LeadContactRequest>? Contacts,
    uint Version);

internal sealed record StageRequest(LeadStage Stage, string? LostReason, string? Note, uint Version);

internal sealed record ActivityRequest(ActivityKind Kind, MarketChannel? Channel, string? Outcome, string? Text, string? NextAction, DateOnly? NextActionOn);

internal sealed record LeadFilter(string? Stage, LeadType? Type, string? Country, string? Source, string? Search, bool IncludeClosed, string? Sort);

internal sealed record LeadContactDto(
    Guid Id, string Name, string? RoleTitle, string? Email, bool EmailIsRole, string? Phone, string? PhoneDial, ContactBasis EmailBasis,
    ContactBasis PhoneBasis, ContactBasis WhatsAppBasis, string? BasisSource, DateTimeOffset? BasisRecordedAt, bool IsPrimary, bool Suppressed);

internal sealed record LeadListItem(
    Guid Id, string Organization, LeadType Type, string Country, string? City, LeadStage Stage, int Score, string? NextAction, DateOnly? NextActionOn,
    string? Source, bool IsInbound, decimal? EstimatedKgPerWeek, string? ContactName, bool HasEmail, bool HasPhone, int Rung, DateTimeOffset UpdatedAt);

internal sealed record ActivityDto(Guid Id, ActivityKind Kind, MarketChannel? Channel, string? Outcome, string? Text, DateTimeOffset OccurredAt, string? By);

internal sealed record LeadSampleDto(Guid Id, decimal Kg, SampleStatus Status, DateOnly RequestedOn, DateOnly? ReceivedOn, string? Feedback);

internal sealed record LeadQuoteDto(Guid Id, int Number, QuoteStatus Status, Incoterm Incoterm, string Currency, decimal Total, DateOnly ValidUntil);

internal sealed record LeadEnrollmentDto(Guid Id, string SequenceName, string ContactName, EnrollmentStatus Status, int NextStep, int Steps, DateOnly? NextDueOn, string? StopReason);

internal sealed record LeadDetail(
    Guid Id, string Organization, LeadType Type, string Country, string? City, string? Website, string? Domain, string Language, string? Source,
    decimal? EstimatedKgPerWeek, IReadOnlyList<int> SeasonMonths, IReadOnlyList<string> RequirementCodes, string? RequirementsNote, LeadStage Stage,
    string? LostReason, PaymentRisk? PaymentRisk, string? NextAction, DateOnly? NextActionOn, string? Owner, string? Notes, bool IsInbound,
    Guid? BuyerId, string? FairName, int Rung, LeadScoreResult Score, IReadOnlyList<LeadContactDto> Contacts, IReadOnlyList<ActivityDto> Activities,
    IReadOnlyList<LeadSampleDto> Samples, IReadOnlyList<LeadQuoteDto> Quotes, IReadOnlyList<LeadEnrollmentDto> Enrollments, uint Version);

internal sealed record BoardColumn(LeadStage Stage, int Count, IReadOnlyList<LeadListItem> Leads);

internal sealed class LeadsHandler(
    CosechaDbContext db, Stamper stamper, MarketContext market, MarketSettingsStore settings, BuyersHandler buyers)
{
    private const int MaxContacts = 10;
    private const int MaxScan = 3000;
    private static readonly LeadStage[] Closed = [LeadStage.Lost, LeadStage.DoNotContact];

    public async Task<PagedResult<LeadListItem>> ListAsync(LeadFilter filter, PageRequest page, CancellationToken ct)
    {
        var items = await ScoredAsync(filter, ct);
        var ordered = filter.Sort switch
        {
            "next" => items.OrderBy(i => i.NextActionOn ?? DateOnly.MaxValue).ThenByDescending(i => i.Score),
            "recent" => items.OrderByDescending(i => i.UpdatedAt),
            "name" => items.OrderBy(i => i.Organization),
            _ => items.OrderByDescending(i => i.Score).ThenBy(i => i.Organization),
        };
        return new PagedResult<LeadListItem>(ordered.Skip(page.Skip).Take(page.PageSize).ToList(), page.Page, page.PageSize, items.Count);
    }

    public async Task<IReadOnlyList<BoardColumn>> BoardAsync(CancellationToken ct)
    {
        var items = await ScoredAsync(new LeadFilter(null, null, null, null, null, true, null), ct);
        return Enum.GetValues<LeadStage>()
            .Select(stage =>
            {
                var own = items.Where(i => i.Stage == stage).OrderByDescending(i => i.Score).ToList();
                return new BoardColumn(stage, own.Count, own.Take(40).ToList());
            })
            .ToList();
    }

    public async Task<Result<LeadDetail>> GetAsync(Guid id, CancellationToken ct) =>
        await DetailAsync(id, ct) is { } detail ? detail : CosechaErrors.NotFound;

    public async Task<Result<LeadDetail>> CreateAsync(LeadRequest request, CancellationToken ct)
    {
        var errors = new FieldErrors();
        var lead = new Lead { Organization = string.Empty, NormalizedName = string.Empty, Country = MarketLadder.Home, Language = "es" };
        Apply(errors, lead, request);
        var contacts = ParseContacts(errors, request.Contacts ?? [], allowEmpty: true);
        if (errors.Any)
        {
            return errors.ToError("cosecha.lead.invalid");
        }

        lead.Domain ??= contacts.Select(c => c.Email).OfType<string>().Select(EmailCheck.DomainOf).FirstOrDefault(d => !EmailCheck.IsFreeDomain(d));
        if (await DuplicateAsync(lead, null, ct) is { } existing)
        {
            return MarketErrors.LeadDuplicate(existing.Organization);
        }

        lead.Stage = LeadStage.New;
        db.Leads.Add(stamper.Created(lead));
        AddContacts(lead.Id, contacts, request.Contacts ?? []);
        market.Log(lead.Id, ActivityKind.Note, "Prospecto registrado.");
        await db.SaveChangesAsync(ct);
        return await GetAsync(lead.Id, ct);
    }

    public async Task<Result<LeadDetail>> UpdateAsync(Guid id, LeadRequest request, CancellationToken ct)
    {
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null)
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        Apply(errors, lead, request);
        if (errors.Any)
        {
            return errors.ToError("cosecha.lead.invalid");
        }

        if (await DuplicateAsync(lead, id, ct) is { } existing)
        {
            return MarketErrors.LeadDuplicate(existing.Organization);
        }

        db.Expect(lead, request.Version);
        stamper.Updated(lead);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<Result<LeadDetail>> SetStageAsync(Guid id, StageRequest request, CancellationToken ct)
    {
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null)
        {
            return CosechaErrors.NotFound;
        }

        if (request.Stage == LeadStage.Lost && Texts.Clean(request.LostReason) is null)
        {
            return MarketErrors.LostReasonRequired;
        }

        if (request.Stage == LeadStage.Client && lead.BuyerId is null)
        {
            return MarketErrors.ConvertFirst;
        }

        db.Expect(lead, request.Version);
        var before = lead.Stage;
        lead.Stage = request.Stage;
        lead.LostReason = request.Stage == LeadStage.Lost ? Texts.Truncate(Texts.Clean(request.LostReason)!, 300) : null;
        if (request.Stage == LeadStage.DoNotContact)
        {
            await SuppressContactsAsync(lead.Id, SuppressionReason.DoNotContact, ct);
            await StopEnrollmentsAsync(lead.Id, null, "El prospecto pidió no ser contactado.", ct);
        }

        if (request.Stage is LeadStage.Lost or LeadStage.Client)
        {
            await StopEnrollmentsAsync(lead.Id, null, request.Stage == LeadStage.Lost ? "Prospecto perdido." : "Ya es cliente.", ct);
        }

        stamper.Updated(lead);
        market.Log(lead.Id, ActivityKind.StageChange, Texts.Clean(request.Note) ?? lead.LostReason, outcome: $"{before} → {request.Stage}");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Registra una llamada, correo, nota o reunión. El primer contacto pasa a «Contactado»; una respuesta, a «Respondió».</summary>
    public async Task<Result<LeadDetail>> AddActivityAsync(Guid id, ActivityRequest request, CancellationToken ct)
    {
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null)
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        if (request.Kind is not (ActivityKind.Note or ActivityKind.Call or ActivityKind.Email or ActivityKind.WhatsApp or ActivityKind.Meeting))
        {
            errors.Add("kind", "Elija qué pasó: nota, llamada, correo, WhatsApp o reunión.");
        }

        var text = errors.OptionalText("text", request.Text, 2000);
        var outcome = errors.OptionalText("outcome", request.Outcome, 40);
        var next = errors.OptionalText("nextAction", request.NextAction, 200);
        if (request.Kind == ActivityKind.Note && text is null)
        {
            errors.Add("text", "Escriba la nota.");
        }

        if (errors.Any)
        {
            return errors.ToError("cosecha.lead.invalid");
        }

        var channel = request.Channel ?? request.Kind switch
        {
            ActivityKind.Call => MarketChannel.Phone,
            ActivityKind.Email => MarketChannel.Email,
            ActivityKind.WhatsApp => MarketChannel.WhatsApp,
            ActivityKind.Meeting => MarketChannel.Visit,
            _ => (MarketChannel?)null,
        };
        market.Log(lead.Id, request.Kind, text, channel, outcome);
        var touched = request.Kind != ActivityKind.Note;
        if (touched && lead.Stage is LeadStage.New or LeadStage.Researched)
        {
            lead.Stage = LeadStage.Contacted;
        }

        if (outcome is "Interested" or "Replied" && lead.Stage is LeadStage.New or LeadStage.Researched or LeadStage.Contacted)
        {
            lead.Stage = LeadStage.Replied;
        }

        if (next is not null || request.NextActionOn is not null)
        {
            lead.NextAction = next;
            lead.NextActionOn = request.NextActionOn;
        }

        stamper.Updated(lead);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<Result<LeadDetail>> AddContactAsync(Guid id, LeadContactRequest request, CancellationToken ct)
    {
        if (!await db.Leads.AnyAsync(l => l.Id == id, ct))
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        var parsed = ParseContacts(errors, [request], allowEmpty: false);
        if (errors.Any)
        {
            return errors.ToError("cosecha.lead.invalid");
        }

        var count = await db.LeadContacts.CountAsync(c => c.LeadId == id, ct);
        if (count >= MaxContacts)
        {
            return MarketErrors.TooManyContacts;
        }

        if (request.IsPrimary)
        {
            await db.LeadContacts.Where(c => c.LeadId == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsPrimary, false), ct);
        }

        var contact = parsed[0];
        contact.LeadId = id;
        contact.IsPrimary = request.IsPrimary || count == 0;
        contact.SortOrder = count;
        db.LeadContacts.Add(contact);
        market.Log(id, ActivityKind.Consent, ConsentText(contact));
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<Result<LeadDetail>> UpdateContactAsync(Guid id, Guid contactId, LeadContactRequest request, CancellationToken ct)
    {
        var contact = await db.LeadContacts.FirstOrDefaultAsync(c => c.Id == contactId && c.LeadId == id, ct);
        if (contact is null)
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        var parsed = ParseContacts(errors, [request], allowEmpty: false);
        if (errors.Any)
        {
            return errors.ToError("cosecha.lead.invalid");
        }

        var next = parsed[0];
        var basisChanged = next.EmailBasis != contact.EmailBasis || next.PhoneBasis != contact.PhoneBasis || next.WhatsAppBasis != contact.WhatsAppBasis;
        if (request.IsPrimary && !contact.IsPrimary)
        {
            await db.LeadContacts.Where(c => c.LeadId == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsPrimary, false), ct);
        }

        contact.Name = next.Name;
        contact.RoleTitle = next.RoleTitle;
        contact.Email = next.Email;
        contact.EmailIsRole = next.EmailIsRole;
        contact.Phone = next.Phone;
        contact.EmailBasis = next.EmailBasis;
        contact.PhoneBasis = next.PhoneBasis;
        contact.WhatsAppBasis = next.WhatsAppBasis;
        contact.BasisSource = next.BasisSource;
        contact.IsPrimary = request.IsPrimary || contact.IsPrimary;
        if (basisChanged)
        {
            contact.BasisRecordedAt = stamper.Now;
            market.Log(id, ActivityKind.Consent, ConsentText(contact));
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>«Olvidar a esta persona»: borra sus datos, guarda solo la huella del correo para no volver a escribirle.</summary>
    public async Task<Result<LeadDetail>> ForgetContactAsync(Guid id, Guid contactId, CancellationToken ct)
    {
        var contact = await db.LeadContacts.FirstOrDefaultAsync(c => c.Id == contactId && c.LeadId == id, ct);
        if (contact is null)
        {
            return CosechaErrors.NotFound;
        }

        await TransactionRunner.RunSerializableAsync(
            db,
            async token =>
            {
                if (contact.Email is { } email && !await db.Suppressions.AnyAsync(s => s.Value == MarketContext.ForgottenKey(email), token))
                {
                    db.Suppressions.Add(new Suppression { Value = MarketContext.ForgottenKey(email), Reason = SuppressionReason.Forgotten, CreatedAt = stamper.Now, CreatedBy = stamper.UserId });
                }

                await db.Enrollments.Where(e => e.ContactId == contactId).ExecuteDeleteAsync(token);
                db.LeadContacts.Remove(contact);
                market.Log(id, ActivityKind.Forgotten, "Se borraron los datos de un contacto a su pedido. Su correo queda bloqueado para siempre.");
                await db.SaveChangesAsync(token);
                return true;
            },
            ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Convierte el prospecto en comprador (con sus contactos) y lo marca «Cliente». Si ya lo era, no duplica.</summary>
    public async Task<Result<LeadDetail>> ConvertAsync(Guid id, uint version, CancellationToken ct)
    {
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null)
        {
            return CosechaErrors.NotFound;
        }

        if (lead.BuyerId is null)
        {
            var contacts = await db.LeadContacts.AsNoTracking().Where(c => c.LeadId == id).OrderBy(c => c.SortOrder).ToListAsync(ct);
            var asBuyer = contacts.Select(c => new ContactInput(c.Name, PhoneCheck.CostaRican(c.Phone), c.RoleTitle, c.IsPrimary)).ToList();
            if (asBuyer.Count == 0)
            {
                asBuyer.Add(new ContactInput(lead.Organization, null, null, true));
            }

            if (!asBuyer.Any(c => c.IsPrimary))
            {
                asBuyer[0] = asBuyer[0] with { IsPrimary = true };
            }

            var notes = $"Cliente desde Mercado ({lead.Source ?? "sin fuente"}). {lead.Notes}".Trim();
            var created = await buyers.CreateAsync(
                new BuyerRequest(lead.Organization, null, lead.City, null, null, null, null, Texts.Truncate(notes, 1000), null, asBuyer, 0), ct);
            if (created.IsFailure)
            {
                return created.Error;
            }

            lead.BuyerId = created.Value.Id;
        }

        db.Expect(lead, version);
        var before = lead.Stage;
        lead.Stage = LeadStage.Client;
        stamper.Updated(lead);
        await StopEnrollmentsAsync(id, null, "Ya es cliente.", ct);
        market.Log(id, ActivityKind.StageChange, "Se registró como comprador.", outcome: $"{before} → {LeadStage.Client}");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task SuppressContactsAsync(Guid leadId, SuppressionReason reason, CancellationToken ct)
    {
        var emails = await db.LeadContacts.Where(c => c.LeadId == leadId && c.Email != null).Select(c => c.Email!).ToListAsync(ct);
        var existing = await db.Suppressions.Where(s => emails.Contains(s.Value)).Select(s => s.Value).ToListAsync(ct);
        foreach (var email in emails.Except(existing))
        {
            db.Suppressions.Add(new Suppression { Value = email, Reason = reason, CreatedAt = stamper.Now, CreatedBy = stamper.UserId });
        }
    }

    public async Task StopEnrollmentsAsync(Guid leadId, Guid? contactId, string reason, CancellationToken ct)
    {
        var active = await db.Enrollments
            .Where(e => e.LeadId == leadId && e.Status == EnrollmentStatus.Active && (contactId == null || e.ContactId == contactId))
            .ToListAsync(ct);
        foreach (var enrollment in active)
        {
            enrollment.Status = EnrollmentStatus.Stopped;
            enrollment.StopReason = Texts.Truncate(reason, 200);
            enrollment.NextDueOn = null;
            stamper.Updated(enrollment);
        }
    }

    public static string ConsentText(LeadContact contact) =>
        $"Base legal de {contact.Name}: correo {contact.EmailBasis}, teléfono {contact.PhoneBasis}, WhatsApp {contact.WhatsAppBasis}" +
        (contact.BasisSource is null ? "." : $" (origen: {contact.BasisSource}).");

    private async Task<List<LeadListItem>> ScoredAsync(LeadFilter filter, CancellationToken ct)
    {
        var query = db.Leads.AsNoTracking();
        if (filter.Stage is { Length: > 0 } stage && Enum.TryParse<LeadStage>(stage, out var parsed))
        {
            query = query.Where(l => l.Stage == parsed);
        }
        else if (!filter.IncludeClosed)
        {
            query = query.Where(l => !Closed.Contains(l.Stage));
        }

        if (filter.Type is { } type)
        {
            query = query.Where(l => l.Type == type);
        }

        if (Texts.Clean(filter.Country)?.ToUpperInvariant() is { } country)
        {
            query = query.Where(l => l.Country == country);
        }

        if (Texts.Clean(filter.Source) is { } source)
        {
            query = query.Where(l => l.Source == source);
        }

        if (Texts.Clean(filter.Search) is { } term)
        {
            var normalized = Texts.Normalize(term);
            var lower = term.ToLowerInvariant();
            query = query.Where(l => l.NormalizedName.Contains(normalized) || (l.Domain != null && l.Domain.Contains(lower)) || (l.City != null && l.City.ToLower().Contains(lower)));
        }

        var leads = await query.OrderByDescending(l => l.UpdatedAt).Take(MaxScan).ToListAsync(ct);
        return await ToItemsAsync(leads, ct);
    }

    public async Task<List<LeadListItem>> ToItemsAsync(IReadOnlyList<Lead> leads, CancellationToken ct)
    {
        var ids = leads.Select(l => l.Id).ToList();
        var contacts = await db.LeadContacts.AsNoTracking().Where(c => ids.Contains(c.LeadId)).OrderBy(c => c.SortOrder).ToListAsync(ct);
        var suppressed = await market.SuppressedAsync(contacts.Select(c => c.Email).OfType<string>(), ct);
        var context = await market.ScoreContextAsync(ct);
        var weights = await settings.WeightsAsync(ct);
        return leads.Select(l =>
        {
            var own = contacts.Where(c => c.LeadId == l.Id).ToList();
            var score = LeadScore.Compute(ScoreInputOf(l, own, suppressed), context, weights);
            var primary = own.FirstOrDefault(c => c.IsPrimary) ?? own.FirstOrDefault();
            return new LeadListItem(
                l.Id, l.Organization, l.Type, l.Country, l.City, l.Stage, score.Total, l.NextAction, l.NextActionOn, l.Source, l.IsInbound,
                l.EstimatedKgPerWeek, primary?.Name, own.Any(c => c.Email != null), own.Any(c => c.Phone != null), MarketLadder.RungOf(l.Type, l.Country), l.UpdatedAt);
        }).ToList();
    }

    private static ScoreInput ScoreInputOf(Lead lead, IReadOnlyList<LeadContact> contacts, IReadOnlySet<string> suppressed)
    {
        var bases = new List<ContactBasis>();
        foreach (var c in contacts)
        {
            if (c.Email is { } email && !suppressed.Contains(email))
            {
                bases.Add(c.EmailBasis);
            }

            if (c.Phone is not null)
            {
                bases.Add(c.PhoneBasis);
                bases.Add(c.WhatsAppBasis);
            }
        }

        var reachable = contacts.Any(c => (c.Email is { } e && !suppressed.Contains(e)) || c.Phone is not null);
        return new ScoreInput(lead.Type, lead.Country, lead.EstimatedKgPerWeek, lead.SeasonMonths, lead.RequirementCodes, lead.Stage, lead.IsInbound, bases, reachable);
    }

    private async Task<LeadDetail?> DetailAsync(Guid id, CancellationToken ct)
    {
        var l = await db.Leads.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l is null)
        {
            return null;
        }

        var contacts = await db.LeadContacts.AsNoTracking().Where(c => c.LeadId == id).OrderBy(c => c.SortOrder).ToListAsync(ct);
        var suppressed = await market.SuppressedAsync(contacts.Select(c => c.Email).OfType<string>(), ct);
        var score = LeadScore.Compute(ScoreInputOf(l, contacts, suppressed), await market.ScoreContextAsync(ct), await settings.WeightsAsync(ct));
        var activities = await db.LeadActivities.AsNoTracking().Where(a => a.LeadId == id).OrderByDescending(a => a.OccurredAt).Take(100)
            .Select(a => new ActivityDto(a.Id, a.Kind, a.Channel, a.Outcome, a.Text, a.OccurredAt, a.CreatedByName)).ToListAsync(ct);
        var samples = await db.Samples.AsNoTracking().Where(s => s.LeadId == id).OrderByDescending(s => s.RequestedOn)
            .Select(s => new LeadSampleDto(s.Id, s.Kg, s.Status, s.RequestedOn, s.ReceivedOn, s.Feedback)).ToListAsync(ct);
        var quotes = await db.Quotes.AsNoTracking().Where(q => q.LeadId == id).OrderByDescending(q => q.Number).ToListAsync(ct);
        var quoteIds = quotes.Select(q => q.Id).ToList();
        var lines = await db.QuoteLines.AsNoTracking().Where(x => quoteIds.Contains(x.QuoteId)).ToListAsync(ct);
        var enrollments = await db.Enrollments.AsNoTracking().Where(e => e.LeadId == id)
            .Join(db.Sequences.AsNoTracking(), e => e.SequenceId, s => s.Id, (e, s) => new { e, s.Name, s.StepsJson })
            .ToListAsync(ct);
        var fair = l.FairEventId is { } fairId ? await db.FairEvents.AsNoTracking().Where(f => f.Id == fairId).Select(f => f.Name).FirstOrDefaultAsync(ct) : null;

        return new LeadDetail(
            l.Id, l.Organization, l.Type, l.Country, l.City, l.Website, l.Domain, l.Language, l.Source, l.EstimatedKgPerWeek, l.SeasonMonths,
            l.RequirementCodes, l.RequirementsNote, l.Stage, l.LostReason, l.PaymentRisk, l.NextAction, l.NextActionOn, l.Owner, l.Notes, l.IsInbound,
            l.BuyerId, fair, MarketLadder.RungOf(l.Type, l.Country), score,
            contacts.Select(c => new LeadContactDto(
                c.Id, c.Name, c.RoleTitle, c.Email, c.EmailIsRole, c.Phone, c.Phone is null ? null : PhoneCheck.International(c.Phone), c.EmailBasis,
                c.PhoneBasis, c.WhatsAppBasis, c.BasisSource, c.BasisRecordedAt, c.IsPrimary, c.Email is not null && suppressed.Contains(c.Email))).ToList(),
            activities,
            samples,
            quotes.Select(q => new LeadQuoteDto(q.Id, q.Number, q.Status, q.Incoterm, q.Currency,
                lines.Where(x => x.QuoteId == q.Id).Sum(x => Math.Round(x.Kg * x.PricePerKg, 2)), q.ValidUntil)).ToList(),
            enrollments.Select(x => new LeadEnrollmentDto(
                x.e.Id, x.Name, contacts.FirstOrDefault(c => c.Id == x.e.ContactId)?.Name ?? "—", x.e.Status, x.e.NextStep,
                OutreachHandler.StepsOf(x.StepsJson).Count, x.e.NextDueOn, x.e.StopReason)).ToList(),
            l.Version);
    }

    private async Task<Lead?> DuplicateAsync(Lead lead, Guid? self, CancellationToken ct) =>
        await db.Leads.AsNoTracking().FirstOrDefaultAsync(
            l => l.Id != self && (l.NormalizedName == lead.NormalizedName || (lead.Domain != null && l.Domain == lead.Domain)), ct);

    private void AddContacts(Guid leadId, List<LeadContact> contacts, IReadOnlyList<LeadContactRequest> requests)
    {
        for (var i = 0; i < contacts.Count; i++)
        {
            var contact = contacts[i];
            contact.LeadId = leadId;
            contact.SortOrder = i;
            contact.IsPrimary = requests[i].IsPrimary || (i == 0 && !requests.Any(r => r.IsPrimary));
            db.LeadContacts.Add(contact);
        }
    }

    private void Apply(FieldErrors errors, Lead lead, LeadRequest request)
    {
        var name = errors.RequiredText("organization", request.Organization, 2, 150);
        var country = Texts.Clean(request.Country)?.ToUpperInvariant();
        if (country is null || country.Length != 2 || !country.All(char.IsAsciiLetterUpper))
        {
            errors.Add("country", "Elija el país.");
        }

        var language = Texts.Clean(request.Language) ?? "es";
        if (language is not ("es" or "en"))
        {
            errors.Add("language", "El idioma es español o inglés.");
        }

        var website = errors.OptionalHttpUrl("website", request.Website, 300);
        var months = request.SeasonMonths?.Distinct().Order().ToArray() ?? [];
        if (months.Any(m => m is < 1 or > 12))
        {
            errors.Add("seasonMonths", "Los meses van de 1 a 12.");
        }

        var codes = request.RequirementCodes?.Distinct(StringComparer.Ordinal).ToArray() ?? [];
        if (codes.Any(c => !RequirementCatalog.Labels.ContainsKey(c)))
        {
            errors.Add("requirementCodes", "Requisito desconocido.");
        }

        if (!Enum.IsDefined(request.Type))
        {
            errors.Add("type", "Elija el tipo de comprador.");
        }

        lead.Organization = name ?? lead.Organization;
        lead.NormalizedName = Texts.Normalize(lead.Organization);
        lead.Type = request.Type;
        lead.Country = country ?? lead.Country;
        lead.City = errors.OptionalText("city", request.City, 100);
        lead.Website = website;
        lead.Domain = EmailCheck.DomainFromWebsite(website) ?? (website is null ? lead.Domain : null);
        lead.Language = language;
        lead.Source = errors.OptionalText("source", request.Source, 100);
        lead.EstimatedKgPerWeek = errors.OptionalDecimal("estimatedKgPerWeek", request.EstimatedKgPerWeek, 0, 1_000_000);
        lead.SeasonMonths = months;
        lead.RequirementCodes = codes;
        lead.RequirementsNote = errors.OptionalText("requirementsNote", request.RequirementsNote, 500);
        lead.PaymentRisk = request.PaymentRisk;
        lead.NextAction = errors.OptionalText("nextAction", request.NextAction, 200);
        lead.NextActionOn = request.NextActionOn;
        lead.Owner = errors.OptionalText("owner", request.Owner, 100);
        lead.Notes = errors.OptionalText("notes", request.Notes, 2000);
    }

    public static List<LeadContact> ParseContacts(FieldErrors errors, IReadOnlyList<LeadContactRequest> inputs, bool allowEmpty)
    {
        var result = new List<LeadContact>();
        if (inputs.Count > MaxContacts)
        {
            errors.Add("contacts", $"Se admiten hasta {MaxContacts} contactos.");
            return result;
        }

        if (inputs.Count == 0 && !allowEmpty)
        {
            errors.Add("contacts", "Agregue el contacto.");
        }

        for (var i = 0; i < inputs.Count; i++)
        {
            var input = inputs[i];
            var prefix = inputs.Count == 1 && !allowEmpty ? string.Empty : $"contacts[{i}].";
            var name = errors.RequiredText(prefix + "name", input.Name, 2, 120);
            var email = Texts.Clean(input.Email) is { } rawEmail ? EmailCheck.Normalize(rawEmail) : null;
            if (Texts.Clean(input.Email) is not null && email is null)
            {
                errors.Add(prefix + "email", "Revise el correo: no tiene un formato válido.");
            }

            var phone = Texts.Clean(input.Phone) is { } rawPhone ? PhoneCheck.Normalize(rawPhone) : null;
            if (Texts.Clean(input.Phone) is not null && phone is null)
            {
                errors.Add(prefix + "phone", "Revise el teléfono: 8 dígitos de Costa Rica o el número internacional con su código.");
            }

            if (email is null && phone is null)
            {
                errors.Add(prefix + "email", "Indique al menos un correo o un teléfono.");
            }

            result.Add(new LeadContact
            {
                Name = name ?? string.Empty,
                RoleTitle = errors.OptionalText(prefix + "roleTitle", input.RoleTitle, 100),
                Email = email,
                EmailIsRole = email is not null && EmailCheck.IsRole(email),
                Phone = phone,
                EmailBasis = email is null ? ContactBasis.None : input.EmailBasis,
                PhoneBasis = phone is null ? ContactBasis.None : input.PhoneBasis,
                WhatsAppBasis = phone is null ? ContactBasis.None : input.WhatsAppBasis,
                BasisSource = errors.OptionalText(prefix + "basisSource", input.BasisSource, 200),
                BasisRecordedAt = DateTimeOffset.UtcNow,
                UnsubscribeToken = MarketContext.NewUnsubscribeToken(),
            });
        }

        return result;
    }
}
