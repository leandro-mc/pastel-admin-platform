namespace Pastel.Modules.Agora.Domain;

/// <summary>Proveedores de video admitidos: los que se incrustan sin cargar su script y avisan para sonar de uno en uno.</summary>
internal enum VideoProvider
{
    YouTube,
    Vimeo,
    TikTok,
}

/// <summary>
/// Valida la dirección del video de una pieza y deja solo el proveedor y su identificador; nunca se guarda ni se incrusta una URL
/// recibida (la arma el cliente sobre un origen fijo). Otro sitio, otro esquema o un identificador manipulado se rechaza.
/// </summary>
internal static class VideoLink
{
    private static readonly HashSet<string> VimeoHosts = new(StringComparer.OrdinalIgnoreCase) { "vimeo.com", "www.vimeo.com", "player.vimeo.com" };

    private static readonly HashSet<string> TikTokHosts = new(StringComparer.OrdinalIgnoreCase) { "tiktok.com", "www.tiktok.com", "m.tiktok.com" };

    public static bool TryParse(string? input, out VideoProvider provider, out string id)
    {
        if (YouTubeVideoId.TryNormalize(input, out id))
        {
            provider = VideoProvider.YouTube;
            return true;
        }

        provider = default;
        id = string.Empty;
        if (!Uri.TryCreate(input?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.IsDefaultPort)
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (VimeoHosts.Contains(uri.Host))
        {
            // vimeo.com/123 o player.vimeo.com/video/123. Los videos «no listados» (con clave en la ruta) no se admiten.
            var candidate = uri.Host.Equals("player.vimeo.com", StringComparison.OrdinalIgnoreCase)
                ? segments is ["video", var embedded] ? embedded : null
                : segments is [var direct] ? direct : null;
            if (IsDigits(candidate, 5, 12))
            {
                (provider, id) = (VideoProvider.Vimeo, candidate!);
                return true;
            }
        }
        else if (TikTokHosts.Contains(uri.Host))
        {
            // tiktok.com/@cuenta/video/123 o tiktok.com/player/v1/123. Los enlaces cortos no traen el identificador.
            var candidate = segments switch
            {
                [var user, "video", var video] when user.StartsWith('@') => video,
                ["player", "v1", var video] => video,
                _ => null,
            };
            if (IsDigits(candidate, 15, 21))
            {
                (provider, id) = (VideoProvider.TikTok, candidate!);
                return true;
            }
        }

        return false;
    }

    private static bool IsDigits(string? value, int min, int max) =>
        value is not null && value.Length >= min && value.Length <= max && value.All(char.IsAsciiDigit);
}
