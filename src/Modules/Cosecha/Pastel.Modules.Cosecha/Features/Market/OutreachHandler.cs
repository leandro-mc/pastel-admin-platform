using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record SequenceRequest(string? Name, string? Language, IReadOnlyList<OutreachStep>? Steps, bool IsActive, uint Version);

internal sealed record SequenceDto(
    Guid Id, string Name, string Language, bool IsActive, IReadOnlyList<OutreachStep> Steps, int Active, int Completed, int Stopped, uint Version);

internal sealed record EnrollRequest(Guid SequenceId, IReadOnlyList<Guid>? ContactIds);

internal sealed record StepOutcomeRequest(int Step, MessageOutcome Outcome);

internal sealed record OutcomeRequest(MessageOutcome Outcome, string? Note);

internal sealed record GuardDto(GuardLevel Level, string Code, string Message);

internal sealed record QueueItem(
    Guid EnrollmentId, Guid LeadId, string Organization, string ContactName, string? Email, string? PhoneDial, string Country, string SequenceName,
    string Language, MarketChannel Channel, int Step, int Steps, DateOnly DueOn, string Subject, string Body, string Footer,
    IReadOnlyList<GuardDto> Guards, bool CanSend, bool OverCap);

internal sealed record OutreachMetrics(int SentToday, int DailyCap, int Sent, int Bounced, int Complaints, int Replies, decimal BouncePct, decimal ComplaintPct, bool Paused);

internal sealed record QueueDto(DateOnly Today, OutreachMetrics Metrics, SenderDto Sender, IReadOnlyList<QueueItem> Items);

internal sealed record SenderRequest(string? Name, string? Email, string? Organization, string? PhysicalAddress, string? DkimSelector, uint Version);

internal sealed record SenderDto(
    string? Name, string? Email, string? Organization, string? PhysicalAddress, string? DkimSelector, string? Domain, bool OwnDomain, bool Spf,
    bool Dkim, bool Dmarc, DateTimeOffset? CheckedAt, DateOnly? WarmupStartedOn, bool Ready, uint Version);

internal sealed record SuppressionDto(Guid Id, string Value, SuppressionReason Reason, string? Note, DateTimeOffset CreatedAt);

internal sealed record SuppressionRequest(string? Value, string? Note);

/// <summary>
/// Secuencias de contacto con freno (requisitos §7). La app prepara cada mensaje con sus guardas; la persona lo revisa y lo
/// envía desde su propio correo y registra el resultado. No hay envío automático ni servidor de correo.
/// </summary>
internal sealed class OutreachHandler(CosechaDbContext db, Stamper stamper, MarketContext market, MarketSettingsStore settings, LeadsHandler leads, DnsLookup dns)
{
    private const int MaxSteps = 8;

    public static IReadOnlyList<OutreachStep> StepsOf(string json) =>
        JsonSerializer.Deserialize<List<OutreachStep>>(json, MarketSettingsStore.Json) ?? [];

    public async Task<IReadOnlyList<SequenceDto>> ListAsync(CancellationToken ct)
    {
        var sequences = await db.Sequences.AsNoTracking().OrderByDescending(s => s.IsActive).ThenBy(s => s.Name).ToListAsync(ct);
        var counts = await db.Enrollments.AsNoTracking().GroupBy(e => new { e.SequenceId, e.Status })
            .Select(g => new { g.Key.SequenceId, g.Key.Status, Count = g.Count() }).ToListAsync(ct);
        int Count(Guid id, EnrollmentStatus status) => counts.FirstOrDefault(c => c.SequenceId == id && c.Status == status)?.Count ?? 0;
        return sequences.Select(s => new SequenceDto(
            s.Id, s.Name, s.Language, s.IsActive, StepsOf(s.StepsJson), Count(s.Id, EnrollmentStatus.Active), Count(s.Id, EnrollmentStatus.Completed),
            Count(s.Id, EnrollmentStatus.Stopped), s.Version)).ToList();
    }

