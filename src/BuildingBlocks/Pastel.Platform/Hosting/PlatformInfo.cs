using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Pastel.Platform.Hosting;

/// <summary>
/// Datos de la compilación y del proceso que muestra la administración. Nada de esto es secreto, pero tampoco se amplía sin
/// necesidad: versión, revisión (si el despliegue la informa), tiempo de arranque y entorno de ejecución.
/// </summary>
public static class PlatformInfo
{
    private static readonly string Informational =
        typeof(PlatformInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";

    /// <summary>Versión sin el sufijo de revisión (<c>1.2.0</c> en <c>1.2.0+abc123</c>).</summary>
    public static string Version => Informational.Split('+')[0];

    /// <summary>
    /// Revisión de Git: la que el SDK añade a la versión (<c>+abc123</c>) o, si el despliegue la define, <c>App:Revision</c>.
    /// Se recorta a 12 caracteres y solo admite letras y números; si no hay, es nula.
    /// </summary>
    public static string? Revision(string? configured)
    {
        var raw = !string.IsNullOrWhiteSpace(configured)
            ? configured
            : Informational.Contains('+', StringComparison.Ordinal) ? Informational[(Informational.IndexOf('+', StringComparison.Ordinal) + 1)..] : null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var clean = new string(raw.Trim().Where(char.IsAsciiLetterOrDigit).Take(12).ToArray());
        return clean.Length == 0 ? null : clean;
    }

    public static DateTimeOffset StartedAt { get; } = ProcessStart();

    public static string Runtime => RuntimeInformation.FrameworkDescription;

    private static DateTimeOffset ProcessStart()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or PlatformNotSupportedException)
        {
            return DateTimeOffset.UtcNow;
        }
    }
}
