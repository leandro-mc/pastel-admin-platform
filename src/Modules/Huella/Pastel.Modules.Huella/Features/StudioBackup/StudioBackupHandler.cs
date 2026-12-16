using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Huella.Ai;
using Pastel.Modules.Huella.Cv;
using Pastel.Modules.Huella.Domain;
using Pastel.Modules.Huella.Features.Emails;
using Pastel.Modules.Huella.Features.Letters;
using Pastel.Modules.Huella.Features.PublicContent;
using Pastel.Modules.Huella.Features.Studio;
using Pastel.Modules.Huella.Persistence;
using Pastel.Platform.Auditing;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Huella.Features.StudioBackup;

/// <summary>
/// Respaldo de ofertas y documentos (aparte del respaldo del banco): exportar las ofertas con su estado y seguimiento, los CV,
/// las cartas, los correos y el contenido del perfil público, e importarlos en esta u otra computadora.
/// <para>
/// <b>Importar fusiona, no reemplaza</b>: lo que el archivo trae y aquí no existe se agrega; lo que está en ambos (mismo id) se
/// actualiza con lo del archivo; y lo que ya estaba aquí y el archivo no trae <b>permanece</b>. Es <b>todo o nada</b>: una sola
/// transacción con las mismas reglas de limpieza y topes de cada sección; si algo falla, nada cambia. Un id del archivo que ya
/// pertenece a otro perfil nunca se toca (la fila se crea con un id nuevo). Con <c>dryRun</c> se hace todo y se deshace, para
/// mostrar qué pasaría. No lleva claves de IA, el enlace público ni las publicaciones.
/// </para>
/// </summary>
internal sealed class StudioBackupHandler(
    HuellaDbContext db,
    OwnerProfiles owners,
    BankLoader loader,
    ContentHandler content,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock)
{
    private static readonly string[] CvModes = ["offer", "general"];
    private static readonly string[] CvSources = ["rules", "ai", "manual"];
    private static readonly string[] TextSources = ["ai", "manual"];

    // ───────────────────────────── Exportar ─────────────────────────────
    public async Task<Result<StudioBackupExport>> ExportAsync(CancellationToken cancellationToken)
    {
        var owner = await owners.GetOrCreateAsync(cancellationToken);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var profileId = owner.Value.Id;
        var offers = await db.JobOffers.AsNoTracking().Where(o => o.ProfileId == profileId).OrderBy(o => o.CreatedAt).ToListAsync(cancellationToken);
        var versions = await db.CvVersions.AsNoTracking().Where(v => v.ProfileId == profileId).OrderBy(v => v.CreatedAt).ToListAsync(cancellationToken);
        var letters = await db.CoverLetters.AsNoTracking().Where(l => l.ProfileId == profileId).OrderBy(l => l.CreatedAt).ToListAsync(cancellationToken);
        var emails = await db.ApplicationEmails.AsNoTracking().Where(e => e.ProfileId == profileId).OrderBy(e => e.CreatedAt).ToListAsync(cancellationToken);
        var publicContent = await content.GetAsync(cancellationToken);
        if (publicContent.IsFailure)
        {
            return publicContent.Error;
        }

        var export = new StudioBackupExport(
            StudioBackupRules.FormatName,
            StudioBackupRules.CurrentVersion,
            clock.UtcNow,
            offers.Select(o => new BackupOffer(
                o.Id, o.Title, o.Company, o.SourceUrl, o.RawText, o.Status, o.StatusUpdatedAt, o.AppliedAt, o.FollowUpAt, o.Notes, o.CreatedAt, o.UpdatedAt)).ToList(),
            versions.Select(v => new BackupCv(
                v.Id, v.JobOfferId, v.Name, v.Level, v.Paper, v.Language, v.Mode, v.Format, v.Focus, v.Source, v.IsPublic, v.SentAt, v.PairId,
                AsJson(v.PairPendingJson), AsJson(v.ContentJson), AsJson(v.ReportJson), v.CreatedAt, v.UpdatedAt)).ToList(),
            letters.Select(l => new BackupText(
                l.Id, l.JobOfferId, l.Name, l.Language, l.Tone, l.Source, l.SentAt, l.PairId,
                AsJson(l.PairPendingJson), AsJson(l.ContentJson), l.CreatedAt, l.UpdatedAt)).ToList(),
            emails.Select(e => new BackupText(
                e.Id, e.JobOfferId, e.Name, e.Language, e.Tone, e.Source, e.SentAt, e.PairId,
                AsJson(e.PairPendingJson), AsJson(e.ContentJson), e.CreatedAt, e.UpdatedAt)).ToList(),
            publicContent.Value);

        await AuditAsync("huella.studio.exported", new StudioCounts(offers.Count, versions.Count, letters.Count, emails.Count), cancellationToken);
        return export;
    }

    // ───────────────────────────── Importar ─────────────────────────────
    public async Task<Result<StudioImportView>> ImportAsync(StudioBackupFile? file, bool dryRun, CancellationToken cancellationToken)
    {
        if (StudioBackupRules.CheckEnvelope(file) is { } envelope)
        {
            return envelope;
        }

        var owner = await owners.GetOrCreateAsync(cancellationToken);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        // Una sola unidad de trabajo: si algo falla (validación o una excepción) la transacción no se confirma. En una
        // simulación se hace todo igual (así también se prueban las restricciones de la base) y siempre se deshace.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var applied = await ApplyAsync(owner.Value, file!, dryRun, cancellationToken);
        if (applied.IsFailure || dryRun)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return applied;
        }

        await transaction.CommitAsync(cancellationToken);
        var view = applied.Value;
        await AuditAsync("huella.studio.imported", new StudioCounts(Touched(view.Offers), Touched(view.CvVersions), Touched(view.Letters), Touched(view.Emails)), cancellationToken);
        return applied;
    }

    private async Task<Result<StudioImportView>> ApplyAsync(Profile owner, StudioBackupFile file, bool dryRun, CancellationToken cancellationToken)
    {
        var profileId = owner.Id;
        var now = clock.UtcNow;
        var errors = new FieldErrors();

        // 1. Ofertas primero: los documentos las citan por id.
        var offerRows = file.Offers ?? [];
        var offerMap = new Dictionary<Guid, Guid>();
        var mineOffers = (await db.JobOffers.Where(o => o.ProfileId == profileId).Select(o => o.Id).ToListAsync(cancellationToken)).ToHashSet();
        var offers = await ApplyOffersAsync(owner, offerRows, offerMap, mineOffers, errors, now, cancellationToken);
        if (errors.Any)
        {
            return Invalid(errors);
        }

        await db.SaveChangesAsync(cancellationToken);
        mineOffers.UnionWith(offerMap.Values);

        // 2. CV, cartas y correos.
        var versions = await ApplyCvsAsync(profileId, file.CvVersions ?? [], offerMap, mineOffers, errors, now, cancellationToken);
        var letters = await ApplyTextsAsync(profileId, "letters", file.Letters ?? [], offerMap, mineOffers, errors, now, cancellationToken);
        var emails = await ApplyTextsAsync(profileId, "emails", file.Emails ?? [], offerMap, mineOffers, errors, now, cancellationToken);
        if (errors.Any)
        {
            return Invalid(errors);
        }

        // 3. Contenido del perfil público.
        var merged = file.PublicContent is { } pc
            ? await content.MergeBackupAsync(owner, pc.Es, pc.En, pc.Sections, cancellationToken)
            : new ContentMergeResult(0, []);

        await db.SaveChangesAsync(cancellationToken);
        return new StudioImportView(dryRun, offers, versions, letters, emails, merged.Updated, merged.Skipped);
    }

    // ───────────────────────────── Ofertas ─────────────────────────────
    private async Task<SectionOutcome> ApplyOffersAsync(
        Profile owner,
        IReadOnlyList<BackupOffer> rows,
        Dictionary<Guid, Guid> offerMap,
        IReadOnlySet<Guid> mine,
        FieldErrors errors,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var profileId = owner.Id;
        if (rows.Count > StudioHandler.MaxOffers)
        {
            errors.Add("offers", $"El archivo trae más de {StudioHandler.MaxOffers} ofertas, que es lo máximo que se guarda.");
            return new SectionOutcome(0, 0, 0, mine.Count);
        }

        var wanted = Wanted(rows.Select(r => r.Id));
        var found = await db.JobOffers.Where(o => wanted.Contains(o.Id)).ToListAsync(cancellationToken);
        var rowOwners = found.ToDictionary(o => o.Id, o => o.ProfileId);
        var byId = found.ToDictionary(o => o.Id);
        var used = new HashSet<Guid>();
        BankData? bank = null;
        var created = 0;
        var updated = 0;
        var unchanged = 0;

        for (var i = 0; i < rows.Count; i++)
        {
            var item = rows[i];
            var at = $"offers[{i}]";
            var title = errors.OptionalLine($"{at}.title", item.Title, HuellaLimits.JobOffer.Title);
            var company = errors.OptionalLine($"{at}.company", item.Company, HuellaLimits.JobOffer.Company);
            var sourceUrl = errors.OptionalLink($"{at}.sourceUrl", item.SourceUrl);
            var raw = errors.Text($"{at}.rawText", item.RawText, HuellaLimits.JobOffer.RawText);
            if (raw.Length < 40)
            {
                errors.Add($"{at}.rawText", "El texto de la oferta es muy corto (debe traer al menos unas líneas).");
            }

            var notes = errors.Text($"{at}.notes", item.Notes, HuellaLimits.JobOffer.Notes);
            var status = errors.OneOf($"{at}.status", item.Status, OfferStatus.All, OfferStatus.Saved);

            var id = StudioBackupRules.ResolveId(item.Id, rowOwners, profileId, used, out var exists);
            if (item.Id is { } fileId && fileId != Guid.Empty)
            {
                offerMap.TryAdd(fileId, id);
            }

            if (errors.Any)
            {
                continue;
            }

            var offer = exists ? byId[id] : new JobOffer { Id = id, ProfileId = profileId };
            var hash = PublicProfileBuilder.Hash(raw);

            // El análisis depende del banco de hoy: solo se recalcula si la oferta es nueva o cambió su texto.
            OfferAnalysis? analysis = null;
            if (!exists || offer.AnalysisJson is null || !hash.AsSpan().SequenceEqual(offer.TextHash))
            {
                bank ??= (await LoadBankAsync(owner, cancellationToken)).Data;
                analysis = OfferAnalyzer.Analyze(raw, isFocus: false, bank);
                offer.AnalysisJson = HuellaJson.Serialize(analysis);
            }

            var finalTitle = title ?? (exists ? offer.Title : analysis!.Title);
            offer.Title = finalTitle.Length > HuellaLimits.JobOffer.Title ? finalTitle[..HuellaLimits.JobOffer.Title] : finalTitle;
            offer.Company = company;
            offer.SourceUrl = sourceUrl;
            offer.RawText = raw;
            offer.TextHash = hash;
            offer.Status = status;
            offer.StatusUpdatedAt = item.StatusUpdatedAt;
            offer.AppliedAt = item.AppliedAt;
            offer.FollowUpAt = item.FollowUpAt;
            offer.Notes = notes;

            if (!exists)
            {
                offer.CreatedAt = StudioBackupRules.Stamp(item.CreatedAt, now);
                offer.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                db.JobOffers.Add(offer);
                created++;
            }
            else if (IsModified(offer))
            {
                offer.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        if (mine.Count + created > StudioHandler.MaxOffers)
        {
            errors.Add("offers", $"Con este archivo quedarían más de {StudioHandler.MaxOffers} ofertas. Elimine alguna o quite ofertas del archivo.");
        }

        return new SectionOutcome(created, updated, unchanged, mine.Count - updated - unchanged);
    }

    // ───────────────────────────── CV ─────────────────────────────
    private async Task<SectionOutcome> ApplyCvsAsync(
        Guid profileId,
        IReadOnlyList<BackupCv> rows,
        IReadOnlyDictionary<Guid, Guid> offerMap,
        IReadOnlySet<Guid> mineOffers,
        FieldErrors errors,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existingCount = await db.CvVersions.CountAsync(v => v.ProfileId == profileId, cancellationToken);
        if (rows.Count > StudioHandler.MaxVersions)
        {
            errors.Add("cvVersions", $"El archivo trae más de {StudioHandler.MaxVersions} CV, que es lo máximo que se guarda.");
            return new SectionOutcome(0, 0, 0, existingCount);
        }

        var wanted = Wanted(rows.Select(r => r.Id));
        var found = await db.CvVersions.Where(v => wanted.Contains(v.Id)).ToListAsync(cancellationToken);
        var rowOwners = found.ToDictionary(v => v.Id, v => v.ProfileId);
        var byId = found.ToDictionary(v => v.Id);

        // A lo sumo un CV público por perfil: lo que ya está publicado manda; el archivo solo marca uno si no hay ninguno.
        var publicTaken = await db.CvVersions.AnyAsync(v => v.ProfileId == profileId && v.IsPublic, cancellationToken);
        var used = new HashSet<Guid>();
        var created = 0;
        var updated = 0;
        var unchanged = 0;

        for (var i = 0; i < rows.Count; i++)
        {
            var item = rows[i];
            var at = $"cvVersions[{i}]";
            var name = errors.RequiredLine($"{at}.name", item.Name, HuellaLimits.CvVersion.Name);
            var level = errors.OneOf($"{at}.level", item.Level, CvLimits.Levels, "mid");
            var paper = errors.OneOf($"{at}.paper", item.Paper, CvLimits.Papers, "letter");
            var language = errors.OneOf($"{at}.language", item.Language, CvLimits.Languages, "es");
            var mode = errors.OneOf($"{at}.mode", item.Mode, CvModes, "general");
            var source = errors.OneOf($"{at}.source", item.Source, CvSources, "manual");
            var focus = errors.OptionalLine($"{at}.focus", item.Focus, HuellaLimits.CvVersion.Focus);

            var document = ReadCv(at, item.Content, errors);
            var format = errors.OneOf($"{at}.format", item.Format ?? document?.Format, CvFormats.All, CvFormats.Standard);
            if (document is not null && document.Format != format)
            {
                errors.Add($"{at}.format", "El tipo de CV no coincide con el de su documento.");
            }

            var reportJson = ReadJson<CvReport>($"{at}.report", item.Report, errors);
            var pendingJson = ReadPending($"{at}.pairPending", item.PairPending, errors);
            var id = StudioBackupRules.ResolveId(item.Id, rowOwners, profileId, used, out var exists);
            if (errors.Any || document is null)
            {
                continue;
            }

            var version = exists ? byId[id] : new CvVersion { Id = id, ProfileId = profileId };
            var limits = CvLimits.For(level, paper, format);
            var contentJson = HuellaJson.Serialize(document);
            version.JobOfferId = StudioBackupRules.MapOfferId(item.OfferId, offerMap, mineOffers);
            version.Name = name;
            version.Level = level;
            version.Paper = paper;
            version.Language = language;
            version.Mode = mode;
            version.Format = format;
            version.Focus = focus;
            version.Source = source;
            version.SentAt = item.SentAt;
            version.PairId = item.PairId;
            if (!exists || !StudioBackupRules.SameJson(version.ContentJson, contentJson))
            {
                version.ContentJson = contentJson;
            }

            if (!exists || !StudioBackupRules.SameJson(version.ReportJson, reportJson))
            {
                version.ReportJson = reportJson;
            }

            if (!exists || !StudioBackupRules.SameJson(version.PairPendingJson, pendingJson))
            {
                version.PairPendingJson = pendingJson;
            }

            version.Pages = (short)CvLayout.EstimatedPages(document, limits);
            version.LinesUsed = (decimal)CvLayout.Total(document, limits);
            version.LineBudget = limits.CapacityLu;

            if (!exists)
            {
                version.IsPublic = item.IsPublic == true && !publicTaken;
                publicTaken |= version.IsPublic;
                version.CreatedAt = StudioBackupRules.Stamp(item.CreatedAt, now);
                version.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                db.CvVersions.Add(version);
                created++;
            }
            else if (IsModified(version))
            {
                version.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        if (existingCount + created > StudioHandler.MaxVersions)
        {
            errors.Add("cvVersions", $"Con este archivo quedarían más de {StudioHandler.MaxVersions} CV. Elimine alguno o quite CV del archivo.");
        }

        return new SectionOutcome(created, updated, unchanged, existingCount - updated - unchanged);
    }

    private static CvDocument? ReadCv(string at, JsonElement? element, FieldErrors errors)
    {
        if (!StudioBackupRules.TryCleanJson(element, out var json, out var problem))
        {
            errors.Add($"{at}.content", problem!);
            return null;
        }

        try
        {
            var document = CvDocument.FromJson(json);
            if (document is null)
            {
                errors.Add($"{at}.content", "El documento del CV no tiene el formato esperado.");
            }

            return document;
        }
        catch (JsonException)
        {
            errors.Add($"{at}.content", "El documento del CV no tiene el formato esperado.");
            return null;
        }
    }

    /// <summary>JSON opcional con forma conocida (el reporte de un CV): limpio y vuelto a escribir con esa forma. Falta = <c>null</c>.</summary>
    private static string? ReadJson<T>(string at, JsonElement? element, FieldErrors errors)
        where T : class
    {
        if (element is null)
        {
            return null;
        }

        if (!StudioBackupRules.TryCleanJson(element, out var json, out var problem))
        {
            errors.Add(at, problem!);
            return null;
        }

        try
        {
            var typed = HuellaJson.Deserialize<T>(json);
            return typed is null ? null : HuellaJson.Serialize(typed);
        }
        catch (JsonException)
        {
            errors.Add(at, "No tiene el formato esperado.");
            return null;
        }
    }

    /// <summary>Cambios pendientes de la pareja es/en: JSON opcional que solo se limpia (lo lee el sincronizador de parejas).</summary>
    private static string? ReadPending(string at, JsonElement? element, FieldErrors errors)
    {
        if (element is null)
        {
            return null;
        }

        if (!StudioBackupRules.TryCleanJson(element, out var json, out var problem))
        {
            errors.Add(at, problem!);
            return null;
        }

        return json;
    }

    // ───────────────────────────── Cartas y correos ─────────────────────────────
    private async Task<SectionOutcome> ApplyTextsAsync(
        Guid profileId,
        string section,
        IReadOnlyList<BackupText> rows,
        IReadOnlyDictionary<Guid, Guid> offerMap,
        IReadOnlySet<Guid> mineOffers,
        FieldErrors errors,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var isLetters = section == "letters";
        var max = isLetters ? LetterHandler.MaxLetters : EmailHandler.MaxEmails;
        var label = isLetters ? "cartas" : "correos";
        var existingCount = isLetters
            ? await db.CoverLetters.CountAsync(l => l.ProfileId == profileId, cancellationToken)
            : await db.ApplicationEmails.CountAsync(e => e.ProfileId == profileId, cancellationToken);
        if (rows.Count > max)
        {
            errors.Add(section, $"El archivo trae más de {max} {label}, que es lo máximo que se guarda.");
            return new SectionOutcome(0, 0, 0, existingCount);
        }

        var wanted = Wanted(rows.Select(r => r.Id));
        var letters = await db.CoverLetters.Where(l => isLetters && wanted.Contains(l.Id)).ToListAsync(cancellationToken);
        var emails = await db.ApplicationEmails.Where(e => !isLetters && wanted.Contains(e.Id)).ToListAsync(cancellationToken);
        var rowOwners = letters.ToDictionary(l => l.Id, l => l.ProfileId);
        foreach (var email in emails)
        {
            rowOwners[email.Id] = email.ProfileId;
        }

        var letterById = letters.ToDictionary(l => l.Id);
        var emailById = emails.ToDictionary(e => e.Id);
        var used = new HashSet<Guid>();
        var created = 0;
        var updated = 0;
        var unchanged = 0;

        for (var i = 0; i < rows.Count; i++)
        {
            var item = rows[i];
            var at = $"{section}[{i}]";
            var name = errors.RequiredLine($"{at}.name", item.Name, 120);
            var language = errors.OneOf($"{at}.language", item.Language, CvLimits.Languages, "es");
            var tone = errors.OneOf($"{at}.tone", item.Tone, LetterLimits.Tones, "formal");
            var source = errors.OneOf($"{at}.source", item.Source, TextSources, "manual");
            var contentJson = ReadText(at, isLetters, item.Content, errors);
            var pendingJson = ReadPending($"{at}.pairPending", item.PairPending, errors);
            var id = StudioBackupRules.ResolveId(item.Id, rowOwners, profileId, used, out var exists);
            if (errors.Any || contentJson is null)
            {
                continue;
            }

            var offerId = StudioBackupRules.MapOfferId(item.OfferId, offerMap, mineOffers);
            if (isLetters)
            {
                var letter = exists ? letterById[id] : new CoverLetter { Id = id, ProfileId = profileId };
                letter.JobOfferId = offerId;
                letter.Name = name;
                letter.Language = language;
                letter.Tone = tone;
                letter.Source = source;
                letter.SentAt = item.SentAt;
                letter.PairId = item.PairId;
                if (!exists || !StudioBackupRules.SameJson(letter.ContentJson, contentJson))
                {
                    letter.ContentJson = contentJson;
                }

                if (!exists || !StudioBackupRules.SameJson(letter.PairPendingJson, pendingJson))
                {
                    letter.PairPendingJson = pendingJson;
                }

                if (!exists)
                {
                    letter.CreatedAt = StudioBackupRules.Stamp(item.CreatedAt, now);
                    letter.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                    db.CoverLetters.Add(letter);
                    created++;
                }
                else if (IsModified(letter))
                {
                    letter.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                    updated++;
                }
                else
                {
                    unchanged++;
                }

                continue;
            }

            var email = exists ? emailById[id] : new ApplicationEmail { Id = id, ProfileId = profileId };
            email.JobOfferId = offerId;
            email.Name = name;
            email.Language = language;
            email.Tone = tone;
            email.Source = source;
            email.SentAt = item.SentAt;
            email.PairId = item.PairId;
            if (!exists || !StudioBackupRules.SameJson(email.ContentJson, contentJson))
            {
                email.ContentJson = contentJson;
            }

            if (!exists || !StudioBackupRules.SameJson(email.PairPendingJson, pendingJson))
            {
                email.PairPendingJson = pendingJson;
            }

            if (!exists)
            {
                email.CreatedAt = StudioBackupRules.Stamp(item.CreatedAt, now);
                email.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                db.ApplicationEmails.Add(email);
                created++;
            }
            else if (IsModified(email))
            {
                email.UpdatedAt = StudioBackupRules.Stamp(item.UpdatedAt, now);
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        if (existingCount + created > max)
        {
            errors.Add(section, $"Con este archivo quedarían más de {max} {label}. Elimine algunas o quite {label} del archivo.");
        }

        return new SectionOutcome(created, updated, unchanged, existingCount - updated - unchanged);
    }

    /// <summary>El documento de una carta (<c>LetterDoc</c>) o de un correo (<c>EmailDoc</c>), limpio y con su forma; <c>null</c> si no es válido (el motivo queda en <paramref name="errors"/>).</summary>
    private static string? ReadText(string at, bool isLetter, JsonElement? element, FieldErrors errors)
    {
        if (!StudioBackupRules.TryCleanJson(element, out var json, out var problem))
        {
            errors.Add($"{at}.content", problem!);
            return null;
        }

        try
        {
            if (isLetter)
            {
                var letter = HuellaJson.Deserialize<LetterDoc>(json);
                return letter is null ? Malformed(at, errors) : HuellaJson.Serialize(letter);
            }

            var email = HuellaJson.Deserialize<EmailDoc>(json);
            if (email is null)
            {
                return Malformed(at, errors);
            }

            // El destinatario entra en un enlace mailto: solo una dirección simple.
            if (email.To.Length > 0 && !EmailFormat.IsAddress(email.To))
            {
                errors.Add($"{at}.content.to", "Use una dirección de correo simple (sin espacios ni comas).");
                return null;
            }

            return HuellaJson.Serialize(email);
        }
        catch (JsonException)
        {
            return Malformed(at, errors);
        }
    }

    private static string? Malformed(string at, FieldErrors errors)
    {
        errors.Add($"{at}.content", "El documento no tiene el formato esperado.");
        return null;
    }

    // ───────────────────────────── Apoyo ─────────────────────────────

    /// <summary>Los ids que trae el archivo (sin vacíos ni repetidos), para buscar cuáles ya existen.</summary>
    private static List<Guid> Wanted(IEnumerable<Guid?> ids) =>
        ids.Where(id => id is { } value && value != Guid.Empty).Select(id => id!.Value).Distinct().ToList();

    /// <summary>¿Cambió algo respecto de lo guardado? (EF compara con los valores originales; asignar lo mismo no cuenta.)</summary>
    private bool IsModified(object entity)
    {
        var entry = db.Entry(entity);
        entry.DetectChanges();
        return entry.State == EntityState.Modified;
    }

    private async Task<(BankData Data, AiBank Bank)> LoadBankAsync(Profile profile, CancellationToken cancellationToken)
    {
        var notes = await owners.GetNotesAsync(profile, cancellationToken);
        var records = await loader.LoadAsync(profile.Id, cancellationToken);
        var bank = new AiBank(profile, notes, records, clock.UtcNow.Year, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
        return (bank.Data, bank);
    }

    private static JsonElement? AsJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<JsonElement>(json);

    /// <summary>Con muchos problemas se listan los primeros y se resume el resto.</summary>
    private static Error Invalid(FieldErrors errors)
    {
        var all = errors.ToDictionary();
        if (all.Count <= StudioBackupRules.MaxListedProblems)
        {
            return HuellaErrors.StudioBackupInvalid(all);
        }

        var shown = all.Take(StudioBackupRules.MaxListedProblems).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        shown["file"] = [$"Hay {all.Count - StudioBackupRules.MaxListedProblems} problemas más; corrija estos primero."];
        return HuellaErrors.StudioBackupInvalid(shown);
    }

    private static int Touched(SectionOutcome outcome) => outcome.Created + outcome.Updated;

    private sealed record StudioCounts(int Offers, int CvVersions, int Letters, int Emails);

    /// <summary>Quién y cuántos elementos; nunca el contenido.</summary>
    private Task AuditAsync(string action, StudioCounts counts, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditRecord(action, HuellaPermissions.Code, currentUser.UserId, Target: "huella.studio", After: counts), cancellationToken);
}