    public async Task<Result<SequenceDto>> CreateAsync(SequenceRequest request, CancellationToken ct)
    {
        var errors = new FieldErrors();
        var (name, language, steps) = Validate(errors, request);
        if (errors.Any)
        {
            return errors.ToError("cosecha.outreach.invalid");
        }

        var sequence = stamper.Created(new OutreachSequence
        {
            Name = name!,
            Language = language,
            StepsJson = JsonSerializer.Serialize(steps, MarketSettingsStore.Json),
            IsActive = request.IsActive,
        });
        db.Sequences.Add(sequence);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(ct)).First(s => s.Id == sequence.Id);
    }

    public Task<Result<SequenceDto>> CreateStandardAsync(string language, CancellationToken ct) =>
        CreateAsync(new SequenceRequest(language == "en" ? "Standard sequence (EN)" : "Secuencia estándar (ES)", language, MarketDefaults.Sequence(language), true, 0), ct);

    public async Task<Result<SequenceDto>> UpdateAsync(Guid id, SequenceRequest request, CancellationToken ct)
    {
        var sequence = await db.Sequences.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sequence is null)
        {
            return CosechaErrors.NotFound;
        }

        var errors = new FieldErrors();
        var (name, language, steps) = Validate(errors, request);
        if (errors.Any)
        {
            return errors.ToError("cosecha.outreach.invalid");
        }

        var current = StepsOf(sequence.StepsJson);
        var reshaped = current.Count != steps.Count || current.Zip(steps).Any(p => p.First.Day != p.Second.Day);
        if (reshaped && await db.Enrollments.AnyAsync(e => e.SequenceId == id && e.Status == EnrollmentStatus.Active, ct))
        {
            return MarketErrors.SequenceInUse;
        }

        db.Expect(sequence, request.Version);
        sequence.Name = name!;
        sequence.Language = language;
        sequence.StepsJson = JsonSerializer.Serialize(steps, MarketSettingsStore.Json);
        sequence.IsActive = request.IsActive;
        stamper.Updated(sequence);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(ct)).First(s => s.Id == id);
    }

    /// <summary>Inscribe contactos del prospecto en una secuencia activa. El primer paso queda para hoy (o el día hábil siguiente).</summary>
    public async Task<Result<LeadDetail>> EnrollAsync(Guid leadId, EnrollRequest request, CancellationToken ct)
    {
        var sequence = await db.Sequences.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SequenceId && s.IsActive, ct);
        var lead = await db.Leads.AsNoTracking().FirstOrDefaultAsync(l => l.Id == leadId, ct);
        if (sequence is null || lead is null)
        {
            return CosechaErrors.NotFound;
        }

        if (lead.Stage is LeadStage.DoNotContact or LeadStage.Lost or LeadStage.Client)
        {
            return MarketErrors.Blocked("Este prospecto no admite secuencias (perdido, cliente o no contactar).");
        }

        var ids = request.ContactIds ?? [];
        var contacts = await db.LeadContacts.AsNoTracking().Where(c => c.LeadId == leadId && ids.Contains(c.Id)).ToListAsync(ct);
        if (contacts.Count == 0)
        {
            return Error.Validation("cosecha.outreach.invalid", "Elija al menos un contacto.", new Dictionary<string, string[]> { ["contactIds"] = ["Elija al menos un contacto."] });
        }

        var steps = StepsOf(sequence.StepsJson);
        var already = await db.Enrollments.AsNoTracking().Where(e => e.SequenceId == sequence.Id && ids.Contains(e.ContactId)).Select(e => e.ContactId).ToListAsync(ct);
        if (contacts.All(c => already.Contains(c.Id)))
        {
            return MarketErrors.AlreadyEnrolled;
        }

        foreach (var contact in contacts.Where(c => !already.Contains(c.Id)))
        {
            db.Enrollments.Add(stamper.Created(new OutreachEnrollment
            {
                SequenceId = sequence.Id,
                LeadId = leadId,
                ContactId = contact.Id,
                Status = EnrollmentStatus.Active,
                StartedOn = market.Today,
                NextStep = 0,
                NextDueOn = SequencePlan.DueOn(market.Today, steps[0].Day),
            }));
            market.Log(leadId, ActivityKind.Outreach, $"{contact.Name} entró a la secuencia «{sequence.Name}».");
        }

        await db.SaveChangesAsync(ct);
        return await leads.GetAsync(leadId, ct);
    }

    public async Task<QueueDto> QueueAsync(string origin, CancellationToken ct)
    {
        var sender = await settings.SenderAsync(ct);
        var (senderVersioned, version) = await settings.GetVersionedAsync(MarketSettingsStore.Sender, () => new SenderSettings(), ct);
        var metrics = await MetricsAsync(sender, ct);
        var today = market.Today;
        var due = await db.Enrollments.AsNoTracking()
            .Where(e => e.Status == EnrollmentStatus.Active && e.NextDueOn != null && e.NextDueOn <= today)
            .OrderBy(e => e.NextDueOn).Take(300).ToListAsync(ct);
        var leadIds = due.Select(e => e.LeadId).Distinct().ToList();
        var contactIds = due.Select(e => e.ContactId).ToList();
        var sequenceIds = due.Select(e => e.SequenceId).Distinct().ToList();
        var leadMap = await db.Leads.AsNoTracking().Where(l => leadIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var contactMap = await db.LeadContacts.AsNoTracking().Where(c => contactIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var sequenceMap = await db.Sequences.AsNoTracking().Where(s => sequenceIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var suppressed = await market.SuppressedAsync(contactMap.Values.Select(c => c.Email).OfType<string>(), ct);
        var kitLink = await KitLinkAsync(origin, ct);
        var senderState = SenderStateOf(sender, metrics);
        var remaining = Math.Max(0, metrics.DailyCap - metrics.SentToday);

        var items = new List<QueueItem>();
        foreach (var e in due)
        {
            if (!leadMap.TryGetValue(e.LeadId, out var lead) || !contactMap.TryGetValue(e.ContactId, out var contact) || !sequenceMap.TryGetValue(e.SequenceId, out var sequence))
            {
                continue;
            }

            var steps = StepsOf(sequence.StepsJson);
            if (e.NextStep >= steps.Count)
            {
                continue;
            }

            var step = steps[e.NextStep];
            var guards = OutreachGuards.Check(RecipientOf(lead, contact, step.Channel, suppressed), senderState);
            var canSend = guards.All(g => g.Level != GuardLevel.Block);
            var overCap = step.Channel == MarketChannel.Email && canSend && remaining <= 0;
            if (step.Channel == MarketChannel.Email && canSend && remaining > 0)
            {
                remaining--;
            }

            var values = Placeholders(lead, contact, sender, kitLink);
            items.Add(new QueueItem(
                e.Id, lead.Id, lead.Organization, contact.Name, contact.Email, contact.Phone is null ? null : PhoneCheck.International(contact.Phone), lead.Country,
                sequence.Name, sequence.Language, step.Channel, e.NextStep, steps.Count, e.NextDueOn!.Value, Fill(step.Subject, values), Fill(step.Body, values),
                Footer(sequence.Language, lead.Country, sender, $"{origin}/cosecha/baja/{contact.UnsubscribeToken}"),
                guards.Select(g => new GuardDto(g.Level, g.Code, g.Message)).ToList(), canSend, overCap));
        }

        return new QueueDto(today, metrics, ToDto(senderVersioned, version), items);
    }

    /// <summary>Registra lo que pasó con un paso: enviado u omitido (avanza), rebote, respuesta, baja o queja (detienen).</summary>
    public async Task<Result<bool>> RecordAsync(Guid enrollmentId, StepOutcomeRequest request, string origin, CancellationToken ct)
    {
        var enrollment = await db.Enrollments.FirstOrDefaultAsync(e => e.Id == enrollmentId, ct);
        if (enrollment is null)
        {
            return CosechaErrors.NotFound;
        }

        if (request.Outcome is MessageOutcome.Sent or MessageOutcome.Skipped)
        {
            if (enrollment.Status != EnrollmentStatus.Active || enrollment.NextStep != request.Step)
            {
                return MarketErrors.NotDue;
            }

            var sequence = await db.Sequences.AsNoTracking().FirstAsync(s => s.Id == enrollment.SequenceId, ct);
            var steps = StepsOf(sequence.StepsJson);
            var step = steps[enrollment.NextStep];
            if (request.Outcome == MessageOutcome.Sent)
            {
                var lead = await db.Leads.FirstAsync(l => l.Id == enrollment.LeadId, ct);
                var contact = await db.LeadContacts.AsNoTracking().FirstAsync(c => c.Id == enrollment.ContactId, ct);
                var sender = await settings.SenderAsync(ct);
                var suppressed = await market.SuppressedAsync(contact.Email is null ? [] : [contact.Email], ct);
                var guards = OutreachGuards.Check(RecipientOf(lead, contact, step.Channel, suppressed), SenderStateOf(sender, await MetricsAsync(sender, ct)));
                if (guards.FirstOrDefault(g => g.Level == GuardLevel.Block) is { } block)
                {
                    return MarketErrors.Blocked(block.Message);
                }

                if (sender.WarmupStartedOn is null && step.Channel == MarketChannel.Email)
                {
                    await settings.SaveAsync(MarketSettingsStore.Sender, sender with { WarmupStartedOn = market.Today }, null, ct);
                }

                if (lead.Stage is LeadStage.New or LeadStage.Researched)
                {
                    lead.Stage = LeadStage.Contacted;
                    stamper.Updated(lead);
                }

                market.Log(lead.Id, ActivityKind.Outreach, $"Paso {request.Step + 1} de «{sequence.Name}» enviado a {contact.Name}.", step.Channel, "Sent");
            }

            Message(enrollment, step.Channel, request.Outcome);
            enrollment.NextStep++;
            if (enrollment.NextStep >= steps.Count)
            {
                enrollment.Status = EnrollmentStatus.Completed;
                enrollment.NextDueOn = null;
            }
            else
            {
                var next = SequencePlan.DueOn(enrollment.StartedOn, steps[enrollment.NextStep].Day);
                enrollment.NextDueOn = next < market.Today ? market.Today : next;
            }

            stamper.Updated(enrollment);
            await db.SaveChangesAsync(ct);
            return true;
        }

        return await StopWithOutcomeAsync(enrollment, request.Outcome, null, ct);
    }

    public async Task<Result<bool>> OutcomeAsync(Guid enrollmentId, OutcomeRequest request, CancellationToken ct)
    {
        var enrollment = await db.Enrollments.FirstOrDefaultAsync(e => e.Id == enrollmentId, ct);
        return enrollment is null ? CosechaErrors.NotFound : await StopWithOutcomeAsync(enrollment, request.Outcome, Texts.Clean(request.Note), ct);
    }

    public async Task<OutreachMetrics> MetricsAsync(SenderSettings sender, CancellationToken ct)
    {
        var since = sender.QualityResetAt ?? stamper.Now.AddDays(-90);
        var counts = await db.OutreachMessages.AsNoTracking().Where(m => m.At >= since && m.Channel == MarketChannel.Email)
            .GroupBy(m => m.Outcome).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int Count(MessageOutcome outcome) => counts.FirstOrDefault(c => c.Key == outcome)?.Count ?? 0;
        var start = CostaRicaTime.StartOfDayUtc(market.Today);
        var sentToday = await db.OutreachMessages.AsNoTracking().CountAsync(m => m.At >= start && m.Outcome == MessageOutcome.Sent && m.Channel == MarketChannel.Email, ct);
        var sent = Count(MessageOutcome.Sent);
        var bounce = sent == 0 ? 0 : Math.Round(Count(MessageOutcome.Bounced) * 100m / sent, 2);
        var complaint = sent == 0 ? 0 : Math.Round(Count(MessageOutcome.Complaint) * 100m / sent, 2);
        return new OutreachMetrics(
            sentToday, SequencePlan.DailyCap(sender.WarmupStartedOn, market.Today), sent, Count(MessageOutcome.Bounced), Count(MessageOutcome.Complaint),
            Count(MessageOutcome.Replied), bounce, complaint, bounce > OutreachGuards.MaxBouncePct || complaint > OutreachGuards.MaxComplaintPct);
    }

    public async Task<SenderDto> SenderAsync(CancellationToken ct)
    {
        var (sender, version) = await settings.GetVersionedAsync(MarketSettingsStore.Sender, () => new SenderSettings(), ct);
        return ToDto(sender, version);
    }

    public async Task<Result<SenderDto>> SaveSenderAsync(SenderRequest request, CancellationToken ct)
    {
        var errors = new FieldErrors();
        var name = errors.OptionalText("name", request.Name, 100);
        var email = Texts.Clean(request.Email) is { } raw ? EmailCheck.Normalize(raw) : null;
        if (Texts.Clean(request.Email) is not null && email is null)
        {
            errors.Add("email", "Revise el correo del remitente.");
        }

        var organization = errors.OptionalText("organization", request.Organization, 150);
        var address = errors.OptionalText("physicalAddress", request.PhysicalAddress, 300);
        var selector = errors.OptionalText("dkimSelector", request.DkimSelector, 60);
        if (errors.Any)
        {
            return errors.ToError("cosecha.outreach.sender_invalid");
        }

        var current = await settings.SenderAsync(ct);
        var sameDomain = current.Email is { } old && email is not null && EmailCheck.DomainOf(old) == EmailCheck.DomainOf(email) && current.DkimSelector == selector;
        var next = current with
        {
            Name = name,
            Email = email,
            Organization = organization,
            PhysicalAddress = address,
            DkimSelector = selector,
            Spf = sameDomain && current.Spf,
            Dkim = sameDomain && current.Dkim,
            Dmarc = sameDomain && current.Dmarc,
            CheckedAt = sameDomain ? current.CheckedAt : null,
        };
        await settings.SaveAsync(MarketSettingsStore.Sender, next, request.Version, ct);
        return await SenderAsync(ct);
    }

    /// <summary>Consulta el DNS del dominio del remitente y guarda el semáforo de SPF, DKIM y DMARC.</summary>
    public async Task<Result<SenderDto>> CheckDomainAsync(CancellationToken ct)
    {
        var sender = await settings.SenderAsync(ct);
        if (sender.Email is null)
        {
            return MarketErrors.SenderDomainMissing;
        }

        var auth = await dns.CheckAsync(EmailCheck.DomainOf(sender.Email), sender.DkimSelector, ct);
        if (auth is null)
        {
            return MarketErrors.DnsUnavailable;
        }

        await settings.SaveAsync(MarketSettingsStore.Sender, sender with { Spf = auth.Spf, Dkim = auth.Dkim, Dmarc = auth.Dmarc, CheckedAt = stamper.Now }, null, ct);
        return await SenderAsync(ct);
    }

    /// <summary>Tras depurar la lista: las tasas de rebote y queja vuelven a contarse desde ahora.</summary>
    public async Task<SenderDto> ResumeAsync(CancellationToken ct)
    {
        var sender = await settings.SenderAsync(ct);
        await settings.SaveAsync(MarketSettingsStore.Sender, sender with { QualityResetAt = stamper.Now }, null, ct);
        return await SenderAsync(ct);
    }

    public async Task<PagedResult<SuppressionDto>> SuppressionsAsync(string? search, PageRequest page, CancellationToken ct)
    {
        var query = db.Suppressions.AsNoTracking();
        if (Texts.Clean(search)?.ToLowerInvariant() is { } term)
        {
            query = query.Where(s => s.Value.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(s => s.CreatedAt).Skip(page.Skip).Take(page.PageSize)
            .Select(s => new SuppressionDto(s.Id, s.Value.StartsWith("sha256:") ? "(persona olvidada)" : s.Value, s.Reason, s.Note, s.CreatedAt)).ToListAsync(ct);
        return new PagedResult<SuppressionDto>(items, page.Page, page.PageSize, total);
    }

    public async Task<Result<SuppressionDto>> AddSuppressionAsync(SuppressionRequest request, CancellationToken ct)
    {
        var raw = Texts.Clean(request.Value)?.ToLowerInvariant();
        var value = raw is null ? null : raw.StartsWith('@') ? (EmailCheck.DomainFromWebsite(raw[1..]) is { } d ? "@" + d : null) : EmailCheck.Normalize(raw);
        if (value is null)
        {
            return Error.Validation("cosecha.outreach.suppression_invalid", "Escriba un correo o un dominio que empiece con @.", new Dictionary<string, string[]> { ["value"] = ["Correo o @dominio."] });
        }

        var existing = await db.Suppressions.AsNoTracking().FirstOrDefaultAsync(s => s.Value == value, ct);
        if (existing is null)
        {
            existing = new Suppression { Value = value, Reason = SuppressionReason.DoNotContact, Note = Texts.Clean(request.Note) is { } note ? Texts.Truncate(note, 300) : null, CreatedAt = stamper.Now, CreatedBy = stamper.UserId };
            db.Suppressions.Add(existing);
            await StopByEmailAsync(value, "Agregado a la lista de supresión.", ct);
            await db.SaveChangesAsync(ct);
        }

        return new SuppressionDto(existing.Id, existing.Value, existing.Reason, existing.Note, existing.CreatedAt);
    }

    /// <summary>Quita una entrada manual («No contactar»). Las bajas, rebotes, quejas y olvidos no se quitan.</summary>
    public async Task<Result<bool>> RemoveSuppressionAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Suppressions.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (row is null)
        {
            return CosechaErrors.NotFound;
        }

        if (row.Reason != SuppressionReason.DoNotContact)
        {
            return MarketErrors.Blocked("Las bajas, rebotes, quejas y personas olvidadas no se quitan de la lista.");
        }

        db.Suppressions.Remove(row);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Baja desde el enlace del pie del correo (público). Bloquea el correo y detiene sus secuencias.</summary>
    public async Task<Result<bool>> UnsubscribeAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 32)
        {
            return MarketErrors.UnsubscribeNotFound;
        }

        var contact = await db.LeadContacts.FirstOrDefaultAsync(c => c.UnsubscribeToken == token, ct);
        if (contact is null)
        {
            return MarketErrors.UnsubscribeNotFound;
        }

        if (contact.Email is { } email && !await db.Suppressions.AnyAsync(s => s.Value == email, ct))
        {
            db.Suppressions.Add(new Suppression { Value = email, Reason = SuppressionReason.Unsubscribed, CreatedAt = stamper.Now });
        }

        await leads.StopEnrollmentsAsync(contact.LeadId, contact.Id, "Se dio de baja.", ct);
        market.Log(contact.LeadId, ActivityKind.Outreach, $"{contact.Name} se dio de baja desde el enlace del correo.", MarketChannel.Email, "Unsubscribed");
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<Result<bool>> StopWithOutcomeAsync(OutreachEnrollment enrollment, MessageOutcome outcome, string? note, CancellationToken ct)
    {
        var contact = await db.LeadContacts.AsNoTracking().FirstAsync(c => c.Id == enrollment.ContactId, ct);
        var lead = await db.Leads.FirstAsync(l => l.Id == enrollment.LeadId, ct);
        var reason = outcome switch
        {
            MessageOutcome.Bounced => SuppressionReason.Bounced,
            MessageOutcome.Unsubscribed => SuppressionReason.Unsubscribed,
            MessageOutcome.Complaint => SuppressionReason.Complaint,
            _ => (SuppressionReason?)null,
        };
        if (reason is { } why && contact.Email is { } email && !await db.Suppressions.AnyAsync(s => s.Value == email, ct))
        {
            db.Suppressions.Add(new Suppression { Value = email, Reason = why, Note = note, CreatedAt = stamper.Now, CreatedBy = stamper.UserId });
        }

        if (outcome == MessageOutcome.Replied && lead.Stage is LeadStage.New or LeadStage.Researched or LeadStage.Contacted)
        {
            lead.Stage = LeadStage.Replied;
            stamper.Updated(lead);
        }

        Message(enrollment, MarketChannel.Email, outcome);
        var text = outcome switch
        {
            MessageOutcome.Replied => "Respondió: la secuencia se detuvo.",
            MessageOutcome.Bounced => "El correo rebotó: queda en la lista de supresión.",
            MessageOutcome.Unsubscribed => "Pidió la baja: queda en la lista de supresión.",
            MessageOutcome.Complaint => "Se quejó: queda en la lista de supresión.",
            _ => "Secuencia detenida.",
        };
        await leads.StopEnrollmentsAsync(enrollment.LeadId, reason is null ? enrollment.ContactId : contact.Id, text, ct);
        if (enrollment.Status == EnrollmentStatus.Active)
        {
            enrollment.Status = EnrollmentStatus.Stopped;
            enrollment.StopReason = text;
            enrollment.NextDueOn = null;
        }

        market.Log(lead.Id, ActivityKind.Outreach, note is null ? text : $"{text} {note}", MarketChannel.Email, outcome.ToString());
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task StopByEmailAsync(string value, string reason, CancellationToken ct)
    {
        var contacts = value.StartsWith('@')
            ? await db.LeadContacts.AsNoTracking().Where(c => c.Email != null && c.Email.EndsWith(value)).ToListAsync(ct)
            : await db.LeadContacts.AsNoTracking().Where(c => c.Email == value).ToListAsync(ct);
        foreach (var contact in contacts)
        {
            await leads.StopEnrollmentsAsync(contact.LeadId, contact.Id, reason, ct);
        }
    }

    private void Message(OutreachEnrollment enrollment, MarketChannel channel, MessageOutcome outcome) =>
        db.OutreachMessages.Add(new OutreachMessage { EnrollmentId = enrollment.Id, Step = enrollment.NextStep, Channel = channel, Outcome = outcome, At = stamper.Now, By = stamper.UserId });

    private async Task<string?> KitLinkAsync(string origin, CancellationToken ct)
    {
        var kit = await settings.KitAsync(ct);
        var token = await db.KitLinks.AsNoTracking().Where(k => k.RevokedAt == null).Select(k => k.Token).FirstOrDefaultAsync(ct);
        return kit.Published && token is not null ? $"{origin}/cosecha/oferta/{token}" : null;
    }

    private static RecipientState RecipientOf(Lead lead, LeadContact contact, MarketChannel channel, IReadOnlySet<string> suppressed)
    {
        var basis = channel switch
        {
            MarketChannel.Email => contact.EmailBasis,
            MarketChannel.WhatsApp => contact.WhatsAppBasis,
            _ => contact.PhoneBasis,
        };
        var blocked = lead.Stage == LeadStage.DoNotContact || (contact.Email is { } email && suppressed.Contains(email));
        return new RecipientState(lead.Country, channel, contact.Email, contact.EmailIsRole, basis, blocked);
    }

    private static SenderState SenderStateOf(SenderSettings sender, OutreachMetrics metrics) =>
        new(
            sender.Name is not null && sender.Email is not null && sender.PhysicalAddress is not null,
            sender.Email is { } email && !EmailCheck.IsFreeDomain(EmailCheck.DomainOf(email)),
            sender.Spf, sender.Dkim, sender.Dmarc, metrics.BouncePct, metrics.ComplaintPct);

    private static Dictionary<string, string> Placeholders(Lead lead, LeadContact contact, SenderSettings sender, string? kit) => new(StringComparer.Ordinal)
    {
        ["{nombre}"] = contact.Name.Split(' ')[0],
        ["{organizacion}"] = lead.Organization,
        ["{pais}"] = lead.Country,
        ["{kit}"] = kit ?? "(publique el kit comercial para incluir el enlace)",
        ["{remitente}"] = string.Join(", ", new[] { sender.Name, sender.Organization }.Where(x => x is not null)),
    };

    private static string Fill(string template, Dictionary<string, string> values) =>
        values.Aggregate(template, (text, pair) => text.Replace(pair.Key, pair.Value, StringComparison.Ordinal));

    private static string Footer(string language, string country, SenderSettings sender, string unsubscribe)
    {
        var who = string.Join(" · ", new[] { sender.Organization ?? sender.Name, sender.PhysicalAddress }.Where(x => x is not null));
        var lines = language == "en"
            ? new List<string> { who, $"To stop receiving these emails: {unsubscribe}" }
            : new List<string> { who, $"Si no desea recibir más correos, dese de baja aquí: {unsubscribe}" };
        if (OutreachGuards.IsEurope(country))
        {
            lines.Add(language == "en"
                ? "We contact you on the basis of legitimate interest: your company trades fresh fruit and this is its published business address."
                : "Le contactamos por interés legítimo: su empresa comercia fruta fresca y este es su correo profesional publicado.");
        }

        return string.Join("\n", lines);
    }

    private static SenderDto ToDto(SenderSettings s, uint version)
    {
        var domain = s.Email is null ? null : EmailCheck.DomainOf(s.Email);
        var own = domain is not null && !EmailCheck.IsFreeDomain(domain);
        return new SenderDto(
            s.Name, s.Email, s.Organization, s.PhysicalAddress, s.DkimSelector, domain, own, s.Spf, s.Dkim, s.Dmarc, s.CheckedAt, s.WarmupStartedOn,
            s.Name is not null && s.Email is not null && s.PhysicalAddress is not null && own && s.Spf && s.Dkim && s.Dmarc, version);
    }

    private static (string? Name, string Language, List<OutreachStep> Steps) Validate(FieldErrors errors, SequenceRequest request)
    {
        var name = errors.RequiredText("name", request.Name, 2, 100);
        var language = Texts.Clean(request.Language) ?? "es";
        if (language is not ("es" or "en"))
        {
            errors.Add("language", "El idioma es español o inglés.");
        }

        var steps = new List<OutreachStep>();
        var input = request.Steps ?? [];
        if (input.Count is 0 or > MaxSteps)
        {
            errors.Add("steps", $"Indique entre 1 y {MaxSteps} pasos.");
        }

        var lastDay = -1;
        for (var i = 0; i < input.Count && i < MaxSteps; i++)
        {
            var step = input[i];
            if (step.Day < 0 || step.Day > 120 || step.Day <= lastDay)
            {
                errors.Add($"steps[{i}].day", "Los días van en orden creciente, de 0 a 120.");
            }

            lastDay = step.Day;
            var subject = errors.OptionalText($"steps[{i}].subject", step.Subject, 150) ?? string.Empty;
            var body = errors.RequiredText($"steps[{i}].body", step.Body, 5, 3000) ?? string.Empty;
            if (step.Channel == MarketChannel.Email && subject.Length == 0)
            {
                errors.Add($"steps[{i}].subject", "Un correo necesita asunto.");
            }

            steps.Add(step with { Subject = subject, Body = body });
        }

        return (name, language, steps);
    }
}
