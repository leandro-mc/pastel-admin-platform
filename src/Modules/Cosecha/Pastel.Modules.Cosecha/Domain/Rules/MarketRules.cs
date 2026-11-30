using System.Globalization;
using System.Net.Mail;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Pastel.Modules.Cosecha.Domain.Rules;

/// <summary>Pesos de la puntuación de encaje (ajustables por el propietario). Se normalizan para sumar 100.</summary>
internal sealed record ScoreWeights(int Type = 30, int Volume = 20, int Season = 15, int Requirements = 15, int Channel = 10, int Interest = 10)
{
    public int Total => Type + Volume + Season + Requirements + Channel + Interest;
}

internal sealed record ScorePart(string Code, int Weight, int Points, string Detail);

internal sealed record LeadScoreResult(int Total, IReadOnlyList<ScorePart> Parts, IReadOnlyList<string> MissingRequirements);

/// <summary>Lo que la puntuación necesita saber del prospecto, sin depender de la base de datos.</summary>
internal sealed record ScoreInput(
    LeadType Type,
    string Country,
    decimal? EstimatedKgPerWeek,
    IReadOnlyCollection<int> SeasonMonths,
    IReadOnlyCollection<string> RequirementCodes,
    LeadStage Stage,
    bool IsInbound,
    IReadOnlyCollection<ContactBasis> ChannelBases,
    bool HasReachableContact);

/// <summary>Lo que la puntuación necesita saber de la asociación.</summary>
internal sealed record ScoreContext(int TargetRung, decimal WeeklySupplyKg, IReadOnlyCollection<int> OurSeasonMonths, IReadOnlyCollection<string> RequirementsWeMeet);

/// <summary>
/// Escalera de mercados (requisitos §6.1): 0 cercano directo · 1 nacional formal · 2 regional · 3 exportación con socio ·
/// 4 exportación directa. No se salta peldaños: el encaje premia el peldaño actual y el siguiente.
/// </summary>
internal static class MarketLadder
{
    public const string Home = "CR";
    private static readonly HashSet<string> Region = ["GT", "SV", "HN", "NI", "PA", "BZ"];

    public static int RungOf(LeadType type, string country)
    {
        if (type == LeadType.ExportPartner)
        {
            return 3;
        }

        if (country == Home)
        {
            return type is LeadType.Wholesaler or LeadType.Supermarket or LeadType.Importer ? 1 : 0;
        }

        return Region.Contains(country) ? 2 : 4;
    }

    /// <summary>Peldaño recomendado según las fases de la ruta completas en orden (A, B, C, D, E).</summary>
    public static int TargetRung(int completedPhasesInOrder) => completedPhasesInOrder switch
    {
        <= 2 => 0,
        3 => 1,
        4 => 2,
        _ => 3,
    };
}

/// <summary>Puntuación de encaje 0–100 explicable (requisitos §6.3). Función pura: mismo resultado para la misma entrada.</summary>
internal static class LeadScore
{
    public static LeadScoreResult Compute(ScoreInput lead, ScoreContext us, ScoreWeights weights)
    {
        var scale = weights.Total > 0 ? 100m / weights.Total : 0m;
        var parts = new List<ScorePart>
        {
            Part("type", weights.Type, scale, TypeFit(lead, us, out var typeDetail), typeDetail),
            Part("volume", weights.Volume, scale, VolumeFit(lead.EstimatedKgPerWeek, us.WeeklySupplyKg, out var volumeDetail), volumeDetail),
            Part("season", weights.Season, scale, SeasonFit(lead.SeasonMonths, us.OurSeasonMonths, out var seasonDetail), seasonDetail),
            Part("requirements", weights.Requirements, scale, RequirementsFit(lead.RequirementCodes, us.RequirementsWeMeet, out var reqDetail), reqDetail),
            Part("channel", weights.Channel, scale, ChannelFit(lead.ChannelBases, lead.HasReachableContact, out var channelDetail), channelDetail),
            Part("interest", weights.Interest, scale, InterestFit(lead.Stage, lead.IsInbound, out var interestDetail), interestDetail),
        };
        var missing = lead.RequirementCodes.Where(code => !us.RequirementsWeMeet.Contains(code)).ToList();
        return new LeadScoreResult(Math.Min(100, parts.Sum(p => p.Points)), parts, missing);
    }

