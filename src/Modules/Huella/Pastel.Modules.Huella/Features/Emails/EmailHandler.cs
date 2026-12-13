using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Huella.Ai;
using Pastel.Modules.Huella.Cv;
using Pastel.Modules.Huella.Domain;
using Pastel.Modules.Huella.Features.AiTasks;
using Pastel.Modules.Huella.Features.Studio;
using Pastel.Modules.Huella.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Huella.Features.Emails;

internal sealed record EmailSummary(
    Guid Id,
    string Name,
    string Language,
    string Tone,
    string Source,
    DateTimeOffset? SentAt,
    Guid? OfferId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary><c>Body</c> es el cuerpo completo en texto plano (saludo, párrafos, despedida y firma), tal como se copia o se envía.</summary>
internal sealed record EmailView(EmailSummary Summary, EmailDoc Document, string Body, PairView? Pair);

/// <summary>Edición de un correo: destinatario (opcional), asunto, saludo, párrafos y despedida. La firma sale del banco.</summary>
internal sealed record EmailEditInput(
    string? To,
    string? Subject,
    string? Greeting,
    IReadOnlyList<string>? Paragraphs,
    string? Closing);

/// <summary>
/// Correos de postulación: redacción con IA desde el banco en crudo y la oferta (las mismas tres vías que el CV y la carta),
/// edición validada por el guardián de verdad y envío (que actualiza el historial de la oferta). El CV siempre va adjunto.
/// </summary>
internal sealed class EmailHandler(HuellaDbContext db, OwnerProfiles owners, BankLoader loader, OfferTracking tracking, AiAssistant ai, IClock clock)
{
    public const int MaxEmails = 5000;

    /// <summary>Tope duro del cuerpo al editar a mano; el recomendado (<see cref="EmailLimits.MaxTotal"/>) solo lo aplica la IA.</summary>
    private const int HardTotal = 2000;

    // ───────────────────────────── Lectura y edición ─────────────────────────────
    public async Task<Result<IReadOnlyList<EmailSummary>>> ListAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var emails = await db.ApplicationEmails.Where(e => e.ProfileId == profile.Value.Id).OrderByDescending(e => e.UpdatedAt).ToListAsync(cancellationToken);
        return emails.Select(SummaryOf).ToList();
    }

    public async Task<Result<EmailView>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        return loaded.IsFailure ? loaded.Error : await ViewOfAsync(loaded.Value.Email, loaded.Value.Document, cancellationToken);
    }

    public async Task<Result<EmailView>> SaveAsync(Guid id, EmailEditInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (email, document) = loaded.Value;
        var before = TextPairSync.SectionsOf(document);
        var errors = new FieldErrors();
        var subject = errors.RequiredLine("subject", input.Subject, EmailLimits.Subject);
        var greeting = errors.RequiredLine("greeting", input.Greeting, EmailLimits.Greeting);
        var closing = errors.RequiredLine("closing", input.Closing, EmailLimits.Closing);
        var to = errors.OptionalLine("to", input.To, EmailLimits.Address) ?? string.Empty;
        if (to.Length > 0 && !EmailFormat.IsAddress(to))
        {
            errors.Add("to", "Escriba un correo válido (por ejemplo, seleccion@empresa.com) o déjelo vacío.");
        }

        var paragraphs = new List<string>();
        var source = input.Paragraphs ?? [];
        if (source.Count is < EmailLimits.MinParagraphs or > EmailLimits.MaxParagraphs)
        {
            errors.Add("paragraphs", $"El correo lleva entre {EmailLimits.MinParagraphs} y {EmailLimits.MaxParagraphs} párrafos.");
        }

        for (var i = 0; i < Math.Min(source.Count, EmailLimits.MaxParagraphs); i++)
        {
            paragraphs.Add(errors.RequiredLine($"paragraphs[{i}]", source[i], EmailLimits.Paragraph));
        }

        if (!errors.Any && paragraphs.Sum(p => p.Length) > HardTotal)
        {
            errors.Add("paragraphs", $"El correo es demasiado largo: acórtelo (hasta unos {EmailLimits.MaxTotal} caracteres entre todos los párrafos se lee mejor).");
        }

        if (!errors.Any)
        {
            // Guardián de verdad: ninguna cifra que no esté en el banco o en la oferta.
            var profile = await owners.GetOrCreateAsync(cancellationToken);
            var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
            var records = await loader.LoadAsync(profile.Value.Id, cancellationToken);
            var bank = new AiBank(profile.Value, notes, records, clock.UtcNow.Year);
            var offerText = email.JobOfferId is { } offerId
                ? await db.JobOffers.Where(o => o.Id == offerId).Select(o => o.RawText).SingleOrDefaultAsync(cancellationToken) ?? string.Empty
                : string.Empty;
            var known = bank.Numbers.Concat(AchievementRules.Numbers(offerText)).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < paragraphs.Count; i++)
            {
                if (CvGuardian.ValidateWritten(paragraphs[i], EmailLimits.Paragraph, known, bank.Data) is { } reason)
                {
                    errors.Add($"paragraphs[{i}]", reason);
                }
            }
        }

        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        document.To = to;
        document.Subject = subject;
        document.Greeting = greeting;
        document.Paragraphs = paragraphs;
        document.Closing = closing;
        email.ContentJson = HuellaJson.Serialize(document);
        email.Source = "manual";
        email.UpdatedAt = clock.UtcNow;
        await RecordPairAsync(email, before, TextPairSync.SectionsOf(document), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewOfAsync(email, document, cancellationToken);
    }

    public async Task<Result<EmailView>> RenameAsync(Guid id, RenameInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var errors = new FieldErrors();
        var name = errors.RequiredLine("name", input.Name, EmailLimits.Name);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        loaded.Value.Email.Name = name;
        loaded.Value.Email.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewOfAsync(loaded.Value.Email, loaded.Value.Document, cancellationToken);
    }

    /// <summary>Marca el correo como enviado (o lo desmarca). Enviarlo a una oferta guardada la pasa a «postulada».</summary>
    public async Task<Result<EmailView>> SetSentAsync(Guid id, bool sent, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var email = loaded.Value.Email;
        email.SentAt = sent ? clock.UtcNow : null;
        email.UpdatedAt = clock.UtcNow;
        if (sent)
        {
            await tracking.MarkAppliedAsync(email.JobOfferId, email.ProfileId, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await ViewOfAsync(email, loaded.Value.Document, cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        db.ApplicationEmails.Remove(loaded.Value.Email);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // ───────────────────────────── IA: redactar el correo ─────────────────────────────
    private sealed record Prepared(Profile Profile, AiBank Bank, JobOffer Offer, EmailRequest Request, ApplicationEmail? Existing, string? Name);

    private async Task<Result<Prepared>> PrepareAsync(AiTaskInput input, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
        var records = await loader.LoadAsync(profile.Value.Id, cancellationToken);
        var bank = new AiBank(profile.Value, notes, records, clock.UtcNow.Year);
        if (!bank.HasContent)
        {
            return HuellaErrors.EmailRequiresContent;
        }

        ApplicationEmail? existing = null;
        if (input.VersionId is { } emailId)
        {
            existing = await db.ApplicationEmails.SingleOrDefaultAsync(e => e.Id == emailId && e.ProfileId == profile.Value.Id, cancellationToken);
            if (existing is null)
            {
                return HuellaErrors.NotFound;
            }
        }

        var errors = new FieldErrors();
        var tone = existing?.Tone ?? errors.OneOf("tone", input.Tone, LetterLimits.Tones.ToArray(), "formal");
        var languages = existing is not null
            ? [existing.Language]
            : (input.Languages ?? []).Select(l => (l ?? string.Empty).Trim().ToLowerInvariant()).Where(l => CvLimits.Languages.Contains(l)).Distinct().ToList();
        if (languages.Count == 0)
        {
            errors.Add("languages", "Elija si quiere el correo en español, en inglés o en ambos.");
        }

        var name = errors.OptionalLine("name", input.Name, EmailLimits.Name);
        var offerId = existing?.JobOfferId ?? input.OfferId;
        if (offerId is null)
        {
            errors.Add("offerId", "Elija la oferta a la que se postula con el correo.");
        }

        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        var offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        return offer is null
            ? HuellaErrors.NotFound
            : new Prepared(profile.Value, bank, offer, new EmailRequest(languages, tone), existing, name);
    }

    /// <summary>Prompt del correo: la oferta y el banco en crudo. Es el mismo texto para el proveedor configurado y para una IA externa.</summary>
    public async Task<Result<AiTaskPackage>> ComposePackageAsync(AiTaskInput input, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(input, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var p = prepared.Value;
        var analysis = OfferAnalyzer.Analyze(p.Offer.RawText, isFocus: false, p.Bank.Data);
        var package = EmailAi.BuildPackage(p.Bank, analysis, p.Offer.RawText, p.Offer.Title, p.Offer.Company, p.Request);
        var languages = string.Join("-", p.Request.Languages);
        return new AiTaskPackage(AiTaskHandler.Email, $"Correo de postulación ({string.Join(" + ", p.Request.Languages.Select(l => l.ToUpperInvariant()))})", $"huella-correo-{languages}", package.Prompt, package.Schema);
    }

    /// <summary>Aplica la respuesta de la IA: un correo por idioma (o reemplaza el indicado), siempre tras el guardián de verdad.</summary>
    public async Task<Result<AiTaskOutcome>> ComposeApplyAsync(AiTaskInput input, string? raw, Error invalid, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(input, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var p = prepared.Value;
        var (composed, parsedRejected) = EmailAi.Parse(raw, p.Bank, p.Offer.RawText, p.Offer.Title, p.Offer.Company, p.Request);
        if (composed.Count == 0)
        {
            return parsedRejected.Count == 0 ? invalid : new AiTaskOutcome(AiTaskHandler.Email, 0, parsedRejected, [], []);
        }

        // Un párrafo que nombra la empresa de otra oferta o una formación sin respaldo se regenera solo (o se quita).
        var rejected = parsedRejected.ToList();
        var others = await TextReview.OtherCompaniesAsync(db, p.Profile.Id, p.Offer.Id, p.Bank.Data, cancellationToken);
        var basePrompt = EmailAi.BuildPackage(p.Bank, OfferAnalyzer.Analyze(p.Offer.RawText, isFocus: false, p.Bank.Data), p.Offer.RawText, p.Offer.Title, p.Offer.Company, p.Request).Prompt;
        var known = p.Bank.Numbers.Concat(AchievementRules.Numbers(p.Offer.RawText)).ToHashSet(StringComparer.Ordinal);
        foreach (var item in composed)
        {
            await TextReview.RepairFactsAsync(item.Document.Paragraphs, item.Language, basePrompt, EmailLimits.Paragraph, EmailLimits.MinParagraphs, p.Offer.Company,
                others, p.Bank, known, prompt => ai.RunAsync(p.Profile, prompt, cancellationToken), rejected);
        }

        if (p.Existing is null)
        {
            var count = await db.ApplicationEmails.CountAsync(e => e.ProfileId == p.Profile.Id, cancellationToken);
            if (count + composed.Count > MaxEmails)
            {
                return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["name"] = [$"Puede guardar hasta {MaxEmails} correos. Elimine alguno para crear otro."] });
            }
        }

        var now = clock.UtcNow;
        var baseName = p.Name ?? $"Correo · {p.Offer.Title}{(p.Offer.Company is null ? string.Empty : " · " + p.Offer.Company)}";
        var ids = new List<Guid>();
        // Los dos correos (español e inglés) que se redactan juntos quedan emparejados para mantenerse al día entre sí.
        Guid? pairId = p.Existing is null && composed.Count == 2 ? Guid.CreateVersion7() : null;
        foreach (var item in composed)
        {
            var email = p.Existing;
            if (email is null)
            {
                email = new ApplicationEmail
                {
                    Id = Guid.CreateVersion7(),
                    ProfileId = p.Profile.Id,
                    PairId = pairId,
                    JobOfferId = p.Offer.Id,
                    Name = Trim(composed.Count > 1 ? $"{baseName} · {item.Language.ToUpperInvariant()}" : baseName, EmailLimits.Name),
                    Language = item.Language,
                    Tone = p.Request.Tone,
                    CreatedAt = now,
                };
                db.ApplicationEmails.Add(email);
            }

            if (p.Existing is not null && HuellaJson.Deserialize<EmailDoc>(email.ContentJson) is { } previous)
            {
                await RecordPairAsync(email, TextPairSync.SectionsOf(previous), TextPairSync.SectionsOf(item.Document), cancellationToken);
            }

            email.ContentJson = HuellaJson.Serialize(item.Document);
            email.Source = "ai";
            email.UpdatedAt = now;
            ids.Add(email.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        return new AiTaskOutcome(AiTaskHandler.Email, composed.Count, rejected, ids, []);
    }

    // ───────────────────────────── Apoyo ─────────────────────────────
    // ───────────────────────────── Revisión compacta, edición parcial y regeneración de un párrafo ─────────────────────────────
    private async Task<BankData> BankDataAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
        var records = await loader.LoadAsync(profile.Value.Id, cancellationToken);
        return new AiBank(profile.Value, notes, records, clock.UtcNow.Year).Data;
    }

    /// <summary>Vista compacta: destinatario, asunto, saludo, párrafos con id, despedida y el lint.</summary>
    public async Task<Result<TextReviewView>> ReviewAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        return loaded.IsFailure ? loaded.Error : await ReviewOfAsync(id, loaded.Value.Document, cancellationToken);
    }

    private async Task<TextReviewView> ReviewOfAsync(Guid id, EmailDoc doc, CancellationToken cancellationToken)
    {
        var bank = await BankDataAsync(cancellationToken);
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var offerId = await db.ApplicationEmails.Where(e => e.Id == id).Select(e => e.JobOfferId).SingleOrDefaultAsync(cancellationToken);
        var others = await TextReview.OtherCompaniesAsync(db, profile.Value.Id, offerId, bank, cancellationToken);
        var lint = CvLint.CheckText(doc.Subject, doc.Greeting, doc.Paragraphs, doc.Closing, bank, EmailLimits.Subject, EmailLimits.Greeting, EmailLimits.Paragraph, EmailLimits.Closing, others);
        return TextReview.View(id, doc.Language, doc.To, [], doc.Subject, doc.Greeting, doc.Paragraphs, doc.Closing, null, lint);
    }

    /// <summary>Edición parcial (destinatario, asunto, saludo, despedida y párrafos por id): pasa por el mismo guardado validado.</summary>
    public async Task<Result<TextReviewView>> PatchAsync(Guid id, TextPatchInput input, CancellationToken cancellationToken)
    {
        if (TextReview.IsEmpty(input))
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["patch"] = ["Indique qué cambiar: to, subject, greeting, closing o paragraphs."] });
        }

        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var doc = loaded.Value.Document;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var paragraphs = TextReview.Merge(doc.Paragraphs, input, errors);
        if (errors.Count > 0)
        {
            return HuellaErrors.Invalid(errors);
        }

        var saved = await SaveAsync(id, new EmailEditInput(input.To ?? doc.To, input.Subject ?? doc.Subject, input.Greeting ?? doc.Greeting, paragraphs, input.Closing ?? doc.Closing), cancellationToken);
        return saved.IsFailure ? saved.Error : await ReviewOfAsync(id, saved.Value.Document, cancellationToken);
    }

    /// <summary>Regenera un solo párrafo con el mismo banco, la misma oferta y las mismas reglas del correo; lo guarda si pasa.</summary>
    public async Task<Result<TextReviewView>> RegenerateAsync(Guid id, RegenerateInput input, CancellationToken cancellationToken)
    {
        var instructions = TextInput.CleanLine(input.Instructions);
        if (TextReview.CheckInstructions(instructions) is { } tooLong)
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["instructions"] = [tooLong] });
        }

        if ((input.Section ?? "paragraph").Trim().ToLowerInvariant() != "paragraph")
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["section"] = ["En un correo solo se regenera un párrafo (section: paragraph)."] });
        }

        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (email, doc) = loaded.Value;
        if (CvLint.ParagraphIndex(input.ParagraphId, doc.Paragraphs.Count) is not { } index)
        {
            return HuellaErrors.NotFound;
        }

        var package = await ComposePackageAsync(new AiTaskInput(null, null, null, null, null, null, email.Id, null, null), cancellationToken);
        if (package.IsFailure)
        {
            return package.Error;
        }

        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var prompt = CvLint.WithInstructions(CvBulletAi.ParagraphPrompt(package.Value.Prompt, doc.Paragraphs, index, EmailLimits.Paragraph, doc.Language), instructions);
        var answer = await ai.RunAsync(profile.Value, prompt, cancellationToken);
        if (answer.IsFailure)
        {
            return answer.Error;
        }

        if (CvBulletAi.Read(answer.Value) is not { } raw)
        {
            return HuellaErrors.AiProviderInvalidJson;
        }

        var text = TextInput.CleanLine(raw);
        var bankData = await BankDataAsync(cancellationToken);
        var others = await TextReview.OtherCompaniesAsync(db, profile.Value.Id, email.JobOfferId, bankData, cancellationToken);
        if ((CvLint.SentenceProblem(text) ?? CvLint.FactProblem(text, bankData, others)) is { } problem)
        {
            return HuellaErrors.LineRejected(problem);
        }

        var paragraphs = doc.Paragraphs.ToList();
        paragraphs[index] = text;
        var saved = await SaveAsync(id, new EmailEditInput(doc.To, doc.Subject, doc.Greeting, paragraphs, doc.Closing), cancellationToken);
        return saved.IsFailure ? saved.Error : await ReviewOfAsync(id, saved.Value.Document, cancellationToken);
    }

    private async Task<Result<(ApplicationEmail Email, EmailDoc Document)>> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var email = await db.ApplicationEmails.SingleOrDefaultAsync(e => e.Id == id && e.ProfileId == profile.Value.Id, cancellationToken);
        var document = email is null ? null : HuellaJson.Deserialize<EmailDoc>(email.ContentJson);
        if (email is null || document is null)
        {
            return HuellaErrors.NotFound;
        }

        return (email, document);
    }

    private async Task<EmailView> ViewOfAsync(ApplicationEmail email, EmailDoc document, CancellationToken cancellationToken)
    {
        PairView? pair = null;
        if (email.PairId is { } pairId)
        {
            var twin = await db.ApplicationEmails.AsNoTracking()
                .Where(e => e.ProfileId == email.ProfileId && e.PairId == pairId && e.Id != email.Id)
                .Select(e => new { e.Id, e.Language, e.Name, e.PairPendingJson })
                .FirstOrDefaultAsync(cancellationToken);
            if (twin is not null)
            {
                pair = new PairView(twin.Id, twin.Language, twin.Name, !string.IsNullOrEmpty(email.PairPendingJson), !string.IsNullOrEmpty(twin.PairPendingJson));
            }
        }

        return new(SummaryOf(email), document, EmailFormat.BodyText(document), pair);
    }

    // ───────────────────────────── Pareja es/en ─────────────────────────────
    /// <summary>
    /// Anota en el correo hermano (si lo hay) las secciones que esta edición cambió. Se guarda con el mismo
    /// <c>SaveChanges</c> que el cambio; la IA las refleja después (<see cref="SyncPairAsync"/>).
    /// </summary>
    private async Task RecordPairAsync(ApplicationEmail email, IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after, CancellationToken cancellationToken)
    {
        if (email.PairId is not { } pairId)
        {
            return;
        }

        var twin = await db.ApplicationEmails.FirstOrDefaultAsync(e => e.ProfileId == email.ProfileId && e.PairId == pairId && e.Id != email.Id, cancellationToken);
        if (twin is not null)
        {
            twin.PairPendingJson = TextPairSync.WritePending(TextPairSync.Record(TextPairSpec.Email, TextPairSync.ReadPending(twin.PairPendingJson), before, after));
        }
    }

    /// <summary>
    /// Pone al día este correo con lo que se cambió en su pareja (el redactado junto en el otro idioma): la IA configurada deja
    /// las secciones afectadas como traducción fiel y conserva el resto tal cual. Se valida todo (mismo número de párrafos,
    /// topes, ninguna cifra nueva); lo que no pasa se rechaza y queda pendiente para reintentar.
    /// </summary>
    public async Task<Result<AiTaskOutcome>> SyncPairAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (target, targetDoc) = loaded.Value;
        var pending = TextPairSync.ReadPending(target.PairPendingJson);
        if (target.PairId is not { } pairId || pending.Count == 0)
        {
            return HuellaErrors.PairNothingPending;
        }

        var source = await db.ApplicationEmails.FirstOrDefaultAsync(e => e.ProfileId == target.ProfileId && e.PairId == pairId && e.Id != target.Id, cancellationToken);
        var sourceDoc = source is null ? null : HuellaJson.Deserialize<EmailDoc>(source.ContentJson);
        if (source is null || sourceDoc is null)
        {
            target.PairId = null;
            target.PairPendingJson = null;
            await db.SaveChangesAsync(cancellationToken);
            return HuellaErrors.PairMissing;
        }

        var plan = TextPairSync.Plan(TextPairSpec.Email, TextPairSync.SectionsOf(sourceDoc), TextPairSync.SectionsOf(targetDoc), pending, source.Language, target.Language);
        string? raw = null;
        if (plan.Prompt is not null)
        {
            var profile = await owners.GetOrCreateAsync(cancellationToken);
            if (profile.IsFailure)
            {
                return profile.Error;
            }

            var answer = await ai.RunAsync(profile.Value, plan.Prompt, cancellationToken);
            if (answer.IsFailure)
            {
                return answer.Error;
            }

            raw = answer.Value;
        }

        var result = TextPairSync.Apply(plan, raw);
        if (result.Applied.Count == 0)
        {
            return new AiTaskOutcome("email-sync", 0, result.Rejected, [], []);
        }

        TextPairSync.Write(targetDoc, result.Values);
        if (targetDoc.Paragraphs.Sum(p => p.Length) > HardTotal)
        {
            return new AiTaskOutcome("email-sync", 0, [.. result.Rejected, "La traducción es demasiado larga. No se cambió nada: acorte el texto del otro correo o edite este a mano."], [], []);
        }

        target.ContentJson = HuellaJson.Serialize(targetDoc);
        target.PairPendingJson = TextPairSync.WritePending(result.Remaining);
        target.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new AiTaskOutcome("email-sync", result.Applied.Count, result.Rejected, [target.Id], result.Applied);
    }

    private static EmailSummary SummaryOf(ApplicationEmail e) =>
        new(e.Id, e.Name, e.Language, e.Tone, e.Source, e.SentAt, e.JobOfferId, e.CreatedAt, e.UpdatedAt);

    private static string Trim(string value, int max) => value.Length > max ? value[..max] : value;
}
