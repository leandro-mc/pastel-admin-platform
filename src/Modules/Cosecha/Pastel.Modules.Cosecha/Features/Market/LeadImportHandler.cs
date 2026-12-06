using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.Platform.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record ImportRow(
    string? Organization, string? Website, string? Email, string? Name, string? RoleTitle, string? Phone, string? Country, string? City, string? Type);

internal sealed record ImportRequest(
    IReadOnlyList<ImportRow>? Rows, string? Source, ContactBasis Basis, string? DefaultCountry, string? Language, bool CheckMx, bool DryRun);

internal sealed record ImportRowResult(int Row, string Organization, string? Email, string Status, IReadOnlyList<string> Notes, Guid? LeadId);

internal sealed record ImportResult(bool DryRun, int Created, int ContactsAdded, IReadOnlyDictionary<string, int> Totals, IReadOnlyList<ImportRowResult> Rows);

/// <summary>
/// Importación de prospectos (ficha §11): pegar o subir una lista, deduplicar por organización, dominio y correo, validar
/// la forma del correo, si es de rol o personal y si su dominio recibe correo (MX), y respetar la lista de supresión. Nunca se
/// inventa un dato: lo que falta queda vacío. Primero se revisa sin guardar; luego se confirma.
/// </summary>
internal sealed class LeadImportHandler(CosechaDbContext db, Stamper stamper, MarketContext market, DnsLookup dns)
{
    private const int MaxRows = 500;
    private const int MaxMxChecks = 60;

    private static readonly Dictionary<string, LeadType> TypeWords = new(StringComparer.Ordinal)
    {
        ["feria"] = LeadType.Fair,
        ["fair"] = LeadType.Fair,
        ["fruteria"] = LeadType.Fruteria,
        ["verduleria"] = LeadType.Fruteria,
        ["greengrocer"] = LeadType.Fruteria,
        ["restaurante"] = LeadType.Restaurant,
        ["restaurant"] = LeadType.Restaurant,
        ["hotel"] = LeadType.Restaurant,
        ["soda"] = LeadType.Restaurant,
        ["procesador"] = LeadType.Processor,
        ["heladeria"] = LeadType.Processor,
        ["jugos"] = LeadType.Processor,
        ["processor"] = LeadType.Processor,
        ["mayorista"] = LeadType.Wholesaler,
        ["wholesaler"] = LeadType.Wholesaler,
        ["distribuidor"] = LeadType.Wholesaler,
        ["distributor"] = LeadType.Wholesaler,
        ["supermercado"] = LeadType.Supermarket,
        ["supermarket"] = LeadType.Supermarket,
        ["importador"] = LeadType.Importer,
        ["importer"] = LeadType.Importer,
        ["exportador"] = LeadType.ExportPartner,
        ["exporter"] = LeadType.ExportPartner,
        ["consolidador"] = LeadType.ExportPartner,
    };

    private static readonly HashSet<string> SpanishSpeaking =
        ["ES", "MX", "GT", "SV", "HN", "NI", "PA", "CO", "VE", "EC", "PE", "BO", "CL", "AR", "UY", "PY", "DO", "PR", "CU"];

    private static readonly Dictionary<string, string> CountryWords = new(StringComparer.Ordinal)
    {
        ["costa rica"] = "CR",
        ["estados unidos"] = "US",
        ["usa"] = "US",
        ["eeuu"] = "US",
        ["ee. uu."] = "US",
        ["united states"] = "US",
        ["canada"] = "CA",
        ["espana"] = "ES",
        ["spain"] = "ES",
        ["panama"] = "PA",
        ["nicaragua"] = "NI",
        ["guatemala"] = "GT",
        ["honduras"] = "HN",
        ["el salvador"] = "SV",
        ["mexico"] = "MX",
        ["alemania"] = "DE",
        ["germany"] = "DE",
        ["paises bajos"] = "NL",
        ["holanda"] = "NL",
        ["netherlands"] = "NL",
        ["francia"] = "FR",
        ["france"] = "FR",
        ["italia"] = "IT",
        ["reino unido"] = "GB",
        ["united kingdom"] = "GB",
        ["uk"] = "GB",
    };