    private static ScorePart Part(string code, int weight, decimal scale, decimal fit, string detail)
    {
        var scaled = (int)Math.Round(weight * scale, MidpointRounding.AwayFromZero);
        return new ScorePart(code, scaled, (int)Math.Round(scaled * fit, MidpointRounding.AwayFromZero), detail);
    }

    private static decimal TypeFit(ScoreInput lead, ScoreContext us, out string detail)
    {
        var rung = MarketLadder.RungOf(lead.Type, lead.Country);
        var gap = rung - us.TargetRung;
        (decimal fit, detail) = gap switch
        {
            0 => (1m, $"Es del peldaño en el que está la asociación ({rung})."),
            1 => (0.6m, $"Es del peldaño siguiente ({rung}): conviene prepararlo."),
            < 0 => (0.7m, $"Es de un peldaño ya alcanzado ({rung}): venta segura."),
            _ => (0.2m, $"Es del peldaño {rung}: todavía faltan pasos para atenderlo."),
        };
        return fit;
    }

    private static decimal VolumeFit(decimal? estimated, decimal supply, out string detail)
    {
        if (estimated is not { } kg || kg <= 0)
        {
            detail = "Volumen sin estimar.";
            return 0.5m;
        }

        if (supply <= 0)
        {
            detail = "Todavía no hay oferta semanal estimada para comparar.";
            return 0.5m;
        }

        var ratio = kg / supply;
        (decimal fit, detail) = ratio switch
        {
            < 0.05m => (0.6m, "Pide muy poco frente a la oferta: rinde poco el esfuerzo."),
            <= 1m => (1m, "La oferta semanal alcanza para atenderlo."),
            <= 2m => (0.6m, "Pide hasta el doble de la oferta semanal: atención parcial."),
            _ => (0.25m, "Pide mucho más de lo que hay por semana."),
        };
        return fit;
    }

    private static decimal SeasonFit(IReadOnlyCollection<int> theirs, IReadOnlyCollection<int> ours, out string detail)
    {
        if (theirs.Count == 0 || ours.Count == 0)
        {
            detail = theirs.Count == 0 ? "No se sabe en qué meses compra." : "No hay una temporada activa para comparar.";
            return 0.5m;
        }

        var overlap = theirs.Intersect(ours).Count();
        detail = $"Compra en {overlap} de los {ours.Count} meses de cosecha.";
        return (decimal)overlap / ours.Count;
    }

    private static decimal RequirementsFit(IReadOnlyCollection<string> required, IReadOnlyCollection<string> met, out string detail)
    {
        if (required.Count == 0)
        {
            detail = "No pide requisitos especiales.";
            return 1m;
        }

        var ok = required.Count(met.Contains);
        detail = $"Cumplimos {ok} de {required.Count} requisitos.";
        return (decimal)ok / required.Count;
    }

    private static decimal ChannelFit(IReadOnlyCollection<ContactBasis> bases, bool reachable, out string detail)
    {
        if (bases.Any(b => b is ContactBasis.Consent or ContactBasis.Requested or ContactBasis.Customer))
        {
            detail = "Hay un canal con consentimiento o pedido por el interesado.";
            return 1m;
        }

        if (bases.Contains(ContactBasis.LegitimateInterest))
        {
            detail = "Hay un canal con interés legítimo documentado.";
            return 0.8m;
        }

        detail = reachable ? "Hay contacto, pero sin base legal registrada." : "Sin contacto todavía.";
        return reachable ? 0.3m : 0m;
    }

    private static decimal InterestFit(LeadStage stage, bool inbound, out string detail)
    {
        if (inbound)
        {
            detail = "Nos escribió por el kit comercial.";
            return 1m;
        }

        (decimal fit, detail) = stage switch
        {
            LeadStage.Replied or LeadStage.Sample or LeadStage.Quoted or LeadStage.Negotiation or LeadStage.Client => (1m, "Ya respondió."),
            LeadStage.Contacted => (0.2m, "Contactado, sin respuesta aún."),
            _ => (0m, "Sin señales todavía."),
        };
        return fit;
    }
}

