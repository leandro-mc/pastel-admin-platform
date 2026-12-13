using System.Security.Cryptography;
using System.Text;

namespace Pastel.Agents;

/// <summary>Tokens opacos y su hash. Con 256 bits de entropía basta un SHA-256 sin sal; en la base solo queda el hash.</summary>
public static class AgentTokens
{
    public const string AccessPrefix = "pst_a_";
    public const string RefreshPrefix = "pst_r_";
    public const string CodePrefix = "pst_c_";

    // Un token mide prefijo + 43 caracteres Base64URL (32 bytes). Se descarta cualquier otra forma antes de tocar la base.
    private const int Length = 6 + 43;

    public static string NewAccess() => New(AccessPrefix);

    public static string NewRefresh() => New(RefreshPrefix);

    public static string NewCode() => New(CodePrefix);

    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    /// <summary>Identificador público de un cliente (no es secreto).</summary>
    public static string NewClientId() => "pastel_" + Base64Url(RandomNumberGenerator.GetBytes(16));

    public static bool LooksLike(string? token, string prefix) =>
        token is { } t && t.Length == Length && t.StartsWith(prefix, StringComparison.Ordinal) && t.AsSpan(prefix.Length).IndexOfAnyExcept(Base64UrlChars) < 0;

    private static readonly System.Buffers.SearchValues<char> Base64UrlChars =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    private static string New(string prefix) => prefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    internal static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>PKCE (RFC 7636): solo el método S256.</summary>
public static class Pkce
{
    /// <summary>El desafío debe ser el SHA-256 en Base64URL de un verificador de 43 a 128 caracteres del alfabeto permitido.</summary>
    public static bool IsValidChallenge(string? challenge) =>
        challenge is { Length: 43 } && challenge.All(IsUnreserved);

    public static bool IsValidVerifier(string? verifier) =>
        verifier is { Length: >= 43 and <= 128 } && verifier.All(IsUnreserved);

    public static bool Verify(string? verifier, string challenge)
    {
        if (!IsValidVerifier(verifier))
        {
            return false;
        }

        var computed = AgentTokens.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier!)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    private static bool IsUnreserved(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
}

/// <summary>Reglas de las direcciones de retorno de los clientes (RFC 8252 y OAuth 2.1).</summary>
public static class AgentRedirects
{
    public const int MaxCount = 5;
    public const int MaxLength = 500;

    // Esquemas que nunca pueden recibir un código: ejecutan contenido o no identifican una aplicación.
    private static readonly HashSet<string> ForbiddenSchemes =
        new(["javascript", "data", "file", "blob", "vbscript", "about", "ftp", "ws", "wss", "http"], StringComparer.OrdinalIgnoreCase);

    /// <summary>https; http solo en el equipo local (bucle); o el esquema propio de una aplicación de escritorio (<c>cursor://…</c>).</summary>
    public static bool IsAcceptable(string? value, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || value.Any(char.IsControl)
            || !Uri.TryCreate(value, UriKind.Absolute, out var parsed) || parsed.Fragment.Length > 0 || parsed.UserInfo.Length > 0)
        {
            return false;
        }

        var accepted = parsed.Scheme switch
        {
            "https" => parsed.Host.Length > 0,
            "http" => IsLoopback(parsed),
            _ => !ForbiddenSchemes.Contains(parsed.Scheme) && parsed.Scheme.Length >= 3,
        };
        uri = accepted ? parsed : null;
        return accepted;
    }

    public static bool IsLoopback(Uri uri) =>
        uri.Host is "localhost" or "127.0.0.1" or "[::1]" or "::1";

    /// <summary>Coincidencia exacta con alguna dirección registrada; en el bucle local el puerto es libre (RFC 8252 §7.3).</summary>
    public static bool Matches(IReadOnlyList<string> registered, string? candidate)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        foreach (var item in registered)
        {
            if (string.Equals(item, candidate, StringComparison.Ordinal))
            {
                return true;
            }

            if (Uri.TryCreate(item, UriKind.Absolute, out var a) && Uri.TryCreate(candidate, UriKind.Absolute, out var b)
                && a.Scheme == "http" && b.Scheme == "http" && IsLoopback(a) && IsLoopback(b)
                && a.Host == b.Host && a.AbsolutePath == b.AbsolutePath && a.Query == b.Query)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lo que la persona ve para saber a dónde irá la respuesta: el sitio, no la dirección completa.</summary>
    public static string DisplayHost(string redirectUri) =>
        Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri)
            ? (uri.Host.Length > 0 ? uri.Host : uri.Scheme + "://")
            : string.Empty;
}
