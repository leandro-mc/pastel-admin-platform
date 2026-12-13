using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Huella.Ai;
using Pastel.Modules.Huella.Cv;
using Pastel.Modules.Huella.Domain;
using Pastel.Modules.Huella.Features.AiTasks;
using Pastel.Modules.Huella.Features.Studio;
using Pastel.Modules.Huella.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Huella.Features.Letters;

internal sealed record LetterSummary(
    Guid Id,
    string Name,
    string Language,
    string Tone,
    string Source,
    DateTimeOffset? SentAt,
    Guid? OfferId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

internal sealed record LetterView(LetterSummary Summary, LetterDoc Document, bool PdfAvailable, LetterFit Fit, PairView? Pair);

/// <summary>Edición de una carta: asunto, saludo, párrafos, despedida, fecha (<c>AAAA-MM-DD</c>), destinatario y tipo de letra. Nombre y contacto salen del banco.</summary>
internal sealed record LetterEditInput(
    string? Subject,
    string? Greeting,
    IReadOnlyList<string>? Paragraphs,
    string? Closing,
    string? Date = null,
    IReadOnlyList<string>? Recipient = null,
    string? Font = null);

/// <summary>
/// Cartas de presentación: redacción con IA desde el banco en crudo y la oferta (las mismas tres vías que el CV), edición
/// validada por el guardián de verdad, envío (que actualiza el historial de la oferta) y descarga en PDF o Word.
/// </summary>
internal sealed class LetterHandler(HuellaDbContext db, OwnerProfiles owners, BankLoader loader, ICvRenderer renderer, OfferTracking tracking, AiAssistant ai, IClock clock)
{
    public const int MaxLetters = 5000;

    // ───────────────────────────── Lectura y edición ─────────────────────────────
    public async Task<Result<IReadOnlyList<LetterSummary>>> ListAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var letters = await db.CoverLetters.Where(l => l.ProfileId == profile.Value.Id).OrderByDescending(l => l.UpdatedAt).ToListAsync(cancellationToken);
        return letters.Select(SummaryOf).ToList();
    }

    public async Task<Result<LetterView>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        return loaded.IsFailure ? loaded.Error : await ViewAsync(loaded.Value.Letter, loaded.Value.Document, cancellationToken);
    }

    public async Task<Result<LetterView>> SaveAsync(Guid id, LetterEditInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (letter, document) = loaded.Value;
        var before = TextPairSync.SectionsOf(document);
        var errors = new FieldErrors();
        var subject = errors.RequiredLine("subject", input.Subject, LetterLimits.Subject);
        var greeting = errors.RequiredLine("greeting", input.Greeting, LetterLimits.Greeting);
        var closing = errors.RequiredLine("closing", input.Closing, LetterLimits.Closing);
        var paragraphs = new List<string>();
        var source = input.Paragraphs ?? [];
        if (source.Count is < LetterLimits.MinParagraphs or > LetterLimits.MaxParagraphs)
        {
            errors.Add("paragraphs", $"La carta lleva entre {LetterLimits.MinParagraphs} y {LetterLimits.MaxParagraphs} párrafos.");
        }

        for (var i = 0; i < Math.Min(source.Count, LetterLimits.MaxParagraphs); i++)
        {
            paragraphs.Add(errors.RequiredLine($"paragraphs[{i}]", source[i], LetterLimits.Paragraph));
        }

        var date = document.Date;
        if (!string.IsNullOrWhiteSpace(input.Date))
        {
            if (DateOnly.TryParseExact(input.Date.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed) && parsed.Year is >= 2000 and <= 2100)
            {
                date = parsed.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                errors.Add("date", "Escriba una fecha válida.");
            }
        }

        var font = errors.OneOf("font", input.Font, LetterLimits.Fonts.ToArray(), document.Font);
        var recipient = document.Recipient;
        if (input.Recipient is not null)
        {
            recipient = [];
            if (input.Recipient.Count > LetterLimits.RecipientLines)
            {
                errors.Add("recipient", $"El destinatario lleva como máximo {LetterLimits.RecipientLines} líneas.");
            }

            for (var i = 0; i < Math.Min(input.Recipient.Count, LetterLimits.RecipientLines); i++)
            {
                if (errors.OptionalLine($"recipient[{i}]", input.Recipient[i], LetterLimits.RecipientLine) is { } line)
                {
                    recipient.Add(line);
                }
            }
        }

        // Regla de una sola página: la carta nunca se encoge, así que si no cabe se pide acortar el texto.
        var paper = await PaperAsync(cancellationToken);
        var candidate = new LetterDoc
        {
            Language = document.Language,
            Location = document.Location,
            Contact = document.Contact,
            Recipient = recipient,
            Subject = subject,
            Greeting = greeting,
            Paragraphs = paragraphs,
            Closing = closing,
        };
        if (!errors.Any && !LetterLayout.Fit(candidate, font, paper).Fits)
        {
            var fit = LetterLayout.Fit(candidate, font, paper);
            errors.Add("paragraphs", $"La carta no cabe en una página con este tipo de letra: ocupa {fit.Used:0.#} de {fit.Capacity} renglones. Acorte el texto (hasta unos {fit.BodyMax} caracteres entre todos los párrafos) o quite un párrafo.");
        }

        if (!errors.Any)
        {
            // Guardián de verdad: ninguna cifra que no esté en el banco o en la oferta.
            var profile = await owners.GetOrCreateAsync(cancellationToken);
            var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
            var records = await loader.LoadAsync(profile.Value.Id, cancellationToken);
            var bank = new AiBank(profile.Value, notes, records, clock.UtcNow.Year);
            var offerText = letter.JobOfferId is { } offerId
                ? await db.JobOffers.Where(o => o.Id == offerId).Select(o => o.RawText).SingleOrDefaultAsync(cancellationToken) ?? string.Empty
                : string.Empty;
            var known = bank.Numbers.Concat(AchievementRules.Numbers(offerText)).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < paragraphs.Count; i++)
            {
                if (CvGuardian.ValidateWritten(paragraphs[i], LetterLimits.Paragraph, known, bank.Data) is { } reason)
                {
                    errors.Add($"paragraphs[{i}]", reason);
                }
            }
        }

        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        document.Subject = subject;
        document.Greeting = greeting;
        document.Paragraphs = paragraphs;
        document.Closing = closing;
        document.Date = date;
        document.Font = font;
        document.Recipient = recipient;
        letter.ContentJson = HuellaJson.Serialize(document);
        letter.Source = "manual";
        letter.UpdatedAt = clock.UtcNow;
        await RecordPairAsync(letter, before, TextPairSync.SectionsOf(document), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(letter, document, cancellationToken);
    }

    public async Task<Result<LetterView>> RenameAsync(Guid id, RenameInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var errors = new FieldErrors();
        var name = errors.RequiredLine("name", input.Name, LetterLimits.Name);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        loaded.Value.Letter.Name = name;
        loaded.Value.Letter.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(loaded.Value.Letter, loaded.Value.Document, cancellationToken);
    }

    /// <summary>Marca la carta como enviada (o la desmarca). Enviarla a una oferta guardada la pasa a «postulada».</summary>
    public async Task<Result<LetterView>> SetSentAsync(Guid id, bool sent, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var letter = loaded.Value.Letter;
        letter.SentAt = sent ? clock.UtcNow : null;
        letter.UpdatedAt = clock.UtcNow;
        if (sent)
        {
            await tracking.MarkAppliedAsync(letter.JobOfferId, letter.ProfileId, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(letter, loaded.Value.Document, cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        db.CoverLetters.Remove(loaded.Value.Letter);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // ───────────────────────────── Descarga ─────────────────────────────
    public async Task<Result<byte[]>> RenderPdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        return await renderer.RenderLetterPdfAsync(loaded.Value.Document, await PaperAsync(cancellationToken), cancellationToken);
    }

    public async Task<Result<byte[]>> RenderDocxAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        return LetterDocx.Build(loaded.Value.Document, await PaperAsync(cancellationToken));
    }

    // ───────────────────────────── IA: redactar la carta ─────────────────────────────
    private sealed record Prepared(Profile Profile, AiBank Bank, JobOffer Offer, LetterRequest Request, CoverLetter? Existing, string? Name, DateOnly Today, string Paper, string? RecipientName = null, string? RecipientRole = null);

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
            return HuellaErrors.LetterRequiresContent;
        }

        CoverLetter? existing = null;
        if (input.VersionId is { } letterId)
        {
            existing = await db.CoverLetters.SingleOrDefaultAsync(l => l.Id == letterId && l.ProfileId == profile.Value.Id, cancellationToken);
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
            errors.Add("languages", "Elija si quiere la carta en español, en inglés o en ambos.");
        }

        var name = errors.OptionalLine("name", input.Name, LetterLimits.Name);
        var recipientName = errors.OptionalLine("recipientName", input.RecipientName, LetterLimits.RecipientLine);
        var recipientRole = errors.OptionalLine("recipientRole", input.RecipientRole, LetterLimits.RecipientLine);
        var offerId = existing?.JobOfferId ?? input.OfferId;
        if (offerId is null)
        {
            errors.Add("offerId", "Elija la oferta para la que escribe la carta.");
        }

        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        var offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        return offer is null
            ? HuellaErrors.NotFound
            : new Prepared(profile.Value, bank, offer, new LetterRequest(languages, tone), existing, name, TodayOf(input.Today), notes.PreferredPaper.Length > 0 ? notes.PreferredPaper : "letter", recipientName, recipientRole);
    }

    /// <summary>Prompt de la carta: la oferta y el banco en crudo. Es el mismo texto para el proveedor configurado y para una IA externa.</summary>
    public async Task<Result<AiTaskPackage>> ComposePackageAsync(AiTaskInput input, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(input, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var p = prepared.Value;
        var analysis = OfferAnalyzer.Analyze(p.Offer.RawText, isFocus: false, p.Bank.Data);
        var package = LetterAi.BuildPackage(p.Bank, analysis, p.Offer.RawText, p.Offer.Title, p.Offer.Company, p.Paper, p.Request, p.RecipientName);
        var languages = string.Join("-", p.Request.Languages);
        return new AiTaskPackage(AiTaskHandler.Letter, $"Carta de presentación ({string.Join(" + ", p.Request.Languages.Select(l => l.ToUpperInvariant()))})", $"huella-carta-{languages}", package.Prompt, package.Schema);
    }

    /// <summary>Aplica la respuesta de la IA: una carta por idioma (o reemplaza la indicada), siempre tras el guardián de verdad.</summary>
    public async Task<Result<AiTaskOutcome>> ComposeApplyAsync(AiTaskInput input, string? raw, Error invalid, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(input, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var p = prepared.Value;
        var (composed, parsedRejected) = LetterAi.Parse(raw, p.Bank, p.Offer.RawText, p.Offer.Title, p.Offer.Company, p.Today, p.Paper, p.Request);
        if (composed.Count == 0)
        {
            return parsedRejected.Count == 0 ? invalid : new AiTaskOutcome(AiTaskHandler.Letter, 0, parsedRejected, [], []);
        }

        // Un párrafo que nombra la empresa de otra oferta o una formación sin respaldo se regenera solo (o se quita).
        var rejected = parsedRejected.ToList();
        var others = await TextReview.OtherCompaniesAsync(db, p.Profile.Id, p.Offer.Id, p.Bank.Data, cancellationToken);
        var basePrompt = LetterAi.BuildPackage(p.Bank, OfferAnalyzer.Analyze(p.Offer.RawText, isFocus: false, p.Bank.Data), p.Offer.RawText, p.Offer.Title, p.Offer.Company, p.Paper, p.Request, p.RecipientName).Prompt;
        var known = p.Bank.Numbers.Concat(AchievementRules.Numbers(p.Offer.RawText)).ToHashSet(StringComparer.Ordinal);
        foreach (var item in composed)
        {
            await TextReview.RepairFactsAsync(item.Document.Paragraphs, item.Language, basePrompt, LetterLimits.Paragraph, LetterLimits.MinParagraphs, p.Offer.Company,
                others, p.Bank, known, prompt => ai.RunAsync(p.Profile, prompt, cancellationToken), rejected);
        }

        if (p.Existing is null)
        {
            var count = await db.CoverLetters.CountAsync(l => l.ProfileId == p.Profile.Id, cancellationToken);
            if (count + composed.Count > MaxLetters)
            {
                return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["name"] = [$"Puede guardar hasta {MaxLetters} cartas. Elimine alguna para crear otra."] });
            }
        }

        var now = clock.UtcNow;
        var baseName = p.Name ?? $"Carta · {p.Offer.Title}{(p.Offer.Company is null ? string.Empty : " · " + p.Offer.Company)}";
        var ids = new List<Guid>();
        // Las dos cartas (español e inglés) que se redactan juntas quedan emparejadas para mantenerse al día entre sí.
        Guid? pairId = p.Existing is null && composed.Count == 2 ? Guid.CreateVersion7() : null;
        foreach (var item in composed)
        {
            var letter = p.Existing;
            if (letter is null)
            {
                letter = new CoverLetter
                {
                    Id = Guid.CreateVersion7(),
                    ProfileId = p.Profile.Id,
                    PairId = pairId,
                    JobOfferId = p.Offer.Id,
                    Name = Trim(composed.Count > 1 ? $"{baseName} · {item.Language.ToUpperInvariant()}" : baseName, LetterLimits.Name),
                    Language = item.Language,
                    Tone = p.Request.Tone,
                    CreatedAt = now,
                };
                db.CoverLetters.Add(letter);
            }

            if (p.Existing is not null && HuellaJson.Deserialize<LetterDoc>(letter.ContentJson) is { } previous)
            {
                await RecordPairAsync(letter, TextPairSync.SectionsOf(previous), TextPairSync.SectionsOf(item.Document), cancellationToken);
            }

            if (p.RecipientName is not null)
            {
                // Destinatario con nombre (y cargo, si se indicó) sobre la empresa; sin nombre queda el equipo de selección.
                item.Document.Recipient = [p.RecipientName, .. p.RecipientRole is null ? Array.Empty<string>() : [p.RecipientRole], .. p.Offer.Company is null ? Array.Empty<string>() : [p.Offer.Company]];
            }

            letter.ContentJson = HuellaJson.Serialize(item.Document);
            letter.Source = "ai";
            letter.UpdatedAt = now;
            ids.Add(letter.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        return new AiTaskOutcome(AiTaskHandler.Letter, composed.Count, rejected, ids, []);
    }

    // ───────────────────────────── Revisión compacta, edición parcial y regeneración de un párrafo ─────────────────────────────
    private async Task<BankData> BankDataAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
        var records = await loader.LoadAsync(profile.Value.Id, cancellationToken);
        return new AiBank(profile.Value, notes, records, clock.UtcNow.Year).Data;
    }

    /// <summary>Vista compacta: destinatario, asunto, saludo, párrafos con id, despedida, si cabe en una página y el lint.</summary>
    public async Task<Result<TextReviewView>> ReviewAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        return loaded.IsFailure ? loaded.Error : await ReviewOfAsync(id, loaded.Value.Document, cancellationToken);
    }

    private async Task<TextReviewView> ReviewOfAsync(Guid id, LetterDoc doc, CancellationToken cancellationToken)
    {
        var bank = await BankDataAsync(cancellationToken);
        var fit = LetterLayout.Fit(doc, doc.Font, await PaperAsync(cancellationToken));
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var offerId = await db.CoverLetters.Where(l => l.Id == id).Select(l => l.JobOfferId).SingleOrDefaultAsync(cancellationToken);
        var others = await TextReview.OtherCompaniesAsync(db, profile.Value.Id, offerId, bank, cancellationToken);
        var lint = CvLint.CheckText(doc.Subject, doc.Greeting, doc.Paragraphs, doc.Closing, bank, LetterLimits.Subject, LetterLimits.Greeting, LetterLimits.Paragraph, LetterLimits.Closing, others);
        if (!fit.Fits)
        {
            lint.Add(new("layout", null, $"No cabe en una página ({fit.Used:0.#} de {fit.Capacity} renglones)."));
        }

        return TextReview.View(id, doc.Language, null, doc.Recipient, doc.Subject, doc.Greeting, doc.Paragraphs, doc.Closing, fit.Fits, lint);
    }

    /// <summary>Edición parcial (asunto, saludo, despedida, destinatario y párrafos por id): pasa por el mismo guardado validado (una página, guardián).</summary>
    public async Task<Result<TextReviewView>> PatchAsync(Guid id, TextPatchInput input, CancellationToken cancellationToken)
    {
        if (TextReview.IsEmpty(input))
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["patch"] = ["Indique qué cambiar: subject, greeting, closing, recipient o paragraphs."] });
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

        var saved = await SaveAsync(id, new LetterEditInput(input.Subject ?? doc.Subject, input.Greeting ?? doc.Greeting, paragraphs, input.Closing ?? doc.Closing, Recipient: input.Recipient), cancellationToken);
        return saved.IsFailure ? saved.Error : await ReviewOfAsync(id, saved.Value.Document, cancellationToken);
    }

    /// <summary>Regenera un solo párrafo con el mismo banco, la misma oferta y las mismas reglas de la carta; lo guarda si pasa.</summary>
    public async Task<Result<TextReviewView>> RegenerateAsync(Guid id, RegenerateInput input, CancellationToken cancellationToken)
    {
        var instructions = TextInput.CleanLine(input.Instructions);
        if (TextReview.CheckInstructions(instructions) is { } tooLong)
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["instructions"] = [tooLong] });
        }

        if ((input.Section ?? "paragraph").Trim().ToLowerInvariant() != "paragraph")
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["section"] = ["En una carta solo se regenera un párrafo (section: paragraph)."] });
        }

        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (letter, doc) = loaded.Value;
        if (CvLint.ParagraphIndex(input.ParagraphId, doc.Paragraphs.Count) is not { } index)
        {
            return HuellaErrors.NotFound;
        }

        var package = await ComposePackageAsync(new AiTaskInput(null, null, null, null, null, null, letter.Id, null, null), cancellationToken);
        if (package.IsFailure)
        {
            return package.Error;
        }

        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var prompt = CvLint.WithInstructions(CvBulletAi.ParagraphPrompt(package.Value.Prompt, doc.Paragraphs, index, LetterLimits.Paragraph, doc.Language), instructions);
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
        var others = await TextReview.OtherCompaniesAsync(db, profile.Value.Id, letter.JobOfferId, bankData, cancellationToken);
        if ((CvLint.SentenceProblem(text) ?? CvLint.FactProblem(text, bankData, others)) is { } problem)
        {
            return HuellaErrors.LineRejected(problem);
        }

        var paragraphs = doc.Paragraphs.ToList();
        paragraphs[index] = text;
        var saved = await SaveAsync(id, new LetterEditInput(doc.Subject, doc.Greeting, paragraphs, doc.Closing), cancellationToken);
        return saved.IsFailure ? saved.Error : await ReviewOfAsync(id, saved.Value.Document, cancellationToken);
    }

    // ───────────────────────────── Apoyo ─────────────────────────────
    private async Task<Result<(CoverLetter Letter, LetterDoc Document)>> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var letter = await db.CoverLetters.SingleOrDefaultAsync(l => l.Id == id && l.ProfileId == profile.Value.Id, cancellationToken);
        var document = letter is null ? null : HuellaJson.Deserialize<LetterDoc>(letter.ContentJson);
        if (letter is null || document is null)
        {
            return HuellaErrors.NotFound;
        }

        // Cartas anteriores al formato formal: la fecha es la de su creación y el tipo de letra, Times New Roman.
        if (document.Date.Length == 0)
        {
            document.Date = DateOnly.FromDateTime(letter.CreatedAt.UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }

        if (!LetterLimits.Fonts.Contains(document.Font))
        {
            document.Font = "times";
        }

        LetterFormat.Normalize(document);

        return (letter, document);
    }

    private async Task<string> PaperAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var notes = profile.IsSuccess ? await owners.GetNotesAsync(profile.Value, cancellationToken) : null;
        return notes is { PreferredPaper.Length: > 0 } ? notes.PreferredPaper : "letter";
    }

    /// <summary>
    /// La fecha de la carta es la de hoy de quien la pide (el navegador la envía, porque el servidor trabaja en UTC y de noche
    /// en Costa Rica ya sería «mañana»); si no llega o se aleja más de un día de UTC, se usa la de UTC.
    /// </summary>
    private DateOnly TodayOf(string? hint)
    {
        var utc = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        return DateOnly.TryParseExact(hint, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var local)
            && Math.Abs(local.DayNumber - utc.DayNumber) <= 1
            ? local
            : utc;
    }

    private async Task<LetterView> ViewAsync(CoverLetter letter, LetterDoc document, CancellationToken cancellationToken)
    {
        PairView? pair = null;
        if (letter.PairId is { } pairId)
        {
            var twin = await db.CoverLetters.AsNoTracking()
                .Where(l => l.ProfileId == letter.ProfileId && l.PairId == pairId && l.Id != letter.Id)
                .Select(l => new { l.Id, l.Language, l.Name, l.PairPendingJson })
                .FirstOrDefaultAsync(cancellationToken);
            if (twin is not null)
            {
                pair = new PairView(twin.Id, twin.Language, twin.Name, !string.IsNullOrEmpty(letter.PairPendingJson), !string.IsNullOrEmpty(twin.PairPendingJson));
            }
        }

        return new(SummaryOf(letter), document, renderer.IsAvailable, LetterLayout.Fit(document, document.Font, await PaperAsync(cancellationToken)), pair);
    }

    // ───────────────────────────── Pareja es/en ─────────────────────────────
    /// <summary>
    /// Anota en la carta hermana (si la hay) las secciones que esta edición cambió. Se guarda con el mismo
    /// <c>SaveChanges</c> que el cambio; la IA las refleja después (<see cref="SyncPairAsync"/>).
    /// </summary>
    private async Task RecordPairAsync(CoverLetter letter, IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after, CancellationToken cancellationToken)
    {
        if (letter.PairId is not { } pairId)
        {
            return;
        }

        var twin = await db.CoverLetters.FirstOrDefaultAsync(l => l.ProfileId == letter.ProfileId && l.PairId == pairId && l.Id != letter.Id, cancellationToken);
        if (twin is not null)
        {
            twin.PairPendingJson = TextPairSync.WritePending(TextPairSync.Record(TextPairSpec.Letter, TextPairSync.ReadPending(twin.PairPendingJson), before, after));
        }
    }

    /// <summary>
    /// Pone al día esta carta con lo que se cambió en su pareja (la redactada junta en el otro idioma): la IA configurada deja
    /// las secciones afectadas como traducción fiel y conserva el resto tal cual. Se valida todo (mismo número de párrafos,
    /// topes, ninguna cifra nueva y una sola página); lo que no pasa se rechaza y queda pendiente para reintentar.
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

        var source = await db.CoverLetters.FirstOrDefaultAsync(l => l.ProfileId == target.ProfileId && l.PairId == pairId && l.Id != target.Id, cancellationToken);
        var sourceDoc = source is null ? null : HuellaJson.Deserialize<LetterDoc>(source.ContentJson);
        if (source is null || sourceDoc is null)
        {
            target.PairId = null;
            target.PairPendingJson = null;
            await db.SaveChangesAsync(cancellationToken);
            return HuellaErrors.PairMissing;
        }

        var plan = TextPairSync.Plan(TextPairSpec.Letter, TextPairSync.SectionsOf(sourceDoc), TextPairSync.SectionsOf(targetDoc), pending, source.Language, target.Language);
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
            return new AiTaskOutcome("letter-sync", 0, result.Rejected, [], []);
        }

        TextPairSync.Write(targetDoc, result.Values);
        var fit = LetterLayout.Fit(targetDoc, targetDoc.Font, await PaperAsync(cancellationToken));
        if (!fit.Fits)
        {
            return new AiTaskOutcome("letter-sync", 0, [.. result.Rejected, $"La traducción no cabe en una página ({fit.Used:0.#} de {fit.Capacity} renglones). No se cambió nada: acorte el texto de la otra carta o edite esta a mano."], [], []);
        }

        target.ContentJson = HuellaJson.Serialize(targetDoc);
        target.PairPendingJson = TextPairSync.WritePending(result.Remaining);
        target.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new AiTaskOutcome("letter-sync", result.Applied.Count, result.Rejected, [target.Id], result.Applied);
    }

    private static LetterSummary SummaryOf(CoverLetter l) =>
        new(l.Id, l.Name, l.Language, l.Tone, l.Source, l.SentAt, l.JobOfferId, l.CreatedAt, l.UpdatedAt);

    private static string Trim(string value, int max) => value.Length > max ? value[..max] : value;
}
