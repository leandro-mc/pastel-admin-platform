using System.Globalization;
using System.Text.RegularExpressions;

namespace Pastel.Modules.Agora.Domain;

/// <summary>
/// Fecha y hora de publicación que trae una investigación importada. Formato exacto: <c>AAAA-MM-DDThh:mm:ss</c> (los segundos son
/// opcionales) seguido de <c>Z</c> o de un desfase <c>±hh:mm</c>; sin desfase se toma la hora de Costa Rica (UTC−6, sin horario de verano).
/// Una fecha ausente, mal escrita, futura o anterior al año 2000 no es un error: se descarta (<c>null</c>) y la pieza tomará la hora
/// en que se publique, como si recién saliera. Esa hora queda en <c>Article.PublishedAt</c> del borrador, y publicar la respeta (<c>??=</c>).
/// </summary>
internal static partial class ImportPublishDate
{
    public const string ExpectedFormat = "AAAA-MM-DDThh:mm:ss-06:00";

    private static readonly TimeSpan CostaRica = TimeSpan.FromHours(-6);
    private static readonly DateTimeOffset Earliest = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] OffsetFormats = ["yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mmzzz"];
    private static readonly string[] LocalFormats = ["yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm"];

    /// <summary>Devuelve la fecha en UTC, o <c>null</c> con <paramref name="note"/> explicando por qué se descartó (sin nota si no se indicó ninguna).</summary>
    public static DateTimeOffset? Parse(string? raw, DateTimeOffset now, out string? note)
    {
        note = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = raw.Trim();
        var shape = Shape().Match(text);
        DateTimeOffset value = default;
        var parsed = false;
        if (shape.Success)
        {
            var zone = shape.Groups["zone"];
            if (zone.Success)
            {
                var withOffset = zone.Value == "Z" ? string.Concat(text.AsSpan(0, zone.Index), "+00:00") : text;
                parsed = DateTimeOffset.TryParseExact(withOffset, OffsetFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
            }
            else if (DateTime.TryParseExact(text, LocalFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            {
                value = new DateTimeOffset(local, CostaRica);
                parsed = true;
            }
        }

        if (!parsed)
        {
            note = $"La fecha de publicación «{Shorten(text)}» no tiene el formato {ExpectedFormat}; se usará la hora en que se publique.";
            return null;
        }

        value = value.ToUniversalTime();
        if (value > now)
        {
            note = "La fecha de publicación es posterior a la hora actual; se usará la hora en que se publique.";
            return null;
        }

        if (value < Earliest)
        {
            note = "La fecha de publicación es anterior al año 2000; se usará la hora en que se publique.";
            return null;
        }

        return value;
    }

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..40] + "…";

    [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}(?::[0-9]{2})?(?<zone>Z|[+-][0-9]{2}:[0-9]{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();
}