    public async Task<Result<ImportResult>> RunAsync(ImportRequest request, CancellationToken ct)
    {
        var rows = request.Rows ?? [];
        var errors = new FieldErrors();
        if (rows.Count is 0 or > MaxRows)
        {
            errors.Add("rows", $"La lista debe tener entre 1 y {MaxRows} filas.");
        }

        var source = errors.RequiredText("source", request.Source, 2, 100);
        var fallbackCountry = ParseCountry(request.DefaultCountry) ?? MarketLadder.Home;
        var language = request.Language is "en" ? "en" : "es";
        if (errors.Any)
        {
            return errors.ToError("cosecha.import.invalid");
        }

        var existingLeads = await db.Leads.AsNoTracking().Select(l => new { l.Id, l.NormalizedName, l.Domain }).ToListAsync(ct);
        var byName = existingLeads.GroupBy(l => l.NormalizedName).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal);
        var byDomain = existingLeads.Where(l => l.Domain != null).GroupBy(l => l.Domain!).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal);
        var knownEmails = (await db.LeadContacts.AsNoTracking().Where(c => c.Email != null).Select(c => c.Email!).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var emails = rows.Select(r => EmailCheck.Normalize(r.Email)).OfType<string>().ToList();
        var suppressed = await market.SuppressedAsync(emails, ct);
        var mx = request.CheckMx ? await MxAsync(emails, ct) : new Dictionary<string, bool?>(StringComparer.Ordinal);

        var results = new List<ImportRowResult>();
        var planned = new Dictionary<string, (Lead Lead, List<LeadContact> Contacts)>(StringComparer.Ordinal);
        var toExisting = new List<(Guid LeadId, LeadContact Contact)>();
        var seenEmails = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var notes = new List<string>();
            var organization = Texts.Clean(row.Organization);
            var rawEmail = Texts.Clean(row.Email);
            var email = EmailCheck.Normalize(rawEmail);
            var phone = PhoneCheck.Normalize(row.Phone);
            var country = ParseCountry(row.Country) ?? fallbackCountry;
            if (organization is null || organization.Length < 2)
            {
                results.Add(new ImportRowResult(i + 1, organization ?? "—", rawEmail, "invalid", ["Falta la organización."], null));
                continue;
            }

            organization = Texts.Truncate(organization, 150);
            if (rawEmail is not null && email is null)
            {
                results.Add(new ImportRowResult(i + 1, organization, rawEmail, "invalid", ["El correo no tiene un formato válido."], null));
                continue;
            }

            if (Texts.Clean(row.Phone) is not null && phone is null)
            {
                notes.Add("Teléfono no válido: se omitió.");
            }

            if (email is not null && suppressed.Contains(email))
            {
                results.Add(new ImportRowResult(i + 1, organization, email, "suppressed", ["Está en la lista de supresión: no se importa."], null));
                continue;
            }

            if (email is not null)
            {
                notes.Add(EmailCheck.IsRole(email) ? "Correo de rol profesional." : "Correo personal: prefiera uno de rol.");
                if (EmailCheck.IsFreeDomain(EmailCheck.DomainOf(email)))
                {
                    notes.Add("Dominio gratuito: no sirve para deduplicar por dominio.");
                }

                if (mx.TryGetValue(EmailCheck.DomainOf(email), out var hasMx) && hasMx == false)
                {
                    notes.Add("El dominio no recibe correo (sin MX): revise el dato.");
                }

                if (OutreachGuards.IsEurope(country) && !EmailCheck.IsRole(email))
                {
                    notes.Add("UE/RU: con correo personal no se le podrá escribir en frío.");
                }
            }

            var domain = EmailCheck.DomainFromWebsite(row.Website)
                ?? (email is not null && !EmailCheck.IsFreeDomain(EmailCheck.DomainOf(email)) ? EmailCheck.DomainOf(email) : null);
            var normalized = Texts.Normalize(organization);
            var contact = email is null && phone is null
                ? null
                : NewContact(Texts.Clean(row.Name) ?? organization, Texts.Clean(row.RoleTitle), email, phone, request.Basis, source!);

            if (email is not null && (knownEmails.Contains(email) || !seenEmails.Add(email)))
            {
                results.Add(new ImportRowResult(i + 1, organization, email, "duplicate", ["Ese correo ya está registrado."], null));
                continue;
            }

            var existingId = (domain is not null && byDomain.TryGetValue(domain, out var byD)) ? byD : byName.TryGetValue(normalized, out var byN) ? byN : (Guid?)null;
            if (existingId is { } leadId)
            {
                if (contact is null)
                {
                    results.Add(new ImportRowResult(i + 1, organization, email, "duplicate", ["La organización ya existe y la fila no trae un contacto nuevo."], leadId));
                    continue;
                }

                toExisting.Add((leadId, contact));
                results.Add(new ImportRowResult(i + 1, organization, email, "addContact", [.. notes, "La organización ya existe: se agrega este contacto."], leadId));
                continue;
            }

            var key = domain ?? normalized;
            if (planned.TryGetValue(key, out var group) || planned.TryGetValue(normalized, out group))
            {
                if (contact is not null)
                {
                    group.Contacts.Add(contact);
                }

                results.Add(new ImportRowResult(i + 1, organization, email, "merged", [.. notes, "Misma organización que una fila anterior: se une como contacto."], group.Lead.Id));
                continue;
            }

            var lead = new Lead
            {
                Organization = organization,
                NormalizedName = normalized,
                Domain = domain,
                Type = ParseType(row.Type) ?? LeadType.Other,
                Country = country,
                City = Texts.Clean(row.City) is { } city ? Texts.Truncate(city, 100) : null,
                Website = EmailCheck.DomainFromWebsite(row.Website) is null ? null : Texts.Truncate(row.Website!.Trim(), 300),
                Language = country == MarketLadder.Home ? language : SpanishSpeaking.Contains(country) ? "es" : "en",
                Source = source,
                Stage = LeadStage.New,
            };
            if (ParseType(row.Type) is null)
            {
                notes.Add("Tipo sin reconocer: quedó como «Otro».");
            }

            planned[key] = (lead, contact is null ? [] : [contact]);
            if (key != normalized)
            {
                planned[normalized] = planned[key];
            }

            results.Add(new ImportRowResult(i + 1, organization, email, "new", notes, lead.Id));
        }

        var newLeads = planned.Values.Select(v => v.Lead).Distinct().ToList();
        if (!request.DryRun && (newLeads.Count > 0 || toExisting.Count > 0))
        {
            await TransactionRunner.RunSerializableAsync(
                db,
                async token =>
                {
                    foreach (var lead in newLeads)
                    {
                        db.Leads.Add(stamper.Created(lead));
                        var contacts = planned.Values.First(v => v.Lead == lead).Contacts;
                        for (var c = 0; c < contacts.Count; c++)
                        {
                            contacts[c].LeadId = lead.Id;
                            contacts[c].SortOrder = c;
                            contacts[c].IsPrimary = c == 0;
                            db.LeadContacts.Add(contacts[c]);
                        }

                        market.Log(lead.Id, ActivityKind.Import, $"Importado de «{lead.Source}».");
                    }

                    foreach (var (leadId, contact) in toExisting)
                    {
                        contact.LeadId = leadId;
                        contact.SortOrder = 50;
                        db.LeadContacts.Add(contact);
                        market.Log(leadId, ActivityKind.Import, $"Se agregó {contact.Name} desde una importación.");
                    }

                    await db.SaveChangesAsync(token);
                    return true;
                },
                ct);
        }

        var totals = results.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        return new ImportResult(request.DryRun, request.DryRun ? 0 : newLeads.Count, request.DryRun ? 0 : toExisting.Count, totals, results);
    }

    private async Task<Dictionary<string, bool?>> MxAsync(IEnumerable<string> emails, CancellationToken ct)
    {
        var result = new Dictionary<string, bool?>(StringComparer.Ordinal);
        foreach (var domain in emails.Select(EmailCheck.DomainOf).Where(d => !EmailCheck.IsFreeDomain(d)).Distinct().Take(MaxMxChecks))
        {
            result[domain] = await dns.HasMxAsync(domain, ct);
        }

        return result;
    }

    private static LeadContact NewContact(string name, string? role, string? email, string? phone, ContactBasis basis, string source) => new()
    {
        Name = Texts.Truncate(name, 120),
        RoleTitle = role is null ? null : Texts.Truncate(role, 100),
        Email = email,
        EmailIsRole = email is not null && EmailCheck.IsRole(email),
        Phone = phone,
        EmailBasis = email is null ? ContactBasis.None : basis,
        PhoneBasis = phone is null ? ContactBasis.None : basis,
        WhatsAppBasis = ContactBasis.None,
        BasisSource = Texts.Truncate($"Importación: {source}", 200),
        BasisRecordedAt = DateTimeOffset.UtcNow,
        UnsubscribeToken = MarketContext.NewUnsubscribeToken(),
    };

    private static string Plain(string text) =>
        new string(text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());

    public static LeadType? ParseType(string? value)
    {
        if (Texts.Clean(value) is not { } text)
        {
            return null;
        }

        if (Enum.TryParse<LeadType>(text, ignoreCase: true, out var direct))
        {
            return direct;
        }

        var plain = Plain(text);
        return TypeWords.FirstOrDefault(pair => plain.Contains(pair.Key, StringComparison.Ordinal)).Key is { } hit ? TypeWords[hit] : null;
    }

    public static string? ParseCountry(string? value)
    {
        if (Texts.Clean(value) is not { } text)
        {
            return null;
        }

        if (text.Length == 2 && text.All(char.IsAsciiLetter))
        {
            return text.ToUpperInvariant();
        }

        return CountryWords.TryGetValue(Plain(text), out var code) ? code : null;
    }
}
