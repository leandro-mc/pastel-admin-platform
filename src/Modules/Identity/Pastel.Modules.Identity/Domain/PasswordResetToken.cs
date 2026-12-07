namespace Pastel.Modules.Identity.Domain;

/// <summary>
/// Enlace de recuperación de contraseña de un solo uso. El secreto original viaja solo en el correo (en el fragmento del enlace);
/// aquí se guarda únicamente su hash SHA-256.
/// </summary>
internal sealed class PasswordResetToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Se llena al usarlo o al pedir uno nuevo (que reemplaza a los anteriores): un token con fecha ya no sirve.</summary>
    public DateTimeOffset? UsedAt { get; set; }
}
