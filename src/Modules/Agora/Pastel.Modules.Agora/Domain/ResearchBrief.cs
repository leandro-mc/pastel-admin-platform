namespace Pastel.Modules.Agora.Domain;

/// <summary>Los dos usos de las instrucciones guardadas: investigaciones completas y noticias de actualidad.</summary>
internal static class BriefKinds
{
    public const string Research = "research";
    public const string News = "news";

    public static bool IsValid(string? kind) => kind is Research or News;
}

/// <summary>
/// Instrucciones guardadas para la IA (de investigación o de noticias, según <see cref="Kind"/>): lo que la persona completa antes de enviar el prompt (qué investigar, cuántas
/// piezas, fechas y titulares ya entregados). Las comparten todas las cuentas con <c>agora.content.import</c>; no son datos personales.
/// </summary>
internal sealed class ResearchBrief
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Name { get; set; }

    /// <summary><see cref="BriefKinds"/>. Los nombres son únicos dentro de cada tipo.</summary>
    public string Kind { get; set; } = BriefKinds.Research;

    /// <summary>Tema(s) o serie(s) a investigar en la sesión, tal como la persona los escribe.</summary>
    public required string Topics { get; set; }

    public int Count { get; set; } = 5;

    /// <summary>Rango de fechas de publicación a asignar; sin valor, la IA no asigna fechas.</summary>
    public string? DateRange { get; set; }

    /// <summary>Titulares ya entregados o publicados, para que la IA no los repita.</summary>
    public string? Delivered { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
