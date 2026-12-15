namespace Pastel.Modules.Brisa.Domain;

/// <summary>
/// Zona horaria que la persona eligió en Brisa antes de que existiera la de «Mi cuenta». Ya no se escribe: solo se lee como respaldo
/// cuando «Mi cuenta» no tiene zona (<c>PersonContext.ResolveZone</c>). La tabla se retira en un despliegue posterior.
/// </summary>
internal sealed class BrisaSettings
{
    public Guid UserId { get; set; }

    public required string TimeZoneId { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
