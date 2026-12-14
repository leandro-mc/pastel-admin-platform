using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Providers;

/// <summary>
/// Códigos estables de los fallos de un proveedor de IA (<c>asistente.provider.*</c>) con sus mensajes en español (tuteo). Los mensajes
/// nunca llevan el cuerpo de error del proveedor: solo dicen qué pasó y qué hacer. El núcleo los reutiliza para el evento SSE
/// <c>error</c> y para los errores previos a abrir el flujo.
/// </summary>
internal static class ProviderErrors
{
    public const string Unauthorized = "asistente.provider.unauthorized";
    public const string RateLimited = "asistente.provider.rate_limited";
    public const string ModelNotFound = "asistente.provider.model_not_found";
    public const string ContextTooLong = "asistente.provider.context_too_long";
    public const string Unreachable = "asistente.provider.unreachable";
    public const string Timeout = "asistente.provider.timeout";
    public const string BadResponse = "asistente.provider.bad_response";

    public static IReadOnlyList<string> Codes { get; } =
        [Unauthorized, RateLimited, ModelNotFound, ContextTooLong, Unreachable, Timeout, BadResponse];

    /// <summary>Mensaje de cuota o saldo agotado: usa el código <see cref="RateLimited"/>, pero la persona debe actuar distinto.</summary>
    public const string QuotaMessage = "Tu cuenta con el proveedor no tiene cuota o saldo disponible. Revisa tu plan o tu facturación e inténtalo de nuevo.";

    public static ProviderException Create(string code, int? retryAfterSeconds = null, string? message = null) =>
        new(code, message ?? MessageFor(code), retryAfterSeconds);

    public static string MessageFor(string code) => code switch
    {
        Unauthorized => "El proveedor no aceptó tu clave. Revisa que sea válida y que tenga permiso para usar el modelo, y guárdala de nuevo.",
        RateLimited => "El proveedor limitó las solicitudes de tu cuenta. Espera un momento e inténtalo de nuevo.",
        ModelNotFound => "El proveedor no reconoce ese modelo o tu cuenta no tiene acceso a él. Elige otro en la configuración.",
        ContextTooLong => "La conversación es demasiado larga para este modelo. Empieza una conversación nueva e inténtalo de nuevo.",
        Unreachable => "No se pudo conectar con el proveedor. Revisa tu conexión e inténtalo de nuevo.",
        Timeout => "El proveedor tardó demasiado en responder. Inténtalo de nuevo en un momento.",
        _ => "El proveedor respondió algo que no se pudo procesar o tuvo un problema temporal. Inténtalo de nuevo en un momento.",
    };

    /// <summary>Estado HTTP para devolver al navegador (<c>MODULE.md</c> «Códigos de error»): 504 si venció el tiempo, 502 en el resto.</summary>
    public static int HttpStatus(string code) => code == Timeout ? 504 : 502;

    /// <summary>Error estable para los resultados que no lanzan (<c>ListModelsAsync</c>). El estado HTTP lo fija <see cref="HttpStatus"/>.</summary>
    public static Error ToError(ProviderException exception) =>
        Error.Unavailable(exception.Code, exception.Message, exception.RetryAfterSeconds);
}
