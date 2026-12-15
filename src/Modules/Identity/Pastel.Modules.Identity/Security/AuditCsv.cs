using System.Globalization;
using System.Text;

namespace Pastel.Modules.Identity.Security;

/// <summary>Una fila exportable de la auditoría. Sin IP, sin detalle (before/after) y sin identificadores internos: solo lo que se necesita para revisar.</summary>
internal sealed record AuditCsvRow(DateTimeOffset At, string Severity, string Action, string Module, string? Actor, string? Target, string? TraceId);

/// <summary>
/// CSV de la auditoría (RFC 4180: comas, comillas dobles y CRLF; UTF-8 con marca de orden para que Excel lea bien los acentos).
/// Una celda que empiece por <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tabulación o retorno de carro se antepone con una comilla simple, de modo que
/// Excel y similares no la ejecuten como fórmula (inyección de fórmulas).
/// </summary>
internal static class AuditCsv
{
    public static readonly string[] Header = ["fecha_utc", "gravedad", "accion", "modulo", "actor", "objetivo", "traza"];

    public static byte[] Write(IEnumerable<AuditCsvRow> rows)
    {
        var text = new StringBuilder();
        text.Append(string.Join(',', Header)).Append("\r\n");
        foreach (var row in rows)
        {
            text.Append(string.Join(',',
                Cell(row.At.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
                Cell(row.Severity),
                Cell(row.Action),
                Cell(row.Module),
                Cell(row.Actor),
                Cell(row.Target),
                Cell(row.TraceId))).Append("\r\n");
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return safe.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : safe;
    }
}
