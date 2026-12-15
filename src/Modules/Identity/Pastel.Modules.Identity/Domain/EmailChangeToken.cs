namespace Pastel.Modules.Identity.Domain;

/// <summary>
/// Enlace de confirmación para cambiar el correo de una cuenta. Se envía a la dirección <b>nueva</b>; el secreto original solo viaja
/// en ese correo (en el fragmento del enlace) y aquí se guarda únicamente su hash SHA-256. El correo de la cuenta no cambia hasta
/// que la persona, con sesión abierta, lo confirma.
/// </summary>
internal sealed class EmailChangeToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public required string NewEmail { get; set; }
    public required string NewNormalizedEmail { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Se llena al usarlo o al pedir otro cambio (que reemplaza a los anteriores): un token con fecha ya no sirve.</summary>
    public DateTimeOffset? UsedAt { get; set; }
}
