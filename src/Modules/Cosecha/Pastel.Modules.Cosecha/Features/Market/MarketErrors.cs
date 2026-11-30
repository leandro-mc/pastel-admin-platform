using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Features.Market;

/// <summary>Errores de Mercado (<c>cosecha.lead.*</c>, <c>cosecha.outreach.*</c>, <c>cosecha.quote.*</c>, <c>cosecha.kit.*</c>…).</summary>
internal static class MarketErrors
{
    public static Error LeadDuplicate(string organization) => Error.Conflict(
        "cosecha.lead.duplicate", $"Ya existe el prospecto «{organization}» (mismo nombre o dominio).",
        new Dictionary<string, string[]> { ["organization"] = [$"Ya existe «{organization}». Búsquelo en la lista."] });

    public static readonly Error LostReasonRequired = Error.Validation(
        "cosecha.lead.lost_reason_required", "Indique por qué se perdió: sirve para aprender.",
        new Dictionary<string, string[]> { ["lostReason"] = ["Escriba el motivo."] });

    public static readonly Error ConvertFirst = Error.Conflict(
        "cosecha.lead.convert_first", "Para marcarlo como cliente regístrelo como comprador (botón «Convertir en comprador»).");

    public static readonly Error TooManyContacts = Error.Conflict("cosecha.lead.too_many_contacts", "Se admiten hasta 10 contactos por prospecto.");

    public static readonly Error SequenceInUse = Error.Conflict(
        "cosecha.outreach.sequence_in_use", "La secuencia tiene contactos activos. Desactívela en lugar de cambiar sus pasos.");

    public static readonly Error AlreadyEnrolled = Error.Conflict("cosecha.outreach.already_enrolled", "Ese contacto ya está en la secuencia.");

    public static Error Blocked(string reason) => Error.Conflict("cosecha.outreach.blocked", reason);

    public static readonly Error NotDue = Error.Conflict("cosecha.outreach.not_due", "Ese paso ya se registró o la inscripción terminó.");

    public static readonly Error SenderDomainMissing = Error.Validation(
        "cosecha.outreach.sender_invalid", "Indique primero el correo del remitente con su dominio propio.",
        new Dictionary<string, string[]> { ["email"] = ["Indique el correo del remitente."] });

    public static readonly Error DnsUnavailable = Error.Unavailable(
        "cosecha.outreach.dns_unavailable", "No se pudo consultar el DNS en este momento. Intente de nuevo en unos minutos.", 30);

    public static readonly Error SampleTransition = Error.Conflict("cosecha.sample.invalid_transition", "La muestra no puede pasar a ese estado.");

    public static readonly Error QuoteLocked = Error.Conflict(
        "cosecha.quote.locked", "La cotización ya fue aceptada o rechazada: cree una nueva para cambiar condiciones.");

    public static readonly Error QuoteExpired = Error.Conflict("cosecha.quote.expired", "La cotización venció. Actualice la validez antes de aceptarla.");

    public static readonly Error QuoteNeedsProducts = Error.Validation(
        "cosecha.quote.product_required", "Para convertirla en pedido cada línea debe tener un producto del catálogo.",
        new Dictionary<string, string[]> { ["lines"] = ["Elija el producto de cada línea."] });

    public static readonly Error NoActiveSeason = Error.Conflict(
        "cosecha.quote.no_season", "No hay una temporada activa para crear el pedido. Créela en Configuración.");

    public static readonly Error KitNotFound = Error.NotFound("cosecha.kit.not_found", "Este enlace del kit no existe o ya no está publicado.");

    public static readonly Error UnsubscribeNotFound = Error.NotFound("cosecha.unsubscribe.not_found", "Este enlace de baja no es válido.");
}
