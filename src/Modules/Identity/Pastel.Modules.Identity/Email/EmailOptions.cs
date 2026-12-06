namespace Pastel.Modules.Identity.Email;

/// <summary>
/// Opciones del correo saliente (<c>Email:*</c>). El correo va por una API HTTPS: las plataformas gratuitas (Render) bloquean
/// los puertos SMTP. Sin proveedor, la recuperación de contraseña queda desactivada y la interfaz no la ofrece.
/// </summary>
internal sealed class EmailOptions
{
    public const string SectionName = "Email";

    public const string ProviderNone = "None";
    public const string ProviderLog = "Log";
    public const string ProviderBrevo = "Brevo";

    /// <summary>
    /// <c>None</c>, <c>Log</c> (solo desarrollo: escribe el correo en el registro, con el enlace) o <c>Brevo</c>.
    /// Vacío significa <c>Log</c> fuera de Production y <c>None</c> en Production.
    /// </summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Dirección remitente. En Brevo debe ser un remitente verificado en la cuenta.</summary>
    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "Pastel";

    public BrevoOptions Brevo { get; set; } = new();

    public bool Enabled => Provider.Length > 0 && !IsProvider(ProviderNone);

    public bool IsProvider(string name) => string.Equals(Provider, name, StringComparison.OrdinalIgnoreCase);
}

internal sealed class BrevoOptions
{
    /// <summary>Clave de API (secreto: solo por variable de entorno; nunca en el repositorio ni en registros).</summary>
    public string ApiKey { get; set; } = string.Empty;
}
