using System.Globalization;

namespace Pastel.Modules.Agora.Domain;

/// <summary>
/// Qué direcciones cuentan como <b>fuente oficial de Costa Rica</b> para las noticias que se importan. La regla es del servidor (no de
/// la IA ni del navegador): una noticia cuyo enlace no cumple se rechaza al importar, diga lo que diga el prompt.
/// <list type="bullet">
/// <item>Solo <c>https</c>, sin usuario ni contraseña, sin puerto distinto del 443 y con nombre de dominio (nunca una dirección IP).</item>
/// <item>El dominio debe <b>terminar</b> en un sufijo reservado (<c>.go.cr</c>: gobierno; <c>.ac.cr</c>: universidades) o ser uno de
/// <see cref="OfficialHosts"/> (o un subdominio suyo). Comparar el final, con el punto delante, evita engaños como
/// <c>bccr.fi.cr.otro.com</c> o <c>malobccr.fi.cr</c>.</item>
/// <item>Se pueden sumar dominios por configuración (<c>Agora:News:ExtraOfficialHosts</c>) sin cambiar el código.</item>
/// </list>
/// La prensa y los medios privados no entran: la actualidad enlazada importada es lo que publican las instituciones.
/// </summary>
internal static class OfficialSources
{
    /// <summary>Sufijos que solo pueden tener instituciones del Estado (<c>.go.cr</c>) o universidades (<c>.ac.cr</c>).</summary>
    public static readonly IReadOnlyList<string> Suffixes = [".go.cr", ".ac.cr"];

    /// <summary>
    /// Instituciones oficiales que no usan esos sufijos: el regulador y el banco central, la seguridad social, el instituto de
    /// estadística y las instituciones autónomas del Estado.
    /// </summary>
    public static readonly IReadOnlyList<string> OfficialHosts =
    [
        "bccr.fi.cr", "sugef.fi.cr", "sugeval.fi.cr", "supen.fi.cr", "sugese.fi.cr",
        "ccss.sa.cr", "inec.cr",
        "bncr.fi.cr", "bancobcr.com", "bancopopular.fi.cr",
        "grupoice.com", "recope.com", "grupoins.com",
    ];

    /// <summary>¿Es la dirección de una fuente oficial? <paramref name="host"/> es el dominio normalizado (para mostrarlo).</summary>
    public static bool IsOfficial(string? url, IEnumerable<string>? extraHosts, out string host)
    {
        host = string.Empty;
        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.IsDefaultPort
            || uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        var name = uri.IdnHost.TrimEnd('.').ToLower(CultureInfo.InvariantCulture);
        if (name.Length == 0 || !name.Contains('.', StringComparison.Ordinal))
        {
            return false;
        }

        var official = Suffixes.Any(suffix => name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            || OfficialHosts.Concat(extraHosts ?? []).Any(root => IsSameOrSubdomain(name, root));
        if (official)
        {
            host = name.StartsWith("www.", StringComparison.Ordinal) ? name[4..] : name;
        }

        return official;
    }

    /// <summary>Todos los dominios aceptados, para mostrarlos en el prompt (los sufijos con un comodín).</summary>
    public static IReadOnlyList<string> Listing(IEnumerable<string>? extraHosts) =>
        Suffixes.Select(suffix => "*" + suffix)
            .Concat(OfficialHosts)
            .Concat((extraHosts ?? []).Select(NormalizeRoot).Where(root => root.Length > 0))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static bool IsSameOrSubdomain(string name, string root)
    {
        var normalized = NormalizeRoot(root);
        return normalized.Length > 0 && (name == normalized || name.EndsWith("." + normalized, StringComparison.Ordinal));
    }

    private static string NormalizeRoot(string root) => (root ?? string.Empty).Trim().Trim('.').ToLower(CultureInfo.InvariantCulture);

    /// <summary>
    /// La dirección que se guarda: sin el fragmento (<c>#…</c>) ni parámetros de seguimiento (<c>utm_*</c>, <c>fbclid</c>, <c>gclid</c>), con
    /// el dominio en minúsculas y lo demás tal cual (un sitio puede exigir su <c>www.</c> o su barra final). Si no se puede leer, el
    /// texto recortado.
    /// </summary>
    public static string Clean(string? url) => Rebuild(url, dropWww: false, trimSlash: false);

    /// <summary>
    /// La clave para reconocer la misma noticia escrita de dos maneras: como <see cref="Clean"/>, pero sin <c>www.</c> ni barra final.
    /// Nunca se guarda ni se muestra.
    /// </summary>
    public static string Key(string? url) => Rebuild(url, dropWww: true, trimSlash: true);

    private static string Rebuild(string? url, bool dropWww, bool trimSlash)
    {
        var text = (url ?? string.Empty).Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return text;
        }

        var kept = uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(pair =>
            {
                var key = pair.Split('=')[0].ToLower(CultureInfo.InvariantCulture);
                return !key.StartsWith("utm_", StringComparison.Ordinal) && key is not ("fbclid" or "gclid" or "mc_cid" or "mc_eid");
            });
        var query = string.Join('&', kept);
        var hostName = uri.IdnHost.ToLower(CultureInfo.InvariantCulture);
        if (dropWww && hostName.StartsWith("www.", StringComparison.Ordinal))
        {
            hostName = hostName[4..];
        }

        var path = uri.AbsolutePath;
        if (trimSlash && path.Length > 1)
        {
            path = path.TrimEnd('/');
        }
        else if (trimSlash)
        {
            path = string.Empty;
        }

        var port = uri.IsDefaultPort ? string.Empty : ":" + uri.Port;
        return $"{uri.Scheme}://{hostName}{port}{path}{(query.Length > 0 ? "?" + query : string.Empty)}";
    }
}
