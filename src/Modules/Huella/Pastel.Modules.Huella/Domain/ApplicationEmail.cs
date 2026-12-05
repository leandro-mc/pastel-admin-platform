namespace Pastel.Modules.Huella.Domain;

/// <summary>
/// Correo de postulación para una oferta (el CV siempre va adjunto). Se redacta con IA desde el banco en crudo y la oferta (mismo
/// guardián de verdad que el CV y la carta) y se edita aquí. <c>ContentJson</c> es un <c>EmailDoc</c>. Uno por idioma.
/// </summary>
internal sealed class ApplicationEmail : IProfileOwned
{
    public Guid Id { get; set; }

    public Guid ProfileId { get; set; }

    /// <summary>Oferta para la que se escribió; se suelta (<c>null</c>) si la oferta se elimina.</summary>
    public Guid? JobOfferId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Language { get; set; } = string.Empty;

    /// <summary><c>formal</c> o <c>cercano</c>.</summary>
    public string Tone { get; set; } = string.Empty;

    public string ContentJson { get; set; } = string.Empty;

    /// <summary><c>ai</c> (redactado por IA) o <c>manual</c> (editado después por la persona).</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>Une los dos idiomas (es y en) que se redactaron juntos; <c>null</c> = sin pareja.</summary>
    public Guid? PairId { get; set; }

    /// <summary>Secciones que cambiaron en la otra correo y todavía no se reflejan aquí (<c>PairChange</c>); <c>null</c> = al día.</summary>
    public string? PairPendingJson { get; set; }

    /// <summary>Cuándo se envió; <c>null</c> = sin enviar.</summary>
    public DateTimeOffset? SentAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Versión de fila de PostgreSQL (<c>xmin</c>) para la concurrencia optimista.</summary>
    public uint Version { get; set; }
}