/// <summary>Modelo de costo por kilo (requisitos §9.1). Montos en colones por kilo; porcentajes de 0 a 100.</summary>
internal sealed record CostModel(
    decimal? ProducerPricePerKg = null,
    decimal? PackagingPerKg = null,
    decimal? FreightPerKg = null,
    decimal? ColdPerKg = null,
    decimal? OtherPerKg = null,
    decimal? ShrinkPct = null,
    decimal? ManagementPct = null,
    decimal? ClaimsFundPct = null,
    decimal? MarginPct = null,
    decimal? ExchangeRate = null);

internal sealed record CostResult(decimal BasePerKg, decimal WithShrinkPerKg, decimal MinPricePerKg);

internal static class Costing
{
    /// <summary>
    /// Base = productor + empaque + flete + frío + otros. Con merma = base / (1 − merma). Precio mínimo = con merma /
    /// (1 − (gestión + fondo de reclamos + margen)). Sin datos completos devuelve <c>null</c>: nunca se asume un valor.
    /// </summary>
    public static CostResult? Compute(CostModel model)
    {
        if (model.ProducerPricePerKg is not { } producer || model.ShrinkPct is not { } shrink || model.MarginPct is not { } margin)
        {
            return null;
        }

        var basePerKg = producer + (model.PackagingPerKg ?? 0) + (model.FreightPerKg ?? 0) + (model.ColdPerKg ?? 0) + (model.OtherPerKg ?? 0);
        var keep = 1 - (shrink / 100m);
        var share = 1 - ((model.ManagementPct ?? 0) + (model.ClaimsFundPct ?? 0) + margin) / 100m;
        if (keep <= 0 || share <= 0)
        {
            return null;
        }

        var withShrink = Math.Round(basePerKg / keep, 2, MidpointRounding.AwayFromZero);
        return new CostResult(Math.Round(basePerKg, 2), withShrink, Math.Round(withShrink / share, 2, MidpointRounding.AwayFromZero));
    }
}

/// <summary>Validación y clasificación de correos y dominios para la prospección.</summary>
internal static partial class EmailCheck
{
    private static readonly HashSet<string> RoleParts =
    [
        "info", "ventas", "sales", "compras", "purchasing", "procurement", "buying", "buyer", "contacto", "contact", "hello", "hola",
        "office", "oficina", "admin", "administracion", "comercial", "export", "import", "orders", "pedidos", "gerencia", "support",
        "servicio", "service", "proveedores", "suppliers", "trade", "marketing",
    ];

    private static readonly HashSet<string> FreeDomains =
    [
        "gmail.com", "googlemail.com", "hotmail.com", "hotmail.es", "outlook.com", "outlook.es", "live.com", "msn.com", "yahoo.com",
        "yahoo.es", "ymail.com", "icloud.com", "me.com", "aol.com", "proton.me", "protonmail.com", "gmx.com", "mail.com", "yandex.com",
        "zoho.com", "racsa.co.cr",
    ];

    public static string? Normalize(string? email)
    {
        var value = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value) || value.Length > 254 || !ShapeRegex().IsMatch(value))
        {
            return null;
        }

        return MailAddress.TryCreate(value, out var parsed) && parsed.Address == value ? value : null;
    }

    public static string DomainOf(string email) => email[(email.IndexOf('@') + 1)..];

    public static bool IsRole(string email) => RoleParts.Contains(email[..email.IndexOf('@')].Split('.', '-', '_', '+')[0]);

    public static bool IsFreeDomain(string domain) => FreeDomains.Contains(domain);

    /// <summary>Dominio de un sitio web: sin esquema, «www.», puerto ni ruta. <c>null</c> si no parece un dominio.</summary>
    public static string? DomainFromWebsite(string? website)
    {
        var text = website?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var host = uri.Host.StartsWith("www.", StringComparison.Ordinal) ? uri.Host[4..] : uri.Host;
        return host.Contains('.', StringComparison.Ordinal) ? host : null;
    }

    [GeneratedRegex("^[a-z0-9!#$%&'*+/=?^_`{|}~.-]+@[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)+$")]
    private static partial Regex ShapeRegex();
}

