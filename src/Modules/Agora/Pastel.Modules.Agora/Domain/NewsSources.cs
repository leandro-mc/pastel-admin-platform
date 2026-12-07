using System.Globalization;

namespace Pastel.Modules.Agora.Domain;

/// <summary>Qué clase de fuente es el enlace de una noticia importada.</summary>
internal enum NewsSourceKind
{
    /// <summary>Institución oficial de Costa Rica (Estado, universidades y las instituciones autorizadas).</summary>
    Official,

    /// <summary>Medio de prensa costarricense con trayectoria, de una lista cerrada.</summary>
    Press,
}

/// <summary>
/// Qué direcciones puede enlazar una noticia importada. La regla es del servidor (no de la IA ni del navegador): una noticia cuyo
/// enlace no cumple se rechaza al importar, diga lo que diga el prompt. Hay dos clases de fuente:
/// <list type="bullet">
/// <item><b>Oficial</b> (preferida): el dominio <b>termina</b> en un sufijo reservado (<c>.go.cr</c>: gobierno; <c>.ac.cr</c>:
/// universidades) o es uno de <see cref="OfficialHosts"/> (o un subdominio suyo).</item>
/// <item><b>Prensa</b>: el dominio es uno de <see cref="PressHosts"/>, medios costarricenses con trayectoria y responsables
/// editoriales (la lista es cerrada: ni redes sociales, ni agregadores, ni blogs).</item>
/// <item>Se pueden sumar dominios por configuración (<c>Agora:News:ExtraOfficialHosts</c> y <c>Agora:News:ExtraPressHosts</c>) sin
/// cambiar el código.</item>
/// </list>
/// En las dos: solo <c>https</c>, sin usuario ni contraseña, sin puerto distinto del 443 y con nombre de dominio (nunca una dirección
/// IP). Comparar el final del dominio, con el punto delante, evita engaños como <c>bccr.fi.cr.otro.com</c> o <c>malobccr.fi.cr</c>.
/// </summary>
internal static class NewsSources
{
    /// <summary>Sufijos que solo pueden tener instituciones del Estado (<c>.go.cr</c>) o universidades (<c>.ac.cr</c>).</summary>
    public static readonly IReadOnlyList<string> Suffixes = [".go.cr", ".ac.cr"];

    /// <summary>
    /// Instituciones oficiales que no usan esos sufijos: el regulador y el banco central, la seguridad social, el instituto de
    /// estadística, el Estado de la Nación y las instituciones autónomas del Estado.
    /// </summary>
    public static readonly IReadOnlyList<string> OfficialHosts =
    [
        "bccr.fi.cr", "sugef.fi.cr", "sugeval.fi.cr", "supen.fi.cr", "sugese.fi.cr",
        "ccss.sa.cr", "inec.cr", "estadonacion.or.cr",
        "bncr.fi.cr", "bancobcr.com", "bancopopular.fi.cr",
        "grupoice.com", "recope.com", "grupoins.com",
    ];

    /// <summary>Medios de prensa costarricenses con trayectoria, equipo editorial identificable y política de correcciones.</summary>
    public static readonly IReadOnlyList<string> PressHosts =
    [
        "nacion.com", "crhoy.com", "teletica.com", "repretel.com", "elmundo.cr", "diarioextra.com",
        "elobservador.cr", "larepublica.net", "elfinancierocr.com", "semanariouniversidad.com",
        "elpais.cr", "delfino.cr", "ncrnoticias.com",
    ];

    /// <summary>
    /// Clasifica la dirección. Devuelve <c>false</c> si no es de una fuente permitida; si lo es, <paramref name="host"/> es el dominio
    /// normalizado (sin <c>www.</c>, para mostrarlo). Lo oficial tiene prioridad sobre la prensa.
    /// </summary>
    public static bool TryClassify(
        string? url, IEnumerable<string>? extraOfficial, IEnumerable<string>? extraPress, out NewsSourceKind kind, out string host)
    {
        kind = NewsSourceKind.Official;
        host = string.Empty;
        if (!TryReadHost(url, out var name))
        {
            return false;
        }

        if (Suffixes.Any(suffix => name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            || OfficialHosts.Concat(extraOfficial ?? []).Any(root => IsSameOrSubdomain(name, root)))
        {
            kind = NewsSourceKind.Official;
        }
        else if (PressHosts.Concat(extraPress ?? []).Any(root => IsSameOrSubdomain(name, root)))
        {
            kind = NewsSourceKind.Press;
        }
        else
        {
            return false;
        }

        host = name.StartsWith("www.", StringComparison.Ordinal) ? name[4..] : name;
        return true;
    }

    /// <summary>¿Es la dirección de una fuente oficial? (la prensa no cuenta). <paramref name="host"/> queda vacío si no lo es.</summary>
    public static bool IsOfficial(string? url, IEnumerable<string>? extraHosts, out string host)
    {
        if (TryClassify(url, extraHosts, null, out var kind, out host) && kind == NewsSourceKind.Official)
        {
            return true;
        }

        host = string.Empty;
        return false;
    }

    private static bool TryReadHost(string? url, out string name)
    {
        name = string.Empty;
        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.IsDefaultPort
            || uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        name = uri.IdnHost.TrimEnd('.').ToLower(CultureInfo.InvariantCulture);
        return name.Length > 0 && name.Contains('.', StringComparison.Ordinal);
    }

    /// <summary>Los dominios oficiales aceptados, para mostrarlos en el prompt (los sufijos con un comodín).</summary>
    public static IReadOnlyList<string> Listing(IEnumerable<string>? extraHosts) =>
        Suffixes.Select(suffix => "*" + suffix)
            .Concat(OfficialHosts)
            .Concat((extraHosts ?? []).Select(NormalizeRoot).Where(root => root.Length > 0))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Los medios de prensa aceptados, para mostrarlos en el prompt.</summary>
    public static IReadOnlyList<string> PressListing(IEnumerable<string>? extraHosts) =>
        PressHosts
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
