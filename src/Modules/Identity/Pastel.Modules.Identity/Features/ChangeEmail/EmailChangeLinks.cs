using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ChangeEmail;

/// <summary>Enlaces del correo de cambio de correo. Se arman <b>solo</b> con <c>App:PublicBaseUrl</c>, nunca con el host de la petición.</summary>
internal static class EmailChangeLinks
{
    public const string ConfirmPath = "/cuenta/correo";

    public static string Confirm(PublicBaseUrlOptions publicBase, string secret) =>
        new Uri(publicBase.BaseUri!, ConfirmPath).ToString() + "#" + secret;

    public static string Account(PublicBaseUrlOptions publicBase) => new Uri(publicBase.BaseUri!, "/cuenta").ToString();

    public static string Login(PublicBaseUrlOptions publicBase) => new Uri(publicBase.BaseUri!, "/ingresar").ToString();

    /// <summary><c>ana.perez@correo.com</c> se muestra como <c>a***@c***.com</c>: sirve para reconocer la dirección sin publicarla.</summary>
    public static string Mask(string email)
    {
        var at = email.LastIndexOf('@');
        if (at < 1 || at == email.Length - 1)
        {
            return "***";
        }

        var domain = email[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        var suffix = dot > 0 ? domain[dot..] : string.Empty;
        return $"{email[0]}***@{domain[0]}***{suffix}";
    }
}