/// <summary>Teléfono internacional o de Costa Rica: solo dígitos, con «+» opcional (7 a 15 dígitos).</summary>
internal static class PhoneCheck
{
    public static string? Normalize(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var plus = phone.TrimStart().StartsWith('+');
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 8 && !plus)
        {
            return digits;
        }

        return digits.Length is >= 7 and <= 15 ? "+" + digits : null;
    }

    /// <summary>Los 8 dígitos de Costa Rica, si el teléfono es de allí (para convertir el contacto en comprador).</summary>
    public static string? CostaRican(string? phone) => phone switch
    {
        { Length: 8 } => phone,
        { Length: 12 } when phone.StartsWith("+506", StringComparison.Ordinal) => phone[4..],
        _ => null,
    };

    /// <summary>Número para <c>tel:</c> y <c>wa.me</c>: los de 8 dígitos se asumen de Costa Rica.</summary>
    public static string International(string phone) => phone.Length == 8 ? "506" + phone : phone.TrimStart('+');
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum GuardLevel
{
    Ok,
    Warn,
    Block,
}

internal sealed record GuardResult(GuardLevel Level, string Code, string Message);

internal sealed record SenderState(bool HasIdentity, bool OwnDomain, bool Spf, bool Dkim, bool Dmarc, decimal BouncePct, decimal ComplaintPct);

internal sealed record RecipientState(string Country, MarketChannel Channel, string? Email, bool EmailIsRole, ContactBasis Basis, bool Suppressed);

/// <summary>
/// Guardas de cumplimiento (requisitos §7.3): un bloqueo impide preparar el envío; un aviso se muestra y el pie del correo lo
/// cubre. Son reglas prudentes, no asesoría legal: lo marcado «verificar» debe confirmarse con asesoría.
/// </summary>
internal static class OutreachGuards
{
    public const decimal MaxBouncePct = 2m;
    public const decimal MaxComplaintPct = 0.3m;

    private static readonly HashSet<string> Europe =
    [
        "AT", "BE", "BG", "HR", "CY", "CZ", "DK", "EE", "FI", "FR", "DE", "GR", "HU", "IE", "IT", "LV", "LT", "LU", "MT", "NL", "PL",
        "PT", "RO", "SK", "SI", "ES", "SE", "GB", "IS", "NO", "LI", "CH",
    ];

    public static bool IsEurope(string country) => Europe.Contains(country);

