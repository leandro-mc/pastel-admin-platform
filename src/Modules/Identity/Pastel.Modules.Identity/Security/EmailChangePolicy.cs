using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Security;

/// <summary>Por qué una cuenta no puede cambiar su correo desde «Mi cuenta» (códigos estables que lee la interfaz).</summary>
internal static class EmailChangeBlock
{
    /// <summary>No hay proveedor de correo o dirección pública: sin verificar la dirección nueva no se cambia nada.</summary>
    public const string MailUnavailable = "mail_unavailable";

    /// <summary>La cuenta ingresa solo con Google: su correo es el de Google y no hay contraseña con la que reautenticar.</summary>
    public const string ManagedByGoogle = "google";

    /// <summary>Cuenta del propietario o de arranque: su correo es el de la configuración del servidor (acceso de emergencia).</summary>
    public const string Reserved = "reserved";
}

/// <summary>
/// Quién puede cambiar su correo. El correo es el identificador de ingreso y el destino de la recuperación de contraseña, así que solo
/// se cambia con la dirección nueva verificada por enlace; sin infraestructura de correo la función no existe.
/// </summary>
internal sealed class EmailChangePolicy(
    IOptions<AuthOptions> auth, IOptions<EmailOptions> email, IOptions<PublicBaseUrlOptions> publicBase, IConfiguration configuration)
{
    public bool MailAvailable => auth.Value.Local.Enabled && email.Value.Enabled && publicBase.Value.BaseUri is not null;

    /// <summary>Nulo si la cuenta puede cambiar su correo; si no, el motivo (<see cref="EmailChangeBlock"/>).</summary>
    public string? BlockedReason(AppUser user, bool isOwner)
    {
        if (!MailAvailable)
        {
            return EmailChangeBlock.MailUnavailable;
        }

        if (user.PasswordHash is null)
        {
            return EmailChangeBlock.ManagedByGoogle;
        }

        // BootstrapAdminTask identifica a la cuenta de arranque por este correo en cada inicio: si cambiara, crearía otra.
        var bootstrap = configuration["Bootstrap:AdminEmail"]?.Trim();
        return isOwner || (!string.IsNullOrEmpty(bootstrap) && string.Equals(bootstrap, user.Email, StringComparison.OrdinalIgnoreCase))
            ? EmailChangeBlock.Reserved
            : null;
    }
}
