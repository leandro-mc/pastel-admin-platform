using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Huella.Ai;
using Pastel.Modules.Huella.Cv;
using Pastel.Modules.Huella.Domain;
using Pastel.Modules.Huella.Features.AiTasks;
using Pastel.Modules.Huella.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Huella.Features.Studio;

/// <summary>
/// Estudio de CV: ofertas, generación determinista desde el banco, edición validada por el guardián de verdad,
/// versiones, y la redacción del CV con IA (la IA solo devuelve JSON; nada de lo que llega se guarda sin validar).
/// </summary>
internal sealed class StudioHandler(HuellaDbContext db, OwnerProfiles owners, BankLoader loader, ICvRenderer renderer, OfferTracking tracking, AiAssistant ai, IClock clock)
{
    public const int MaxOffers = 5000;
    public const int MaxVersions = 5000;

    // ───────────────────────────── Ofertas ─────────────────────────────
    public async Task<Result<IReadOnlyList<OfferSummary>>> ListOffersAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var offers = await db.JobOffers.Where(o => o.ProfileId == profile.Value.Id).OrderByDescending(o => o.CreatedAt).ToListAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        return offers.Select(o => SummaryOf(o, bank.Data)).ToList();
    }

    /// <summary>Actualiza el seguimiento de una oferta: estado, fecha de postulación, día de seguimiento y notas.</summary>
    public async Task<Result<OfferSummary>> UpdateTrackingAsync(Guid offerId, OfferTrackingInput input, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        if (offer is null)
        {
            return HuellaErrors.NotFound;
        }

        var errors = new FieldErrors();
        var status = errors.OneOf("status", input.Status, OfferStatus.All.ToArray(), offer.Status);
        var notes = errors.Text("notes", input.Notes, HuellaLimits.JobOffer.Notes);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        var now = clock.UtcNow;
        if (status != offer.Status)
        {
            offer.StatusUpdatedAt = now;
        }

        offer.Status = status;
        offer.Notes = notes;
        offer.FollowUpAt = input.FollowUpAt;
        // Volver a «guardada» borra la fecha de postulación; cualquier estado posterior a postular la conserva o la fija hoy.
        offer.AppliedAt = status == OfferStatus.Saved ? null : input.AppliedAt ?? offer.AppliedAt ?? (OfferStatus.WasApplied(status) ? now : null);
        offer.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        return SummaryOf(offer, bank.Data);
    }

    private static OfferSummary SummaryOf(JobOffer o, BankData bank)
    {
        var must = OfferAnalyzer.Evidence(OfferAnalyzer.Analyze(o.RawText, isFocus: false, bank), bank).Where(e => e.Weight >= 3).ToList();
        return new OfferSummary(
            o.Id, o.Title, o.Company, o.SourceUrl, o.CreatedAt, o.Status, o.StatusUpdatedAt, o.AppliedAt, o.FollowUpAt, o.Notes,
            new OfferCoverage(must.Count(e => e.Status != "gap"), must.Count));
    }

    public async Task<Result<OfferView>> CreateOfferAsync(OfferInput input, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var errors = new FieldErrors();
        var raw = errors.Text("rawText", input.RawText, HuellaLimits.JobOffer.RawText);
        if (raw.Length < 40)
        {
            errors.Add("rawText", "Pegue el texto completo de la oferta (al menos unas líneas).");
        }

        var company = errors.OptionalLine("company", input.Company, HuellaLimits.JobOffer.Company);
        var sourceUrl = errors.OptionalLink("sourceUrl", input.SourceUrl);
        var typedTitle = errors.OptionalLine("title", input.Title, HuellaLimits.JobOffer.Title);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        var count = await db.JobOffers.CountAsync(o => o.ProfileId == profile.Value.Id, cancellationToken);
        if (count >= MaxOffers)
        {
            errors.Add("rawText", $"Puede guardar hasta {MaxOffers} ofertas. Elimine alguna para agregar otra.");
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var analysis = OfferAnalyzer.Analyze(raw, isFocus: false, bank.Data);
        var title = typedTitle ?? analysis.Title;
        var now = clock.UtcNow;
        var offer = new JobOffer
        {
            Id = Guid.CreateVersion7(),
            ProfileId = profile.Value.Id,
            Title = title.Length > HuellaLimits.JobOffer.Title ? title[..HuellaLimits.JobOffer.Title] : title,
            Company = company,
            SourceUrl = sourceUrl,
            RawText = raw,
            TextHash = PublicProfileBuilder.Hash(raw),
            AnalysisJson = HuellaJson.Serialize(analysis),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.JobOffers.Add(offer);
        await db.SaveChangesAsync(cancellationToken);
        return OfferViewOf(offer, analysis, bank.Data);
    }

    public async Task<Result<OfferView>> GetOfferAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        if (offer is null)
        {
            return HuellaErrors.NotFound;
        }

        // El análisis se recalcula contra el banco de hoy: la evidencia cambia cuando el banco cambia.
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        return OfferViewOf(offer, OfferAnalyzer.Analyze(offer.RawText, isFocus: false, bank.Data), bank.Data);
    }

    public async Task<Result> DeleteOfferAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        if (offer is null)
        {
            return HuellaErrors.NotFound;
        }

        // Las versiones generadas conservan su contenido: solo se suelta la referencia a la oferta.
        var versions = await db.CvVersions.Where(v => v.JobOfferId == offer.Id).ToListAsync(cancellationToken);
        foreach (var version in versions)
        {
            version.JobOfferId = null;
        }

        db.JobOffers.Remove(offer);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static OfferView OfferViewOf(JobOffer offer, OfferAnalysis analysis, BankData bank) =>
        new(offer.Id, offer.Title, offer.Company, offer.SourceUrl, offer.RawText, analysis,
            OfferAnalyzer.Evidence(analysis, bank), OfferAnalyzer.HardFilters(offer.RawText, bank), offer.CreatedAt);

    // ───────────────────────────── Versiones ─────────────────────────────
    public async Task<Result<IReadOnlyList<CvVersionSummary>>> ListVersionsAsync(CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var versions = await db.CvVersions.Where(v => v.ProfileId == profile.Value.Id).OrderByDescending(v => v.UpdatedAt).ToListAsync(cancellationToken);
        return versions.Select(SummaryOf).ToList();
    }

    public async Task<Result<CvVersionView>> GetVersionAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        return await ViewAsync(loaded.Value.Version, loaded.Value.Document, ReportOf(loaded.Value.Version), cancellationToken);
    }

    public async Task<Result<CvVersionView>> GenerateAsync(GenerateCvInput input, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
        var errors = new FieldErrors();
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var level = errors.OneOf("level", input.Level, CvLimits.Levels.ToArray(), CvLimits.SuggestLevel(bank.Data.ProfessionalYears()));
        var paper = errors.OneOf("paper", input.Paper, CvLimits.Papers.ToArray(), notes.PreferredPaper.Length > 0 ? notes.PreferredPaper : "letter");
        var language = errors.OneOf("language", input.Language, CvLimits.Languages.ToArray(), "es");
        var focus = errors.OptionalLine("focus", input.Focus, HuellaLimits.CvVersion.Focus);
        var name = errors.OptionalLine("name", input.Name, HuellaLimits.CvVersion.Name);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        if (!bank.Data.AllAchievements().Any())
        {
            return HuellaErrors.CvRequiresAchievements;
        }

        var versionCount = await db.CvVersions.CountAsync(v => v.ProfileId == profile.Value.Id, cancellationToken);
        if (versionCount >= MaxVersions)
        {
            errors.Add("name", $"Puede guardar hasta {MaxVersions} versiones. Elimine alguna para crear otra.");
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        JobOffer? offer = null;
        string analysisText;
        var isFocus = false;
        if (input.OfferId is { } offerId)
        {
            offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
            if (offer is null)
            {
                return HuellaErrors.NotFound;
            }

            analysisText = offer.RawText;
        }
        else
        {
            analysisText = focus ?? string.Empty;
            isFocus = true;
        }

        var analysis = OfferAnalyzer.Analyze(analysisText, isFocus, bank.Data);
        var limits = CvLimits.For(level, paper);
        var document = CvComposer.Compose(bank.Data, new CvRequestOptions(level, paper, language), analysis, limits);
        var report = BuildReport(document, bank.Data, limits, language, analysis, analysisText, CvLayout.Fit(document, limits));

        var now = clock.UtcNow;
        var defaultName = offer is not null ? $"{offer.Title}{(offer.Company is null ? string.Empty : " · " + offer.Company)}" : (focus ?? "CV general");
        var version = new CvVersion
        {
            Id = Guid.CreateVersion7(),
            ProfileId = profile.Value.Id,
            PairId = await AcceptPairAsync(input.PairId, profile.Value.Id, cancellationToken),
            JobOfferId = offer?.Id,
            Name = Trim(name ?? defaultName, HuellaLimits.CvVersion.Name),
            Level = level,
            Paper = paper,
            Language = language,
            Mode = offer is not null ? "offer" : "general",
            Focus = focus,
            Source = "rules",
            CreatedAt = now,
            UpdatedAt = now,
        };
        Apply(version, document, report, limits);
        db.CvVersions.Add(version);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(version, document, report, cancellationToken);
    }

    public async Task<Result<CvVersionView>> EditLineAsync(Guid versionId, EditLineInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        var before = CvDocument.FromJson(version.ContentJson)!;
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        var text = TextInput.CleanLine(input.Text);

        if (input.Target == "summary")
        {
            if (CvGuardian.ValidateSummary(text, bank.Data, limits) is { } reason)
            {
                return HuellaErrors.LineRejected(reason);
            }

            document.Summary = text;
        }
        else if (input.Target == "bullet")
        {
            var entries = input.Section switch { "experience" => document.Experience, "projects" => document.Projects, _ => null };
            if (entries is null || input.Entry is not { } entryIndex || entryIndex < 0 || entryIndex >= entries.Count
                || input.Index is not { } bulletIndex || bulletIndex < 0 || bulletIndex >= entries[entryIndex].Bullets.Count)
            {
                return HuellaErrors.NotFound;
            }

            var ids = (input.SourceIds ?? []).Distinct().ToList();
            var bullet = entries[entryIndex].Bullets[bulletIndex];
            if (ids.Count == 0)
            {
                ids = bullet.SourceIds;
            }

            if (CvGuardian.ValidateBullet(text, ids, bank.Data, limits) is { } reason)
            {
                return HuellaErrors.LineRejected(reason);
            }

            bullet.Text = text;
            bullet.SourceIds = ids;
        }
        else
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["target"] = ["Indique qué línea editar."] });
        }

        var previous = ReportOf(version);
        var report = new CvReport(CvGuardian.Checks(document, bank.Data, limits, version.Language), previous.FitLog, previous.Evidence, previous.HardFilters);
        version.Source = version.Source == "ai" ? "ai" : "manual";
        await RecordPairAsync(version, before, document, cancellationToken);
        Apply(version, document, report, limits);
        version.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(version, document, report, cancellationToken);
    }

    /// <summary>
    /// Edición libre: reemplaza el documento por el que la persona dejó (<see cref="CvFreeEdit"/>), sin tope de caracteres, de
    /// viñetas ni de páginas y sin el guardián de cifras. El PDF y el Word salen de este documento tal cual. Las
    /// comprobaciones del reporte se recalculan (son informativas).
    /// </summary>
    public async Task<Result<CvVersionView>> SaveDocumentAsync(Guid versionId, CvDocumentInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, current) = loaded.Value;
        var built = CvFreeEdit.Build(input, current);
        if (built.IsFailure)
        {
            return built.Error;
        }

        var document = built.Value;
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        var previous = ReportOf(version);
        var fitLog = previous.FitLog.Where(line => line != FreeEditNote).Append(FreeEditNote).ToList();
        var report = new CvReport(CvGuardian.Checks(document, bank.Data, limits, version.Language), fitLog, previous.Evidence, previous.HardFilters);
        version.Source = version.Source == "ai" ? "ai" : "manual";
        await RecordPairAsync(version, current, document, cancellationToken);
        Apply(version, document, report, limits);
        version.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(version, document, report, cancellationToken);
    }

    private const string FreeEditNote = "Edición libre: el contenido lo decide la persona; no se aplicó el ajuste automático de páginas ni el tope de caracteres.";

    public async Task<Result<CvVersionView>> RenameAsync(Guid versionId, RenameInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var errors = new FieldErrors();
        var name = errors.RequiredLine("name", input.Name, HuellaLimits.CvVersion.Name);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        loaded.Value.Version.Name = name;
        loaded.Value.Version.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(loaded.Value.Version, loaded.Value.Document, ReportOf(loaded.Value.Version), cancellationToken);
    }

    /// <summary>Marca una versión como el CV público (solo una a la vez) o la desmarca.</summary>
    public async Task<Result<CvVersionView>> SetPublicAsync(Guid versionId, bool isPublic, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var version = loaded.Value.Version;
        if (isPublic)
        {
            var others = await db.CvVersions.Where(v => v.ProfileId == version.ProfileId && v.IsPublic && v.Id != version.Id).ToListAsync(cancellationToken);
            foreach (var other in others)
            {
                other.IsPublic = false;
            }
        }

        version.IsPublic = isPublic;
        version.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(version, loaded.Value.Document, ReportOf(version), cancellationToken);
    }

    /// <summary>Marca una versión como enviada (o la desmarca). Enviarla a una oferta guardada la pasa a «postulada».</summary>
    public async Task<Result<CvVersionView>> SetSentAsync(Guid versionId, bool sent, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var version = loaded.Value.Version;
        version.SentAt = sent ? clock.UtcNow : null;
        version.UpdatedAt = clock.UtcNow;
        if (sent)
        {
            await tracking.MarkAppliedAsync(version.JobOfferId, version.ProfileId, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(version, loaded.Value.Document, ReportOf(version), cancellationToken);
    }

    public async Task<Result> DeleteVersionAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        db.CvVersions.Remove(loaded.Value.Version);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // ───────────────────────────── CV con IA desde el banco ─────────────────────────────
    private sealed record ComposeContext(
        Profile Profile,
        AiBank Bank,
        CvComposeRequest Request,
        CvVersion? Existing,
        JobOffer? Offer,
        string? Focus,
        string? Name);

    private async Task<Result<ComposeContext>> PrepareComposeAsync(AiTaskInput input, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var loaded = await LoadBankAsync(profile.Value, cancellationToken);
        if (!loaded.Bank.HasContent)
        {
            return HuellaErrors.CvRequiresContent;
        }

        var errors = new FieldErrors();
        CvVersion? existing = null;
        if (input.VersionId is { } versionId)
        {
            existing = await db.CvVersions.SingleOrDefaultAsync(v => v.Id == versionId && v.ProfileId == profile.Value.Id, cancellationToken);
            if (existing is null)
            {
                return HuellaErrors.NotFound;
            }
        }

        string level;
        string paper;
        string format;
        List<string> languages;
        if (existing is not null)
        {
            (level, paper, format, languages) = (existing.Level, existing.Paper, existing.Format, [existing.Language]);
        }
        else
        {
            var notes = await owners.GetNotesAsync(profile.Value, cancellationToken);
            level = errors.OneOf("level", input.Level, CvLimits.Levels.ToArray(), CvLimits.SuggestLevel(loaded.Data.ProfessionalYears()));
            paper = errors.OneOf("paper", input.Paper, CvLimits.Papers.ToArray(), notes.PreferredPaper.Length > 0 ? notes.PreferredPaper : "letter");
            format = errors.OneOf("format", input.Format, CvFormats.All.ToArray(), CvFormats.Standard);
            languages = (input.Languages ?? [])
                .Select(l => (l ?? string.Empty).Trim().ToLowerInvariant())
                .Where(l => CvLimits.Languages.Contains(l))
                .Distinct()
                .ToList();
            if (languages.Count == 0)
            {
                errors.Add("languages", "Elija si quiere el CV en español, en inglés o en ambos.");
            }
        }

        var focus = existing is not null ? existing.Focus : errors.OptionalLine("focus", input.Focus, HuellaLimits.CvVersion.Focus);
        var name = errors.OptionalLine("name", input.Name, HuellaLimits.CvVersion.Name);
        if (errors.Any)
        {
            return HuellaErrors.Invalid(errors.ToDictionary());
        }

        JobOffer? offer = null;
        if ((existing?.JobOfferId ?? input.OfferId) is { } offerId)
        {
            offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
            if (offer is null)
            {
                return HuellaErrors.NotFound;
            }
        }

        return new ComposeContext(profile.Value, loaded.Bank, new CvComposeRequest(level, paper, languages, format, CvPolish.MentionsAi(offer?.RawText ?? focus)), existing, offer, offer is null ? focus : null, name);
    }

    /// <summary>Prompt del CV: oferta (o enfoque) y banco en crudo. Es el mismo texto para el proveedor configurado y para una IA externa.</summary>
    public async Task<Result<AiTaskPackage>> ComposePackageAsync(AiTaskInput input, CancellationToken cancellationToken)
    {
        var context = await PrepareComposeAsync(input, cancellationToken);
        if (context.IsFailure)
        {
            return context.Error;
        }

        var c = context.Value;
        var analysis = OfferAnalyzer.Analyze(c.Offer?.RawText ?? c.Focus ?? string.Empty, isFocus: c.Offer is null, c.Bank.Data);
        var package = CvAiCompose.BuildPackage(c.Bank, analysis, c.Offer?.RawText, c.Focus, c.Request);
        var languages = string.Join("-", c.Request.Languages);
        return new AiTaskPackage("cv", $"CV ({string.Join(" + ", c.Request.Languages.Select(l => l.ToUpperInvariant()))})", $"huella-cv-{c.Request.Level}-{languages}", package.Prompt, package.Schema);
    }

    /// <summary>Aplica la respuesta de la IA: crea una versión por idioma (o reemplaza la versión indicada), siempre tras el guardián y el ajuste a página.</summary>
    public async Task<Result<AiTaskOutcome>> ComposeApplyAsync(AiTaskInput input, string? raw, Error invalid, CancellationToken cancellationToken)
    {
        var context = await PrepareComposeAsync(input, cancellationToken);
        if (context.IsFailure)
        {
            return context.Error;
        }

        var c = context.Value;
        var analysisText = c.Offer?.RawText ?? c.Focus ?? string.Empty;
        var analysis = OfferAnalyzer.Analyze(analysisText, isFocus: c.Offer is null, c.Bank.Data);
        var (composed, parsedRejected) = CvAiCompose.Parse(raw, c.Bank, c.Request, analysis);
        if (composed.Count == 0)
        {
            return parsedRejected.Count == 0 ? invalid : new AiTaskOutcome("cv", 0, parsedRejected, [], []);
        }

        var rejected = parsedRejected.ToList();

        if (c.Existing is null)
        {
            var versionCount = await db.CvVersions.CountAsync(v => v.ProfileId == c.Profile.Id, cancellationToken);
            if (versionCount + composed.Count > MaxVersions)
            {
                return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["name"] = [$"Puede guardar hasta {MaxVersions} versiones. Elimine alguna para crear otra."] });
            }
        }

        var limits = CvLimits.For(c.Request.Level, c.Request.Paper, c.Request.Format);
        var now = clock.UtcNow;
        var defaultName = c.Offer is not null ? $"{c.Offer.Title}{(c.Offer.Company is null ? string.Empty : " · " + c.Offer.Company)}" : (c.Focus ?? "CV general");
        if (c.Request.IsCompetencies)
        {
            defaultName += " · Competencias";
        }
        else if (c.Request.IsCombined)
        {
            defaultName += " · Competencias y habilidades";
        }

        var ids = new List<Guid>();
        var lintLines = new List<string>();
        // Las dos versiones (español e inglés) que se generan juntas quedan emparejadas para mantenerse al día entre sí.
        Guid? pairId = c.Existing is null && composed.Count == 2 ? Guid.CreateVersion7() : null;
        foreach (var item in composed)
        {
            // El modelo a veces copia el banco (en español) dentro de la versión en inglés: se traduce antes de ajustar la página.
            if (await TranslateAsync(c.Profile, item.Document, item.Language, c.Bank.Data, limits, cancellationToken) is { } note)
            {
                rejected.Add($"{item.Language.ToUpperInvariant()} · {note}");
            }

            var log = CvLayout.Fit(item.Document, limits);
            var report = BuildReport(item.Document, c.Bank.Data, limits, item.Language, analysis, analysisText, log);
            var version = c.Existing;
            if (version is null)
            {
                var baseName = c.Name ?? defaultName;
                version = new CvVersion
                {
                    Id = Guid.CreateVersion7(),
                    ProfileId = c.Profile.Id,
                    PairId = pairId,
                    JobOfferId = c.Offer?.Id,
                    Name = Trim(composed.Count > 1 ? $"{baseName} · {item.Language.ToUpperInvariant()}" : baseName, HuellaLimits.CvVersion.Name),
                    Level = c.Request.Level,
                    Paper = c.Request.Paper,
                    Language = item.Language,
                    Format = c.Request.Format,
                    Mode = c.Offer is not null ? "offer" : "general",
                    Focus = c.Focus,
                    CreatedAt = now,
                };
                db.CvVersions.Add(version);
            }

            if (c.Existing is not null && CvDocument.FromJson(version.ContentJson) is { } previous)
            {
                // Rehacer una versión con pareja: lo que cambió se anota en la otra para reflejarlo después.
                await RecordPairAsync(version, previous, item.Document, cancellationToken);
            }

            version.Source = "ai";
            version.UpdatedAt = now;
            Apply(version, item.Document, report, limits);
            ids.Add(version.Id);
            var lint = CvLint.Check(item.Document, c.Bank.Data, limits, version.Pages);
            if (lint.Count > 0)
            {
                lintLines.Add($"{version.Id} · {item.Language}: {string.Join("; ", lint.Select(CvLint.Line))}");
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return new AiTaskOutcome("cv", composed.Count, rejected, ids, [], lintLines);
    }

    // ───────────────────────────── PDF (CCR-2) ─────────────────────────────
    public async Task<Result<byte[]>> RenderPdfAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        return await renderer.RenderPdfAsync(document, new CvRequestOptions(version.Level, version.Paper, version.Language), cancellationToken);
    }

    // ───────────────────────────── Word (.docx) ─────────────────────────────
    /// <summary>El mismo CV como archivo Word. No depende del motor del PDF: siempre está disponible.</summary>
    public async Task<Result<byte[]>> RenderDocxAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        return CvDocx.Build(document, new CvRequestOptions(version.Level, version.Paper, version.Language));
    }

    // ───────────────────────────── Apoyo ─────────────────────────────
    private sealed record LoadedBank(BankData Data, AiBank Bank);

    private async Task<LoadedBank> LoadBankAsync(Profile profile, CancellationToken cancellationToken)
    {
        var notes = await owners.GetNotesAsync(profile, cancellationToken);
        var records = await loader.LoadAsync(profile.Id, cancellationToken);
        var bank = new AiBank(profile, notes, records, clock.UtcNow.Year, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
        return new LoadedBank(bank.Data, bank);
    }

    private async Task<Result<(CvVersion Version, CvDocument Document)>> LoadVersionAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var version = await db.CvVersions.SingleOrDefaultAsync(v => v.Id == versionId && v.ProfileId == profile.Value.Id, cancellationToken);
        var document = version is null ? null : CvDocument.FromJson(version.ContentJson);
        return version is null || document is null ? HuellaErrors.NotFound : (version, document);
    }

    private static CvReport BuildReport(CvDocument document, BankData bank, CvLimits limits, string language, OfferAnalysis analysis, string text, IReadOnlyList<string> log) =>
        new(CvGuardian.Checks(document, bank, limits, language), log, OfferAnalyzer.Evidence(analysis, bank), OfferAnalyzer.HardFilters(text, bank));

    private static void Apply(CvVersion version, CvDocument document, CvReport report, CvLimits limits)
    {
        version.ContentJson = HuellaJson.Serialize(document);
        version.ReportJson = HuellaJson.Serialize(report);
        version.Pages = (short)CvLayout.EstimatedPages(document, limits);
        version.LinesUsed = (decimal)CvLayout.Total(document, limits);
        version.LineBudget = limits.CapacityLu;
    }

    private static CvReport ReportOf(CvVersion version) =>
        HuellaJson.Deserialize<CvReport>(version.ReportJson) ?? new CvReport([], [], [], []);

    private async Task<CvVersionView> ViewAsync(CvVersion version, CvDocument document, CvReport report, CancellationToken cancellationToken)
    {
        PairView? pair = null;
        if (version.PairId is { } pairId)
        {
            var twin = await db.CvVersions.AsNoTracking()
                .Where(v => v.ProfileId == version.ProfileId && v.PairId == pairId && v.Id != version.Id)
                .Select(v => new { v.Id, v.Language, v.Name, v.PairPendingJson })
                .FirstOrDefaultAsync(cancellationToken);
            if (twin is not null)
            {
                pair = new PairView(twin.Id, twin.Language, twin.Name, !string.IsNullOrEmpty(version.PairPendingJson), !string.IsNullOrEmpty(twin.PairPendingJson));
            }
        }

        return new(SummaryOf(version), document, report, CvGuardian.AtsText(document, version.Language), renderer.IsAvailable, pair);
    }

    // ───────────────────────────── Versiones emparejadas (español / inglés) ─────────────────────────────
    private static readonly string[] RegenerableSections = ["header", "summary", "skills", "competencies", "experience", "projects", "education", "extras"];

    /// <summary>
    /// Edición libre: vuelve a redactar UNA sección con la IA configurada, contra la oferta de esta versión (o su enfoque) y el
    /// banco, con las mismas validaciones de un CV nuevo (hechos y cifras del banco, competencias del catálogo, habilidades
    /// conocidas). No guarda nada: devuelve la sección y la persona la revisa y guarda (o descarta). El borrador que se envía
    /// solo sirve de contexto para no repetir lo que dicen las demás secciones. En «header» solo se redacta el titular.
    /// </summary>
    public async Task<Result<CvSectionView>> RegenerateSectionAsync(Guid versionId, CvSectionInput input, CancellationToken cancellationToken)
    {
        var plan = await PlanSectionAsync(versionId, input, cancellationToken);
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        var answer = await ai.RunAsync(plan.Value.Profile, plan.Value.Package.Prompt, cancellationToken);
        return answer.IsFailure ? answer.Error : ApplySection(plan.Value, answer.Value, HuellaErrors.AiProviderInvalidJson);
    }

    /// <summary>El prompt de la sección, para llevarlo a una IA externa: el mismo texto que recibe el proveedor configurado.</summary>
    public async Task<Result<AiTaskPackage>> SectionPackageAsync(Guid versionId, CvSectionInput input, CancellationToken cancellationToken)
    {
        var plan = await PlanSectionAsync(versionId, input, cancellationToken);
        return plan.IsFailure
            ? plan.Error
            : new AiTaskPackage("cv-section", $"Sección «{CvPairSync.Title(plan.Value.Only)}» del CV", $"huella-seccion-{plan.Value.Name}", plan.Value.Package.Prompt, plan.Value.Package.Schema);
    }

    /// <summary>Aplica la respuesta pegada de una IA externa con las mismas validaciones que la del proveedor. Tampoco guarda.</summary>
    public async Task<Result<CvSectionView>> ImportSectionAsync(Guid versionId, CvSectionInput input, CancellationToken cancellationToken)
    {
        var plan = await PlanSectionAsync(versionId, input, cancellationToken);
        return plan.IsFailure ? plan.Error : ApplySection(plan.Value, input.Json, HuellaErrors.AiResultInvalid);
    }

    private sealed record SectionPlan(string Name, string Only, CvComposeRequest Request, OfferAnalysis Analysis, LoadedBank Bank, AiPackage Package, Profile Profile);

    private async Task<Result<SectionPlan>> PlanSectionAsync(Guid versionId, CvSectionInput input, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, saved) = loaded.Value;
        var name = (input.Section ?? string.Empty).Trim();
        if (!RegenerableSections.Contains(name))
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["section"] = ["Indique qué sección regenerar."] });
        }

        var only = name == "header" ? "headline" : name;
        var current = saved;
        if (input.Draft is { } draft)
        {
            var built = CvFreeEdit.Build(draft, saved);
            if (built.IsFailure)
            {
                return built.Error;
            }

            current = built.Value;
        }

        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        JobOffer? offer = null;
        if (version.JobOfferId is { } offerId)
        {
            offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        }

        var target = offer?.RawText ?? version.Focus ?? string.Empty;
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var analysis = OfferAnalyzer.Analyze(target, isFocus: offer is null, bank.Data);

        // Proyectos y habilidades se piden con las reglas del CV propio (las habilidades de un CV combinado, con las personales
        // dentro) y las competencias con las del formato que las lleva, aunque este CV sea de otro formato: así una sección
        // agregada de nuevo se puede generar.
        var format = only switch
        {
            "projects" => CvFormats.Standard,
            "skills" => version.Format == CvFormats.Combined ? CvFormats.Combined : CvFormats.Standard,
            "competencies" => CvFormats.Competencies,
            _ => version.Format,
        };
        var request = new CvComposeRequest(version.Level, version.Paper, [version.Language], format, CvPolish.MentionsAi(target));
        var others = "{" + string.Join(",", CvPairSync.SectionsOf(current).Where(kv => kv.Key != name).Select(kv => $"\"{kv.Key}\":{kv.Value}")) + "}";
        var package = CvAiCompose.BuildPackage(bank.Bank, analysis, offer?.RawText, version.Focus, request, new CvSectionMode(only, CvPairSync.Title(only), others));

        return new SectionPlan(name, only, request, analysis, bank, package, profile.Value);
    }

    private static Result<CvSectionView> ApplySection(SectionPlan plan, string? raw, Error invalid)
    {
        var (name, only) = (plan.Name, plan.Only);
        var (document, warnings) = CvAiCompose.ParseSection(raw, plan.Bank.Bank, plan.Request, plan.Analysis, only);
        if (document is null && warnings.Count == 0)
        {
            return invalid;
        }

        var filled = document is not null && only switch
        {
            "headline" => document.Header.Headline.Length > 0,
            "summary" => document.Summary.Length > 0,
            "skills" => document.Skills.Count > 0,
            "competencies" => document.Competencies.Count > 0,
            "experience" => document.Experience.Count > 0,
            "projects" => document.Projects.Count > 0,
            "education" => document.Education.Count > 0,
            _ => document.Extras.Count > 0,
        };
        return filled ? new CvSectionView(name, document!, warnings) : HuellaErrors.SectionNotGenerated(warnings);
    }

    /// <summary>Acepta el id de pareja de una generación en dos idiomas solo si aún no tiene las dos versiones.</summary>
    private async Task<Guid?> AcceptPairAsync(Guid? pairId, Guid profileId, CancellationToken cancellationToken) =>
        pairId is { } id && await db.CvVersions.CountAsync(v => v.ProfileId == profileId && v.PairId == id, cancellationToken) < 2 ? id : null;

    /// <summary>
    /// Anota en la versión hermana (si la hay) las secciones que esta edición cambió. Se guarda con el mismo
    /// <c>SaveChanges</c> que el cambio; la IA las refleja después (<see cref="SyncPairAsync"/>).
    /// </summary>
    private async Task RecordPairAsync(CvVersion version, CvDocument before, CvDocument after, CancellationToken cancellationToken)
    {
        if (version.PairId is not { } pairId)
        {
            return;
        }

        var twin = await db.CvVersions.FirstOrDefaultAsync(v => v.ProfileId == version.ProfileId && v.PairId == pairId && v.Id != version.Id, cancellationToken);
        if (twin is not null)
        {
            twin.PairPendingJson = CvPairSync.WritePending(CvPairSync.Record(CvPairSync.ReadPending(twin.PairPendingJson), before, after));
        }
    }

    /// <summary>
    /// Pone al día esta versión con lo que se cambió en su pareja (la generada junta en el otro idioma): la IA configurada
    /// deja las secciones afectadas como traducción fiel de las del origen y conserva el resto tal cual. Todo se valida
    /// (misma estructura, ninguna cifra nueva); lo que no pasa se rechaza y queda pendiente para reintentar.
    /// </summary>
    public async Task<Result<AiTaskOutcome>> SyncPairAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (target, targetDoc) = loaded.Value;
        var pending = CvPairSync.ReadPending(target.PairPendingJson);
        if (target.PairId is not { } pairId || pending.Count == 0)
        {
            return HuellaErrors.PairNothingPending;
        }

        var source = await db.CvVersions.FirstOrDefaultAsync(v => v.ProfileId == target.ProfileId && v.PairId == pairId && v.Id != target.Id, cancellationToken);
        var sourceDoc = source is null ? null : CvDocument.FromJson(source.ContentJson);
        if (source is null || sourceDoc is null)
        {
            target.PairId = null;
            target.PairPendingJson = null;
            await db.SaveChangesAsync(cancellationToken);
            return HuellaErrors.PairMissing;
        }

        var plan = CvPairSync.Plan(sourceDoc, targetDoc, pending, source.Language, target.Language);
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

        var result = CvPairSync.Apply(plan, raw);
        if (result.Applied.Count == 0)
        {
            return new AiTaskOutcome("cv-sync", 0, result.Rejected, [], []);
        }

        var built = CvFreeEdit.Build(result.Input, targetDoc);
        if (built.IsFailure)
        {
            return new AiTaskOutcome("cv-sync", 0, [.. result.Rejected, "El resultado no pasó la limpieza del texto."], [], []);
        }

        var document = built.Value;
        var ownerProfile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(ownerProfile.Value, cancellationToken);
        var limits = CvLimits.For(target.Level, target.Paper, target.Format);
        var previous = ReportOf(target);
        var fitLog = previous.FitLog.Where(line => line != FreeEditNote).Append(FreeEditNote).ToList();
        var report = new CvReport(CvGuardian.Checks(document, bank.Data, limits, target.Language), fitLog, previous.Evidence, previous.HardFilters);
        Apply(target, document, report, limits);
        target.PairPendingJson = CvPairSync.WritePending(result.Remaining);
        target.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new AiTaskOutcome("cv-sync", result.Applied.Count, result.Rejected, [target.Id], result.Applied);
    }

    // ───────────────────────────── Revisión compacta, edición parcial y regeneración puntual ─────────────────────────────
    private static readonly string[] ReviewFields = ["headline", "summary", "bullets", "skills"];

    /// <summary>Vista compacta para revisar (titular, perfil, viñetas con id, habilidades y lint). <paramref name="fields"/>: lista separada por comas.</summary>
    public async Task<Result<CvReviewView>> ReviewAsync(Guid versionId, string? fields, CancellationToken cancellationToken)
    {
        var wanted = ParseFields(fields);
        if (wanted is null)
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["fields"] = [$"Campos válidos: {string.Join(", ", ReviewFields)}."] });
        }

        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        return ReviewOf(loaded.Value.Version, loaded.Value.Document, bank.Data, wanted);
    }

    private static HashSet<string>? ParseFields(string? fields)
    {
        if (string.IsNullOrWhiteSpace(fields))
        {
            return [.. ReviewFields];
        }

        var set = fields.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(f => f.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        return set.Count > 0 && set.All(ReviewFields.Contains) ? set : null;
    }

    private static CvReviewView ReviewOf(CvVersion version, CvDocument document, BankData bank, IReadOnlySet<string> fields)
    {
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        var lintFields = fields.Select(f => f == "bullets" ? "bullet" : f).Append("layout").ToHashSet(StringComparer.Ordinal);
        List<CvReviewBullet>? bullets = null;
        if (fields.Contains("bullets"))
        {
            bullets = [];
            foreach (var (section, entries) in new[] { ("experience", document.Experience), ("projects", document.Projects) })
            {
                for (var e = 0; e < entries.Count; e++)
                {
                    var entry = entries[e];
                    var label = section == "experience" && entry.Subtitle.Length > 0 ? $"{entry.Title} · {entry.Subtitle}" : entry.Title;
                    bullets.AddRange(entry.Bullets.Select((b, i) => new CvReviewBullet(CvLint.BulletId(section, e, i), label, b.Text)));
                }
            }
        }

        return new CvReviewView(
            version.Id,
            version.Language,
            version.Pages,
            limits.Pages,
            fields.Contains("headline") ? document.Header.Headline : null,
            fields.Contains("summary") ? document.Summary : null,
            bullets,
            fields.Contains("skills") ? document.Skills.Select(g => g.Line).ToList() : null,
            CvLint.Check(document, bank, limits, version.Pages).Where(i => lintFields.Contains(i.Field)).ToList());
    }

    /// <summary>
    /// Edición parcial: titular, perfil, viñetas (cambiar o quitar) y habilidades. Pasa por el guardián (topes, cifras del banco,
    /// frases prohibidas) y por el lint de oraciones cortadas; todo o nada. Los ids de viñeta se refieren al documento antes del cambio.
    /// </summary>
    public async Task<Result<CvReviewView>> PatchAsync(Guid versionId, CvPatchInput input, CancellationToken cancellationToken)
    {
        if (input.Headline is null && input.Summary is null && (input.Bullets?.Count ?? 0) == 0 && input.Skills is null)
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["patch"] = ["Indique qué cambiar: headline, summary, bullets o skills."] });
        }

        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        var before = CvDocument.FromJson(version.ContentJson)!;
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (input.Headline is not null)
        {
            var headline = TextInput.CleanLine(input.Headline);
            if ((CvGuardian.ValidateWritten(headline, CvAiCompose.HeadlineMax, bank.Bank.Numbers, bank.Data)
                    ?? CvLint.SentenceProblem(headline, requireClosing: false)
                    ?? (CvSupport.UnsupportedHeadline(headline, bank.Data) is { } claim ? CvSupport.Reason(claim) : null)) is { } reason)
            {
                errors["headline"] = [reason];
            }
            else
            {
                document.Header.Headline = headline;
            }
        }

        if (input.Summary is not null)
        {
            var summary = TextInput.CleanLine(input.Summary);
            if ((CvGuardian.ValidateSummary(summary, bank.Data, limits) ?? CvLint.SentenceProblem(summary)) is { } reason)
            {
                errors["summary"] = [reason];
            }
            else
            {
                document.Summary = summary;
            }
        }

        var removals = new List<(List<CvEntry> Entries, int Entry, int Index)>();
        var patches = input.Bullets ?? [];
        for (var i = 0; i < patches.Count; i++)
        {
            var patch = patches[i];
            var id = patch.Id ?? (patch.Section is not null && patch.Entry is { } e && patch.Index is { } b ? CvLint.BulletId(patch.Section, e, b) : null);
            var key = id ?? $"bullets[{i}]";
            if (CvLint.FindBullet(document, id) is not { } found)
            {
                errors[key] = ["No existe esa viñeta."];
                continue;
            }

            if (patch.Remove == true)
            {
                removals.Add(found);
                continue;
            }

            var text = TextInput.CleanLine(patch.Text);
            var bullet = found.Entries[found.Entry].Bullets[found.Index];
            if ((CvGuardian.ValidateBullet(text, bullet.SourceIds, bank.Data, limits) ?? CvLint.SentenceProblem(text, requireClosing: false)) is { } reason)
            {
                errors[key] = [reason];
            }
            else
            {
                bullet.Text = text;
            }
        }

        if (input.Skills is not null)
        {
            PatchSkills(input.Skills, document, version.Format, bank.Data, limits, errors);
        }

        if (errors.Count > 0)
        {
            return HuellaErrors.Invalid(errors);
        }

        // Se quitan al final y de atrás hacia adelante, así los ids pedidos siguen apuntando al documento original.
        foreach (var (entries, entry, index) in removals.Distinct().OrderByDescending(r => r.Index))
        {
            entries[entry].Bullets.RemoveAt(index);
        }

        return await SaveReviewedAsync(version, before, document, bank, limits, cancellationToken);
    }

    private static void PatchSkills(IReadOnlyList<CvSkillGroupInput> input, CvDocument document, string format, BankData bank, CvLimits limits, Dictionary<string, string[]> errors)
    {
        if (format == CvFormats.Competencies)
        {
            errors["skills"] = ["Este formato no lleva habilidades."];
            return;
        }

        var maxGroups = Math.Max(limits.SkillGroups, 1);
        if (input.Count > maxGroups)
        {
            errors["skills"] = [$"Como máximo {maxGroups} categorías."];
            return;
        }

        var groups = new List<CvSkillGroup>();
        for (var g = 0; g < input.Count; g++)
        {
            var label = CvPolish.SkillLabel(TextInput.CleanLine(input[g].Label));
            var items = (input[g].Items ?? []).Select(TextInput.CleanLine).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var soft = input[g].Soft ?? false;
            if (label.Length == 0 || items.Count == 0)
            {
                errors[$"skills[{g}]"] = ["Cada categoría lleva título y al menos una habilidad."];
                continue;
            }

            // Las personales (combinado) son competencias del catálogo; las técnicas deben estar en el banco.
            if (!soft && items.FirstOrDefault(x => !bank.IsSkill(x) && !bank.Mentions(x)) is { } unknown)
            {
                errors[$"skills[{g}]"] = [$"«{unknown}» no está en su banco."];
                continue;
            }

            groups.Add(new CvSkillGroup { Label = label, Soft = soft, Items = items });
        }

        if (limits.SkillsTotal > 0 && groups.Sum(g => g.Items.Count) > limits.SkillsTotal)
        {
            errors["skills"] = [$"Como máximo {limits.SkillsTotal} habilidades en total."];
        }

        document.Skills = groups;
    }

    /// <summary>
    /// Regenera solo una parte (titular, perfil o una viñeta) con el mismo banco y la misma oferta, la guarda si pasa el guardián
    /// y el lint, y devuelve la vista compacta. Mucho más barato que un <c>ai-run</c> completo.
    /// </summary>
    public async Task<Result<CvReviewView>> RegenerateAsync(Guid versionId, RegenerateInput input, CancellationToken cancellationToken)
    {
        var instructions = TextInput.CleanLine(input.Instructions);
        if (instructions.Length > CvLint.InstructionsMax)
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["instructions"] = [$"Como máximo {CvLint.InstructionsMax} caracteres."] });
        }

        var section = (input.Section ?? string.Empty).Trim().ToLowerInvariant();
        if (section == "bullet")
        {
            return await RegenerateBulletAsync(versionId, input.BulletId, instructions, cancellationToken);
        }

        if (section == "language")
        {
            return await RegenerateLanguageAsync(versionId, cancellationToken);
        }

        if (section is not ("headline" or "summary"))
        {
            return HuellaErrors.Invalid(new Dictionary<string, string[]> { ["section"] = ["Use headline, summary, bullet o language."] });
        }

        var plan = await PlanSectionAsync(versionId, new CvSectionInput(section == "headline" ? "header" : "summary", null), cancellationToken);
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        var answer = await ai.RunAsync(plan.Value.Profile, CvLint.WithInstructions(plan.Value.Package.Prompt, instructions), cancellationToken);
        if (answer.IsFailure)
        {
            return answer.Error;
        }

        var part = ApplySection(plan.Value, answer.Value, HuellaErrors.AiProviderInvalidJson);
        if (part.IsFailure)
        {
            return part.Error;
        }

        // Si el titular no pasó, ApplySection deja el del perfil: aquí eso cuenta como no generado.
        if (section == "headline" && part.Value.Warnings.Any(w => w.StartsWith("Titular:", StringComparison.Ordinal)))
        {
            return HuellaErrors.SectionNotGenerated(part.Value.Warnings);
        }

        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        var before = CvDocument.FromJson(version.ContentJson)!;
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        if (section == "headline")
        {
            document.Header.Headline = part.Value.Document.Header.Headline;
        }
        else
        {
            var summary = CvLint.TrimToSentence(part.Value.Document.Summary, limits.SummaryMax);
            if (CvLint.SentenceProblem(summary) is { } problem)
            {
                return HuellaErrors.SectionNotGenerated([$"Perfil: {problem}"]);
            }

            document.Summary = summary;
        }

        return await SaveReviewedAsync(version, before, document, plan.Value.Bank, limits, cancellationToken);
    }

    /// <summary>
    /// Traduce en una llamada corta lo que quedó en otro idioma (hasta dos intentos; la segunda solo con lo que faltó). Devuelve
    /// un aviso si algo quedó sin traducir, o null.
    /// </summary>
    private async Task<string?> TranslateAsync(Profile profile, CvDocument document, string language, BankData bank, CvLimits limits, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var parts = CvTranslate.Mismatches(document, language, limits);
            if (parts.Count == 0)
            {
                return null;
            }

            var answer = await ai.RunAsync(profile, CvTranslate.Prompt(parts, language), cancellationToken);
            if (answer.IsSuccess)
            {
                CvTranslate.Apply(parts, CvTranslate.Read(answer.Value, parts.Count), language, bank);
            }
        }

        var left = CvTranslate.Mismatches(document, language, limits).Count;
        return left == 0 ? null : $"Idioma: {left} texto(s) quedaron en otro idioma (ver lint; use regenerate con section «language»).";
    }

    private async Task<Result<CvReviewView>> RegenerateLanguageAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        var before = CvDocument.FromJson(version.ContentJson)!;
        if (CvTranslate.Mismatches(document, version.Language, limits, dropShort: false).Count == 0)
        {
            return ReviewOf(version, document, bank.Data, ReviewFields.ToHashSet(StringComparer.Ordinal));
        }

        var parts = CvTranslate.Mismatches(document, version.Language, limits);
        var answer = await ai.RunAsync(profile.Value, CvTranslate.Prompt(parts, version.Language), cancellationToken);
        if (answer.IsFailure)
        {
            return answer.Error;
        }

        if (CvTranslate.Apply(parts, CvTranslate.Read(answer.Value, parts.Count), version.Language, bank.Data) == 0)
        {
            return HuellaErrors.SectionNotGenerated(["Idioma: ninguna traducción pasó las reglas (cifras, frases prohibidas o respaldo)."]);
        }

        return await SaveReviewedAsync(version, before, document, bank, limits, cancellationToken);
    }

    private async Task<Result<CvReviewView>> RegenerateBulletAsync(Guid versionId, string? bulletId, string instructions, CancellationToken cancellationToken)
    {
        var loaded = await LoadVersionAsync(versionId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (version, document) = loaded.Value;
        if (CvLint.FindBullet(document, bulletId) is not { } found)
        {
            return HuellaErrors.NotFound;
        }

        var profile = await owners.GetOrCreateAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        JobOffer? offer = null;
        if (version.JobOfferId is { } offerId)
        {
            offer = await db.JobOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken);
        }

        var target = offer?.RawText ?? version.Focus ?? string.Empty;
        var limits = CvLimits.For(version.Level, version.Paper, version.Format);
        var entry = found.Entries[found.Entry];
        var bullet = entry.Bullets[found.Index];
        var highlightAi = CvPolish.MentionsAi(target);
        var prompt = CvLint.WithInstructions(CvBulletAi.Prompt(bank.Data, entry, bullet, document, target, version.Language, limits, highlightAi), instructions);
        var answer = await ai.RunAsync(profile.Value, prompt, cancellationToken);
        if (answer.IsFailure)
        {
            return answer.Error;
        }

        if (CvBulletAi.Read(answer.Value) is not { } raw)
        {
            return HuellaErrors.AiProviderInvalidJson;
        }

        var text = TextInput.CleanLine(CvPolish.Strength(raw));
        if (!highlightAi)
        {
            text = CvPolish.WithoutAiAssistance(text);
        }

        if ((CvGuardian.ValidateBullet(text, bullet.SourceIds, bank.Data, limits) ?? CvLint.SentenceProblem(text, requireClosing: false)) is { } reason)
        {
            return HuellaErrors.LineRejected(reason);
        }

        var before = CvDocument.FromJson(version.ContentJson)!;
        bullet.Text = text;
        return await SaveReviewedAsync(version, before, document, bank, limits, cancellationToken);
    }

    private async Task<CvReviewView> SaveReviewedAsync(CvVersion version, CvDocument before, CvDocument document, LoadedBank bank, CvLimits limits, CancellationToken cancellationToken)
    {
        var previous = ReportOf(version);
        var report = new CvReport(CvGuardian.Checks(document, bank.Data, limits, version.Language), previous.FitLog, previous.Evidence, previous.HardFilters);
        version.Source = version.Source == "ai" ? "ai" : "manual";
        await RecordPairAsync(version, before, document, cancellationToken);
        Apply(version, document, report, limits);
        version.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ReviewOf(version, document, bank.Data, ReviewFields.ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>Las versiones de CV de una oferta, de la más nueva a la más vieja, con la cantidad de avisos del lint.</summary>
    public async Task<Result<IReadOnlyList<CvOfferVersion>>> ListOfferVersionsAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var profile = await owners.GetOrCreateAsync(cancellationToken);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        if (!await db.JobOffers.AnyAsync(o => o.Id == offerId && o.ProfileId == profile.Value.Id, cancellationToken))
        {
            return HuellaErrors.NotFound;
        }

        var versions = await db.CvVersions.AsNoTracking()
            .Where(v => v.ProfileId == profile.Value.Id && v.JobOfferId == offerId)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken);
        var bank = await LoadBankAsync(profile.Value, cancellationToken);
        return versions.Select(v =>
        {
            var doc = CvDocument.FromJson(v.ContentJson);
            var lint = doc is null ? 0 : CvLint.Check(doc, bank.Data, CvLimits.For(v.Level, v.Paper, v.Format), v.Pages).Count;
            return new CvOfferVersion(v.Id, v.Name, v.Language, v.CreatedAt, v.UpdatedAt, lint);
        }).ToList();
    }

    private static CvVersionSummary SummaryOf(CvVersion v) =>
        new(v.Id, v.Name, v.Level, v.Paper, v.Language, v.Format, v.Mode, v.Source, v.Pages, v.LinesUsed, v.LineBudget, v.IsPublic, v.SentAt, v.JobOfferId, v.CreatedAt, v.UpdatedAt);

    private static string Trim(string value, int max) => value.Length > max ? value[..max] : value;
}