    public static IReadOnlyList<GuardResult> Check(RecipientState to, SenderState from)
    {
        var list = new List<GuardResult>();
        void Add(GuardLevel level, string code, string message) => list.Add(new GuardResult(level, code, message));
        var warm = to.Basis is ContactBasis.Consent or ContactBasis.Requested or ContactBasis.Customer;

        if (to.Suppressed)
        {
            Add(GuardLevel.Block, "suppressed", "Está en la lista de supresión (baja, rebote, queja u olvido). No se le vuelve a escribir.");
            return list;
        }

        switch (to.Channel)
        {
            case MarketChannel.WhatsApp:
                Add(warm ? GuardLevel.Ok : GuardLevel.Block, "whatsapp",
                    warm ? "WhatsApp permitido: hay consentimiento o el contacto ya escribió." : "WhatsApp en frío no está permitido: exige consentimiento previo. Nunca use la línea de los productores.");
                return list;
            case MarketChannel.Phone:
                Add(GuardLevel.Ok, "call", "Llamada asistida: use el guion y registre el resultado.");
                return list;
            case MarketChannel.LinkedIn:
                Add(GuardLevel.Ok, "linkedin", "Tarea manual con texto sugerido; no se automatiza (lo prohíben sus términos).");
                return list;
        }

        if (to.Email is null)
        {
            Add(GuardLevel.Block, "no_email", "El contacto no tiene correo.");
            return list;
        }

        if (!from.HasIdentity)
        {
            Add(GuardLevel.Block, "identity", "Complete el remitente: nombre real, correo y dirección física (van en el pie).");
        }

        if (!from.OwnDomain)
        {
            Add(GuardLevel.Block, "own_domain", "El remitente debe usar un dominio propio, no un correo gratuito.");
        }

        if (!(from.Spf && from.Dkim && from.Dmarc))
        {
            Add(GuardLevel.Block, "auth", "Dominio sin autenticar: active y verifique SPF, DKIM y DMARC antes de enviar.");
        }

        if (from.BouncePct > MaxBouncePct)
        {
            Add(GuardLevel.Block, "bounces", $"Pausa automática: rebotes de {from.BouncePct.ToString("0.#", CultureInfo.InvariantCulture)} % (máximo 2 %). Depure la lista y reanude.");
        }

        if (from.ComplaintPct > MaxComplaintPct)
        {
            Add(GuardLevel.Block, "complaints", $"Pausa automática: quejas de {from.ComplaintPct.ToString("0.##", CultureInfo.InvariantCulture)} % (máximo 0,3 %). Revise el mensaje y a quién se envía.");
        }

        if (IsEurope(to.Country))
        {
            if (!to.EmailIsRole)
            {
                Add(GuardLevel.Block, "eu_personal", "UE y Reino Unido: solo correos de rol profesional (compras@, ventas@). Descarte este correo personal.");
            }
            else if (to.Basis == ContactBasis.None)
            {
                Add(GuardLevel.Block, "eu_basis", "UE y Reino Unido: documente el interés legítimo antes de escribir.");
            }
            else
            {
                Add(GuardLevel.Warn, "eu_footer", "UE y Reino Unido: el pie incluye por qué se le contacta (interés legítimo).");
            }
        }
        else if (to.Country == "CA")
        {
            if (!warm)
            {
                Add(GuardLevel.Block, "ca_consent", "Canadá (CASL): requiere consentimiento expreso o tácito. Regístrelo antes de escribir (verificar).");
            }
        }
        else if (to.Basis == ContactBasis.None)
        {
            Add(GuardLevel.Block, "basis", "Registre la base legal del correo (por ejemplo, interés legítimo en un correo de rol publicado).");
        }

        if (to.Country == "US")
        {
            Add(GuardLevel.Warn, "us_footer", "EE. UU. (CAN-SPAM): asunto fiel, dirección física y baja efectiva; ya van en el pie.");
        }

        if (to.Country == MarketLadder.Home)
        {
            Add(GuardLevel.Warn, "cr_data", "Costa Rica: respete la ley de protección de datos personales (verificar con asesoría).");
        }

        if (!to.EmailIsRole && !IsEurope(to.Country))
        {
            Add(GuardLevel.Warn, "personal", "Correo personal: prefiera uno de rol profesional.");
        }

        if (list.Count == 0 || list.All(g => g.Level != GuardLevel.Block))
        {
            list.Insert(0, new GuardResult(GuardLevel.Ok, "ready", "Listo para preparar el envío (usted lo revisa y lo envía)."));
        }

        return list;
    }
}

/// <summary>Calendario de una secuencia: días hábiles y ritmo de calentamiento del buzón (requisitos §7.2).</summary>
internal static class SequencePlan
{
    private static readonly int[] Ramp = [10, 20, 30, 40];

    /// <summary>El día del paso; si cae en fin de semana pasa al lunes.</summary>
    public static DateOnly DueOn(DateOnly startedOn, int dayOffset)
    {
        var day = startedOn.AddDays(dayOffset);
        return day.DayOfWeek switch
        {
            DayOfWeek.Saturday => day.AddDays(2),
            DayOfWeek.Sunday => day.AddDays(1),
            _ => day,
        };
    }

    /// <summary>Envíos por día según los días hábiles desde que empezó el calentamiento: 10, 20, 30 y luego 40.</summary>
    public static int DailyCap(DateOnly? warmupStartedOn, DateOnly today)
    {
        if (warmupStartedOn is not { } start || today < start)
        {
            return Ramp[0];
        }

        var businessDays = 0;
        for (var day = start; day < today; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                businessDays++;
            }
        }

        return Ramp[Math.Min(businessDays, Ramp.Length - 1)];
    }

    public static bool IsBusinessDay(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}
