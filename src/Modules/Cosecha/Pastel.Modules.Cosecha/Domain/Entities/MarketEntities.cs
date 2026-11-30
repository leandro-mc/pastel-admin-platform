using System.Text.Json.Serialization;

namespace Pastel.Modules.Cosecha.Domain;

/// <summary>Tipo de comprador potencial. Define en qué peldaño de la escalera de mercados encaja (ver <c>Rules/LeadScore</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum LeadType
{
    Fair,
    Fruteria,
    Restaurant,
    Processor,
    Wholesaler,
    Supermarket,
    Importer,
    ExportPartner,
    Other,
}

/// <summary>Etapa del prospecto. «Perdido» y «No contactar» son finales; «Cliente» lo vincula a un comprador.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum LeadStage
{
    New,
    Researched,
    Contacted,
    Replied,
    Sample,
    Quoted,
    Negotiation,
    Client,
    Lost,
    DoNotContact,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum PaymentRisk
{
    Low,
    Medium,
    High,
}

/// <summary>Base legal registrada para usar un canal con un contacto. «Ninguna» bloquea los envíos en frío.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum ContactBasis
{
    None,
    LegitimateInterest,
    Consent,
    Requested,
    Customer,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum MarketChannel
{
    Email,
    Phone,
    WhatsApp,
    LinkedIn,
    Visit,
    Other,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum ActivityKind
{
    Note,
    Call,
    Email,
    WhatsApp,
    Meeting,
    StageChange,
    Sample,
    Quote,
    Inbound,
    Import,
    Consent,
    Outreach,
    Forgotten,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum SuppressionReason
{
    Unsubscribed,
    Bounced,
    Complaint,
    DoNotContact,
    Forgotten,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum EnrollmentStatus
{
    Active,
    Completed,
    Stopped,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum MessageOutcome
{
    Sent,
    Skipped,
    Bounced,
    Replied,
    Unsubscribed,
    Complaint,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum SampleStatus
{
    Requested,
    Sent,
    Received,
    Feedback,
    Cancelled,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum QuoteStatus
{
    Draft,
    Sent,
    Accepted,
    Rejected,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum Incoterm
{
    EXW,
    FCA,
    FOB,
    CIP,
}

/// <summary>Comprador potencial (prospecto). Al cerrar la primera venta queda vinculado a un <see cref="Buyer"/>.</summary>
internal sealed class Lead : IAudited
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Organization { get; set; }
    public required string NormalizedName { get; set; }
    public string? Domain { get; set; }
    public LeadType Type { get; set; }
    public required string Country { get; set; }
    public string? City { get; set; }
    public string? Website { get; set; }
    public required string Language { get; set; }
    public string? Source { get; set; }
    public decimal? EstimatedKgPerWeek { get; set; }
    public int[] SeasonMonths { get; set; } = [];
    public string[] RequirementCodes { get; set; } = [];
    public string? RequirementsNote { get; set; }
    public LeadStage Stage { get; set; }
    public string? LostReason { get; set; }
    public PaymentRisk? PaymentRisk { get; set; }
    public string? NextAction { get; set; }
    public DateOnly? NextActionOn { get; set; }
    public string? Owner { get; set; }
    public string? Notes { get; set; }
    public bool IsInbound { get; set; }
    public Guid? BuyerId { get; set; }
    public Guid? FairEventId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

/// <summary>Persona de contacto de un prospecto, con la base legal de cada canal y de dónde salió el dato.</summary>
internal sealed class LeadContact
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid LeadId { get; set; }
    public required string Name { get; set; }
    public string? RoleTitle { get; set; }
    public string? Email { get; set; }
    public bool EmailIsRole { get; set; }
    public string? Phone { get; set; }
    public ContactBasis EmailBasis { get; set; }
    public ContactBasis PhoneBasis { get; set; }
    public ContactBasis WhatsAppBasis { get; set; }
    public string? BasisSource { get; set; }
    public DateTimeOffset? BasisRecordedAt { get; set; }
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }

    /// <summary>Permite darse de baja desde el enlace del pie del correo (solo eso). Aleatorio, sin relación con el correo.</summary>
    public required string UnsubscribeToken { get; set; }
}

/// <summary>Historial de un prospecto (solo se agrega): llamadas, correos, cambios de etapa, consentimientos, notas.</summary>
internal sealed class LeadActivity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid LeadId { get; set; }
    public ActivityKind Kind { get; set; }
    public MarketChannel? Channel { get; set; }
    public string? Outcome { get; set; }
    public string? Text { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public string? CreatedByName { get; set; }
}

/// <summary>Lista de supresión global: correos o dominios a los que no se escribe nunca más (baja, rebote, queja, olvido).</summary>
internal sealed class Suppression
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Value { get; set; }
    public SuppressionReason Reason { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
}

/// <summary>Secuencia de contacto editable. Sus pasos se guardan como JSON (<c>steps</c>).</summary>
internal sealed class OutreachSequence : IAudited
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public required string Language { get; set; }
    public required string StepsJson { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

/// <summary>Un contacto dentro de una secuencia: en qué paso va y cuándo le toca el siguiente.</summary>
internal sealed class OutreachEnrollment : IAudited
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid SequenceId { get; set; }
    public Guid LeadId { get; set; }
    public Guid ContactId { get; set; }
    public EnrollmentStatus Status { get; set; }
    public string? StopReason { get; set; }
    public DateOnly StartedOn { get; set; }
    public int NextStep { get; set; }
    public DateOnly? NextDueOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

/// <summary>Registro de cada paso enviado o cerrado de una secuencia. Sin el contenido del mensaje.</summary>
internal sealed class OutreachMessage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid EnrollmentId { get; set; }
    public int Step { get; set; }
    public MarketChannel Channel { get; set; }
    public MessageOutcome Outcome { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid? By { get; set; }
}

internal sealed class Sample : IAudited
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid LeadId { get; set; }
    public decimal Kg { get; set; }
    public string? Courier { get; set; }
    public string? Tracking { get; set; }
    public decimal? CostCrc { get; set; }
    public SampleStatus Status { get; set; }
    public DateOnly RequestedOn { get; set; }
    public DateOnly? SentOn { get; set; }
    public DateOnly? ReceivedOn { get; set; }
    public DateOnly? FeedbackOn { get; set; }
    public string? Feedback { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

/// <summary>Cotización por Incoterm. El precio mínimo se fija al crearla con el modelo de costos vigente.</summary>
internal sealed class Quote : IAudited
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public int Number { get; set; }
    public Guid LeadId { get; set; }
    public required string Language { get; set; }
    public Incoterm Incoterm { get; set; }
    public required string Currency { get; set; }
    public decimal? ExchangeRate { get; set; }
    public decimal LogisticsPerKgCrc { get; set; }
    public decimal? MinPricePerKgCrc { get; set; }
    public DateOnly ValidUntil { get; set; }
    public string? PaymentTerms { get; set; }
    public string? Place { get; set; }
    public QuoteStatus Status { get; set; }
    public string? Notes { get; set; }
    public Guid? OrderId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

internal sealed class QuoteLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid QuoteId { get; set; }
    public Guid? ProductId { get; set; }
    public required string Description { get; set; }
    public decimal Kg { get; set; }
    public decimal PricePerKg { get; set; }
    public int SortOrder { get; set; }
}

internal sealed class FairEvent : IAudited
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public string? City { get; set; }
    public required string Country { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public string? Url { get; set; }
    public string? Notes { get; set; }
    public required string ChecklistJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

/// <summary>Precio observado en el mercado (inteligencia de precios). Solo se agrega o se borra.</summary>
internal sealed class PriceObservation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateOnly ObservedOn { get; set; }
    public required string Channel { get; set; }
    public string? Place { get; set; }
    public required string Currency { get; set; }
    public decimal PricePerKg { get; set; }
    public string? Source { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
}

/// <summary>Configuración de Mercado por secciones (pesos, costos, remitente, kit, ruta, fuentes, guiones), cada una en JSON.</summary>
internal sealed class MarketSetting
{
    public required string Key { get; set; }
    public required string ValueJson { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint Version { get; set; }
}

/// <summary>Enlace del kit comercial público. Solo uno vigente; regenerarlo invalida el anterior.</summary>
internal sealed class KitLink
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Token { get; set; }
    public required byte[] TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
