using System.Globalization;

namespace Pastel.Modules.Brisa.Domain;

/// <summary>
/// Instantes que propone un cliente que trabajó sin conexión (<c>createdAt</c>, <c>completedAt</c>): se aceptan para conservar la
/// historia de la tarea, pero acotados. Nunca son futuros (el reloj de un teléfono puede ir unos minutos adelantado: hasta
/// <see cref="FutureSkew"/> se recorta a «ahora»; más allá se rechaza) ni anteriores a <see cref="Floor"/> (corta ceros y
/// segundos confundidos con milisegundos). <c>UpdatedAt</c> nunca lo propone el cliente: es la hora del servidor.
/// </summary>
internal static class ClientInstants
{
    public static readonly TimeSpan FutureSkew = TimeSpan.FromMinutes(5);

    public static readonly DateTimeOffset Floor = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // ISO 8601 con zona obligatoria (Z o ±hh:mm); la fracción de segundo es opcional. «K» admitiría la ausencia de zona.
    private static readonly string[] Formats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
    ];

    /// <summary>Texto ISO 8601 con zona (p. ej. <c>2026-12-01T15:04:05Z</c>). Sin zona o con otra forma es inválido.</summary>
    public static bool TryParse(string? text, out DateTimeOffset value) =>
        DateTimeOffset.TryParseExact(text, Formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value);

    /// <summary>Acota un instante: falso si es anterior al piso o pasa del margen de reloj; dentro del margen se recorta a «ahora».</summary>
    public static bool TryBound(DateTimeOffset value, DateTimeOffset now, out DateTimeOffset bounded)
    {
        bounded = default;
        if (value < Floor || value > now + FutureSkew)
        {
            return false;
        }

        bounded = (value > now ? now : value).ToUniversalTime();
        return true;
    }
}
