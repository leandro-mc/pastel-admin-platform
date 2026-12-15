using System.Net;

namespace Pastel.Modules.Identity.Email;

/// <summary>
/// Correos de Identity: breves, en español de Costa Rica (trato de usted), sin imágenes remotas ni rastreo. El nombre se
/// escapa antes de ir al HTML. Los textos no confirman nada que una tercera persona no deba saber.
/// </summary>
internal static class EmailTemplates
{
    public const string KindReset = "password-reset";
    public const string KindResetDone = "password-reset-done";
    public const string KindGoogleOnly = "password-reset-google";
    public const string KindEmailChangeConfirm = "email-change-confirm";
    public const string KindEmailChangeNotice = "email-change-notice";
    public const string KindEmailChangeDone = "email-change-done";

    public static EmailMessage PasswordReset(string to, string name, string link, int minutes) => Build(
        to, name, KindReset,
        "Restablezca su contraseña de Pastel",
        [$"Recibimos una solicitud para restablecer la contraseña de su cuenta de Pastel. El enlace sirve una sola vez y vence en {minutes} minutos."],
        new EmailAction("Elegir una contraseña nueva", link),
        "Si usted no lo pidió, ignore este correo: su contraseña actual sigue funcionando y nadie puede cambiarla sin este enlace.");

    public static EmailMessage PasswordResetDone(string to, string name, string loginLink) => Build(
        to, name, KindResetDone,
        "Su contraseña de Pastel cambió",
        ["La contraseña de su cuenta de Pastel se cambió hace un momento y se cerraron las sesiones abiertas."],
        new EmailAction("Ingresar a Pastel", loginLink),
        "Si no fue usted, restablezca la contraseña de nuevo desde la pantalla de ingreso y avise a quien administra la plataforma.");

    public static EmailMessage GoogleOnly(string to, string name, string loginLink) => Build(
        to, name, KindGoogleOnly,
        "Su cuenta de Pastel ingresa con Google",
        ["Alguien pidió restablecer la contraseña de esta cuenta, pero esta cuenta ingresa con Google y no tiene contraseña que restablecer."],
        new EmailAction("Ir al ingreso", loginLink),
        "Use el botón «Continuar con Google» con este mismo correo. Si usted no lo pidió, ignore este correo.");

    /// <summary>Va a la dirección <b>nueva</b>: el enlace solo sirve con la sesión de la cuenta abierta.</summary>
    public static EmailMessage EmailChangeConfirm(string to, string name, string link, int minutes) => Build(
        to, name, KindEmailChangeConfirm,
        "Confirme su correo nuevo de Pastel",
        [$"Recibimos una solicitud para usar esta dirección como el correo de su cuenta de Pastel. El enlace sirve una sola vez, vence en {minutes} minutos y debe abrirlo con la sesión de esa cuenta iniciada."],
        new EmailAction("Confirmar el correo nuevo", link),
        "Si usted no lo pidió, ignore este correo: no se cambia nada.");

    /// <summary>Va a la dirección <b>actual</b> cuando alguien pide cambiarla (la dirección nueva sale enmascarada).</summary>
    public static EmailMessage EmailChangeNotice(string to, string name, string maskedNewEmail, string accountLink) => Build(
        to, name, KindEmailChangeNotice,
        "Pidieron cambiar el correo de su cuenta de Pastel",
        [$"Se pidió cambiar el correo de su cuenta de Pastel a {maskedNewEmail}. Hasta que se confirme desde esa dirección, su correo actual no cambia."],
        new EmailAction("Revisar mi cuenta", accountLink),
        "Si no fue usted, cambie su contraseña de inmediato y avise a quien administra la plataforma.");

    /// <summary>Va a la dirección <b>anterior</b> cuando el cambio se confirmó: es la señal para detectar una cuenta tomada.</summary>
    public static EmailMessage EmailChangeDone(string to, string name, string maskedNewEmail, string loginLink) => Build(
        to, name, KindEmailChangeDone,
        "El correo de su cuenta de Pastel cambió",
        [$"El correo de su cuenta de Pastel ahora es {maskedNewEmail} y se cerraron las sesiones abiertas. Ingrese con el correo nuevo."],
        new EmailAction("Ir al ingreso", loginLink),
        "Si no fue usted, avise de inmediato a quien administra la plataforma: otra persona pudo haber tomado su cuenta.");

    private sealed record EmailAction(string Label, string Url);

    private static EmailMessage Build(string to, string name, string kind, string subject, string[] paragraphs, EmailAction action, string footer)
    {
        var greeting = string.IsNullOrWhiteSpace(name) ? "Hola," : $"Hola, {name.Trim()}.";
        var text = string.Join(
            "\n\n",
            [greeting, .. paragraphs, $"{action.Label}:\n{action.Url}", footer, "Pastel Workspace"]);

        var body = string.Concat(paragraphs.Select(p => $"<p style=\"margin:0 0 16px\">{WebUtility.HtmlEncode(p)}</p>"));
        var html = $$"""
            <!doctype html>
            <html lang="es"><body style="margin:0;padding:24px;background:#f4f6f7;font-family:Segoe UI,Arial,sans-serif;color:#1b2a30">
            <div style="max-width:480px;margin:0 auto;background:#ffffff;border:1px solid #d9e0e3;border-radius:12px;padding:28px">
            <p style="margin:0 0 16px;font-size:18px;font-weight:600">{{WebUtility.HtmlEncode(greeting)}}</p>
            {{body}}
            <p style="margin:24px 0"><a href="{{WebUtility.HtmlEncode(action.Url)}}" style="display:inline-block;background:#2b6b82;color:#ffffff;text-decoration:none;font-weight:600;padding:12px 20px;border-radius:8px">{{WebUtility.HtmlEncode(action.Label)}}</a></p>
            <p style="margin:0 0 16px;font-size:13px;color:#52646b">Si el botón no funciona, copie esta dirección en su navegador:<br><span style="word-break:break-all">{{WebUtility.HtmlEncode(action.Url)}}</span></p>
            <p style="margin:0;font-size:13px;color:#52646b">{{WebUtility.HtmlEncode(footer)}}</p>
            </div></body></html>
            """;
        return new EmailMessage(to, name, subject, text, html, kind);
    }
}
