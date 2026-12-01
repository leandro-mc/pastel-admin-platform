using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pastel.Documents;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Persistence;
using Pastel.Platform.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record KitSaveRequest(KitSettings? Kit, uint Version);

internal sealed record KitAdminDto(KitSettings Kit, string? Url, IReadOnlyList<WeekSupply> Weeks, string? QrSvg, bool PdfAvailable, string? Organization, uint Version);

internal sealed record PublicCertification(string Name, string Status, DateOnly? ValidUntil);

internal sealed record PublicKitDto(
    string? Organization, LocalText Title, LocalText Subtitle, LocalText Description, string? Variety, LocalText Sizes, LocalText Packaging,
    LocalText MinimumOrder, LocalText ShelfLife, LocalText ColdHandling, IReadOnlyList<string> Incoterms, IReadOnlyList<PublicCertification> Certifications,
    IReadOnlyList<FaqItem> Faq, IReadOnlyList<WeekSupply> Weeks);

internal sealed record InboundRequest(
    string? Name, string? Organization, string? Email, string? Phone, string? Country, string? Kind, string? Message, string? Language, bool Consent, string? Website);

/// <summary>
/// Kit comercial público (ficha §11): una página por enlace-capacidad (<c>/cosecha/oferta#token</c>: el token va en el fragmento para que no llegue a los registros del servidor; sin indexar) en
/// español e inglés, con la oferta semanal prometible y un formulario que crea un prospecto entrante. Además, la ficha en PDF
/// de una página con su código QR para ferias, y el PDF de cada cotización.
/// </summary>
internal sealed class KitHandler(
    CosechaDbContext db, Stamper stamper, MarketContext market, MarketSettingsStore settings, LeadsHandler leads, SalesHandler sales, IDocumentRenderer documents)
{
    public const int TokenLength = 43;
    private static readonly Lazy<string> KitTemplate = new(() => Template("kit.typ"));
    private static readonly Lazy<string> QuoteTemplate = new(() => Template("quote.typ"));
    private static readonly HashSet<string> Incoterms = ["EXW", "FCA", "FOB", "CIP"];
    private static readonly HashSet<string> CertificationStates = ["Valid", "InProgress", "ToVerify"];

    public async Task<KitAdminDto> AdminAsync(string origin, CancellationToken ct)
    {
        var (kit, version) = await settings.GetVersionedAsync(MarketSettingsStore.Kit, () => new KitSettings(), ct);
        var url = await UrlAsync(origin, ct);
        var sender = await settings.SenderAsync(ct);
        return new KitAdminDto(
            kit, url, await market.PromisableWeeksAsync(kit.Weeks, kit.ReliabilityFactor, ct), url is null ? null : QrCode.Encode(url).ToSvg("#17201b"),
            documents.IsAvailable, sender.Organization, version);
    }

    public async Task<Result<KitAdminDto>> SaveAsync(KitSaveRequest request, string origin, CancellationToken ct)
    {
        var kit = request.Kit ?? new KitSettings();
        var errors = new FieldErrors();
        LocalText Clean(LocalText? text, string field, int max)
        {
            var es = errors.OptionalText($"{field}.es", text?.Es, max);
            var en = errors.OptionalText($"{field}.en", text?.En, max);
            return new LocalText(es, en);
        }

        var clean = kit with
        {
            Title = Clean(kit.Title, "title", 120),
            Subtitle = Clean(kit.Subtitle, "subtitle", 200),
            Description = Clean(kit.Description, "description", 1200),
            Variety = errors.OptionalText("variety", kit.Variety, 120),
            Sizes = Clean(kit.Sizes, "sizes", 200),
            Packaging = Clean(kit.Packaging, "packaging", 200),
            MinimumOrder = Clean(kit.MinimumOrder, "minimumOrder", 120),
            ShelfLife = Clean(kit.ShelfLife, "shelfLife", 200),
            ColdHandling = Clean(kit.ColdHandling, "coldHandling", 300),
            Incoterms = (kit.Incoterms ?? []).Where(Incoterms.Contains).Distinct().ToList(),
            Certifications = (kit.Certifications ?? []).Take(12)
                .Where(c => Texts.Clean(c.Name) is not null)
                .Select(c => new Certification(Texts.Truncate(c.Name.Trim(), 120), CertificationStates.Contains(c.Status) ? c.Status : "ToVerify", c.ValidUntil)).ToList(),
            Faq = (kit.Faq ?? []).Take(12).Select((f, i) => new FaqItem(Clean(f.Question, $"faq[{i}].question", 200), Clean(f.Answer, $"faq[{i}].answer", 800))).ToList(),
            ReliabilityFactor = Math.Clamp(kit.ReliabilityFactor, 0.5m, 1m),
            Weeks = Math.Clamp(kit.Weeks, 4, 16),
        };
        if (clean.Published && string.IsNullOrWhiteSpace(clean.Title?.Es) && string.IsNullOrWhiteSpace(clean.Title?.En))
        {
            errors.Add("title.es", "Para publicar el kit escriba al menos el título.");
        }

        if (errors.Any)
        {
            return errors.ToError("cosecha.kit.invalid");
        }

        await settings.SaveAsync(MarketSettingsStore.Kit, clean, request.Version, ct);
        if (clean.Published && !await db.KitLinks.AnyAsync(k => k.RevokedAt == null, ct))
        {
            await NewLinkAsync(ct);
        }

        return await AdminAsync(origin, ct);
    }

    /// <summary>Crea un enlace nuevo e invalida el anterior (por ejemplo, si el enlace circuló donde no debía).</summary>
    public async Task<KitAdminDto> RegenerateAsync(string origin, CancellationToken ct)
    {
        await NewLinkAsync(ct);
        return await AdminAsync(origin, ct);
    }

    public async Task<Result<PublicKitDto>> PublicAsync(string? token, CancellationToken ct)
    {
        if (!await ValidAsync(token, ct))
        {
            return MarketErrors.KitNotFound;
        }

        var kit = await settings.KitAsync(ct);
        var sender = await settings.SenderAsync(ct);
        var weeks = await market.PromisableWeeksAsync(kit.Weeks, kit.ReliabilityFactor, ct);
        return new PublicKitDto(
            sender.Organization, kit.Title ?? new(), kit.Subtitle ?? new(), kit.Description ?? new(), kit.Variety, kit.Sizes ?? new(), kit.Packaging ?? new(),
            kit.MinimumOrder ?? new(), kit.ShelfLife ?? new(), kit.ColdHandling ?? new(), kit.Incoterms ?? [],
            (kit.Certifications ?? []).Select(c => new PublicCertification(c.Name, c.Status, c.ValidUntil)).ToList(), kit.Faq ?? [], weeks);
    }

    /// <summary>
    /// «Pedir muestra o cotización» desde el kit: crea un prospecto entrante (base legal: lo pidió el interesado) o suma la
    /// solicitud al prospecto que ya existía con ese correo u organización. El campo <c>website</c> es una trampa para robots.
    /// </summary>
    public async Task<Result<bool>> InboundAsync(string? token, InboundRequest request, CancellationToken ct)
    {
        if (!await ValidAsync(token, ct))
        {
            return MarketErrors.KitNotFound;
        }

        if (!string.IsNullOrEmpty(request.Website))
        {
            return true;
        }

        var errors = new FieldErrors();
        var en = request.Language == "en";
        var name = errors.RequiredText("name", request.Name, 2, 120);
        var organization = errors.RequiredText("organization", request.Organization, 2, 150);
        var email = EmailCheck.Normalize(request.Email);
        if (email is null)
        {
            errors.Add("email", en ? "Please check the email." : "Revise el correo.");
        }

        var phone = Texts.Clean(request.Phone) is null ? null : PhoneCheck.Normalize(request.Phone);
        var message = errors.OptionalText("message", request.Message, 1000);
        if (!request.Consent)
        {
            errors.Add("consent", en ? "Please accept so we can answer you." : "Acepte para que podamos responderle.");
        }

        if (errors.Any)
        {
            return errors.ToError("cosecha.kit.request_invalid", en ? "Please check the form." : "Revise el formulario.");
        }

        var kind = request.Kind == "quote" ? (en ? "a quote" : "una cotización") : (en ? "a sample" : "una muestra");
        var text = $"Pidió {kind} desde el kit comercial.{(message is null ? string.Empty : $" Mensaje: {message}")}";
        var contact = new LeadContactRequest(name, null, email, phone, ContactBasis.Requested, phone is null ? ContactBasis.None : ContactBasis.Requested, ContactBasis.None, "Formulario del kit comercial", true);
        var known = await db.LeadContacts.AsNoTracking().Where(c => c.Email == email).Select(c => (Guid?)c.LeadId).FirstOrDefaultAsync(ct);
        var normalized = Texts.Normalize(organization!);
        var domain = EmailCheck.IsFreeDomain(EmailCheck.DomainOf(email!)) ? null : EmailCheck.DomainOf(email!);
        var existing = known ?? await db.Leads.AsNoTracking().Where(l => l.NormalizedName == normalized || (domain != null && l.Domain == domain)).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct);
        if (existing is { } leadId)
        {
            if (known is null)
            {
                await leads.AddContactAsync(leadId, contact, ct);
            }

            var lead = await db.Leads.FirstAsync(l => l.Id == leadId, ct);
            lead.IsInbound = true;
            lead.NextAction = "Responder la solicitud del kit";
            lead.NextActionOn = market.Today;
            stamper.Updated(lead);
            market.Log(leadId, ActivityKind.Inbound, text, MarketChannel.Email);
            await db.SaveChangesAsync(ct);
            return true;
        }

        var country = LeadImportHandler.ParseCountry(request.Country) ?? MarketLadder.Home;
        var created = await leads.CreateAsync(
            new LeadRequest(organization, LeadType.Other, country, null, null, en ? "en" : "es", "Kit comercial", null, null, null, null, null,
                "Responder la solicitud del kit", market.Today, null, null, [contact], 0),
            ct);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var row = await db.Leads.FirstAsync(l => l.Id == created.Value.Id, ct);
        row.IsInbound = true;
        market.Log(row.Id, ActivityKind.Inbound, text, MarketChannel.Email);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Result<byte[]>> KitPdfAsync(string origin, string language, CancellationToken ct)
    {
        if (!documents.IsAvailable)
        {
            return DocumentErrors.Unavailable;
        }

        var en = language == "en";
        var kit = await settings.KitAsync(ct);
        var sender = await settings.SenderAsync(ct);
        var url = await UrlAsync(origin, ct);
        var weeks = await market.PromisableWeeksAsync(kit.Weeks, kit.ReliabilityFactor, ct);
        string Pick(LocalText? text) => (en ? text?.En ?? text?.Es : text?.Es ?? text?.En) ?? string.Empty;
        var culture = CultureInfo.GetCultureInfo(en ? "en-US" : "es-CR");
        var facts = new List<object>();
        void Fact(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new { label, value });
            }
        }

        Fact(en ? "Variety" : "Variedad", kit.Variety);
        Fact(en ? "Sizes" : "Calibres", Pick(kit.Sizes));
        Fact(en ? "Packaging" : "Empaque", Pick(kit.Packaging));
        Fact(en ? "Minimum order" : "Pedido mínimo", Pick(kit.MinimumOrder));
        Fact(en ? "Shelf life" : "Vida útil", Pick(kit.ShelfLife));
        Fact(en ? "Cold handling" : "Manejo de frío", Pick(kit.ColdHandling));
        Fact("Incoterms", kit.Incoterms is { Count: > 0 } list ? string.Join(", ", list) : null);
        var data = new
        {
            lang = en ? "en" : "es",
            title = Pick(kit.Title) is { Length: > 0 } title ? title : (sender.Organization ?? "Cosecha"),
            subtitle = Pick(kit.Subtitle),
            description = Pick(kit.Description),
            qr = url is null ? string.Empty : QrCode.Encode(url).ToSvg("#17201b"),
            facts,
            weeks = weeks.Select(w => new { label = w.WeekStart.ToString(en ? "MMM d" : "d MMM", culture), kg = w.Kg, text = $"~{w.Kg:0} kg" }),
            certifications = (kit.Certifications ?? []).Select(c => new { name = c.Name, status = StatusText(c, en, culture) }),
            faq = (kit.Faq ?? []).Select(f => new { question = Pick(f.Question), answer = Pick(f.Answer) }).Where(f => f.question.Length > 0),
            contact = string.Join(" · ", new[] { sender.Organization, sender.Email, sender.PhysicalAddress, url }.Where(x => !string.IsNullOrWhiteSpace(x))),
            labels = new
            {
                scan = en ? "Scan to request a sample" : "Escanee para pedir una muestra",
                facts = en ? "Product" : "Producto",
                availability = en ? "Estimated weekly availability" : "Disponibilidad semanal estimada",
                availabilityNote = en ? "Promisable volume per week; we confirm each order in writing." : "Oferta que podemos prometer por semana; confirmamos cada pedido por escrito.",
                documents = en ? "Documents" : "Documentos",
                faq = en ? "Frequently asked questions" : "Preguntas frecuentes",
            },
        };
        return await documents.RenderAsync(new DocumentRequest(KitTemplate.Value, JsonSerializer.Serialize(data), DocumentFormat.Pdf), ct);
    }

    public async Task<Result<byte[]>> QuotePdfAsync(Guid id, CancellationToken ct)
    {
        if (!documents.IsAvailable)
        {
            return DocumentErrors.Unavailable;
        }

        var found = await sales.QuoteAsync(id, ct);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var q = found.Value;
        var en = q.Language == "en";
        var culture = CultureInfo.GetCultureInfo(en ? "en-US" : "es-CR");
        var sender = await settings.SenderAsync(ct);
        string Money(decimal value) => q.Currency == "USD" ? "US$ " + value.ToString("N2", culture) : "₡ " + value.ToString("N2", culture);
        var data = new
        {
            lang = en ? "en" : "es",
            title = en ? $"Quote No. {q.Number}" : $"Cotización N.º {q.Number}",
            date = q.CreatedAt.ToOffset(CostaRicaTime.Offset).ToString("d", culture),
            validUntil = q.ValidUntil.ToString("d", culture),
            seller = new { name = sender.Organization ?? sender.Name ?? "Cosecha", address = sender.PhysicalAddress ?? string.Empty, email = sender.Email ?? string.Empty },
            buyer = new { name = q.Organization, country = q.Country },
            incoterm = q.Incoterm.ToString(),
            place = q.Place ?? string.Empty,
            currency = q.Currency,
            lines = q.Lines.Select(l => new { description = l.Description, kg = l.Kg.ToString("N2", culture), price = Money(l.PricePerKg), subtotal = Money(l.Subtotal) }),
            total = Money(q.Total),
            paymentTerms = q.PaymentTerms ?? q.SuggestedTerms,
            notes = q.Notes ?? string.Empty,
            labels = new
            {
                date = en ? "Date" : "Fecha",
                validUntil = en ? "Valid until" : "Válida hasta",
                buyer = en ? "For" : "Para",
                terms = en ? "Delivery terms" : "Condiciones de entrega",
                currency = en ? "Currency" : "Moneda",
                description = en ? "Product" : "Producto",
                kg = "kg",
                price = en ? "Price per kg" : "Precio por kg",
                subtotal = "Subtotal",
                total = "Total",
                payment = en ? "Payment terms" : "Condiciones de pago",
                notes = en ? "Notes" : "Notas",
                footer = en ? "Prices per kilogram. Subject to availability at the time of confirmation." : "Precios por kilogramo. Sujeta a disponibilidad al confirmar el pedido.",
            },
        };
        return await documents.RenderAsync(new DocumentRequest(QuoteTemplate.Value, JsonSerializer.Serialize(data), DocumentFormat.Pdf), ct);
    }

    private static string StatusText(Certification c, bool en, CultureInfo culture) => c.Status switch
    {
        "Valid" => (en ? "valid" : "vigente") + (c.ValidUntil is { } d ? (en ? " until " : " hasta ") + d.ToString("d", culture) : string.Empty),
        "InProgress" => en ? "in progress" : "en trámite",
        _ => en ? "to be verified" : "por verificar",
    };

    private async Task<string?> UrlAsync(string origin, CancellationToken ct)
    {
        var kit = await settings.KitAsync(ct);
        var token = await db.KitLinks.AsNoTracking().Where(k => k.RevokedAt == null).Select(k => k.Token).FirstOrDefaultAsync(ct);
        return kit.Published && token is not null ? $"{origin}/cosecha/oferta#{token}" : null;
    }

    private async Task<bool> ValidAsync(string? token, CancellationToken ct)
    {
        if (token is null || token.Length != TokenLength || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return false;
        }

        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(token));
        return await db.KitLinks.AnyAsync(k => k.TokenHash == hash && k.RevokedAt == null, ct) && (await settings.KitAsync(ct)).Published;
    }

    private Task NewLinkAsync(CancellationToken ct) =>
        TransactionRunner.RunSerializableAsync(
            db,
            async token =>
            {
                await db.KitLinks.Where(k => k.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(k => k.RevokedAt, stamper.Now), token);
                var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
                db.KitLinks.Add(new KitLink { Token = value, TokenHash = SHA256.HashData(Encoding.ASCII.GetBytes(value)), CreatedAt = stamper.Now });
                await db.SaveChangesAsync(token);
                return true;
            },
            ct);

    private static string Template(string file)
    {
        var assembly = typeof(KitHandler).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("Templates." + file, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
