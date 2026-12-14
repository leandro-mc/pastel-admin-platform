using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Asistente.Providers.Chat;

namespace Pastel.Modules.Asistente.Providers.Http;

/// <summary>
/// Traduce una respuesta de error del proveedor (o un evento <c>error</c> dentro del flujo) a un <see cref="ProviderException"/> estable.
/// El cuerpo se lee acotado y SOLO para clasificar (tipo, código y palabras clave); jamás se copia a la excepción ni a los registros:
/// puede repetir el prompt, datos de la cuenta o la propia clave.
/// </summary>
internal static class ProviderErrorClassifier
{
    private const int MaxBodyBytes = 32 * 1024;
    private const int MaxRetryAfterSeconds = 3600;

    /// <summary>Lo único que se extrae de un error: identificadores cortos y el mensaje en minúsculas, solo para buscar palabras clave.</summary>
    private sealed record Facts(string Type, string Message)
    {
        public static Facts Empty => new(string.Empty, string.Empty);

        public bool HasToken(params string[] tokens) => tokens.Any(t => Type.Contains(t, StringComparison.Ordinal));

        public bool HasPhrase(params string[] phrases) => phrases.Any(p => Message.Contains(p, StringComparison.Ordinal));
    }

    public static async Task<ProviderException> FromResponseAsync(
        string provider, HttpResponseMessage response, ILogger logger, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        var facts = status >= 400 ? await ReadFactsAsync(response, cancellationToken) : Facts.Empty;
        return Finish(provider, status, facts, RetryAfterSeconds(response.Headers.RetryAfter), logger);
    }

    /// <summary>Error recibido dentro de un flujo ya abierto (estado HTTP 200). <paramref name="payload"/> es el evento completo.</summary>
    public static ProviderException FromPayload(string provider, JsonElement payload, ILogger logger) =>
        Finish(provider, 0, ExtractFacts(payload), null, logger);

    private static ProviderException Finish(string provider, int status, Facts facts, int? retryAfter, ILogger logger)
    {
        var exception = Classify(status, facts, retryAfter);
        // Solo metadatos: proveedor, estado y tipo (identificador corto filtrado). Nunca el mensaje ni el cuerpo.
        logger.LogWarning(
            "El proveedor de IA {Provider} falló con estado {Status} y tipo {ErrorType}: {Code}",
            provider, status, SafeToken(facts.Type), exception.Code);
        return exception;
    }

    private static ProviderException Classify(int status, Facts facts, int? retryAfter)
    {
        if (status is 401 or 403
            || facts.HasToken("authentication", "permission", "api_key_invalid", "invalid_api_key", "unauthenticated")
            || facts.HasPhrase("api key not valid", "invalid api key"))
        {
            return ProviderErrors.Create(ProviderErrors.Unauthorized);
        }

        if (status is 402 || facts.HasToken("insufficient_quota", "billing") || facts.HasPhrase("credit balance"))
        {
            return ProviderErrors.Create(ProviderErrors.RateLimited, retryAfter, ProviderErrors.QuotaMessage);
        }

        if (status is 429 || facts.HasToken("rate_limit", "resource_exhausted"))
        {
            return ProviderErrors.Create(ProviderErrors.RateLimited, retryAfter);
        }

        if (status is 413
            || facts.HasToken("request_too_large", "context_length")
            || facts.HasPhrase("prompt is too long", "maximum context length", "context window", "exceeds the maximum number of tokens", "input token count", "too many tokens"))
        {
            return ProviderErrors.Create(ProviderErrors.ContextTooLong);
        }

        var modelMentioned = facts.HasPhrase("model");
        if (status is 404
            || facts.HasToken("model_not_found", "not_found")
            || (modelMentioned && facts.HasPhrase("not found", "not supported", "does not exist", "unknown model", "is not available")))
        {
            return ProviderErrors.Create(ProviderErrors.ModelNotFound);
        }

        return ProviderErrors.Create(ProviderErrors.BadResponse, status >= 500 || facts.HasToken("overloaded") ? retryAfter : null);
    }

    private static async Task<Facts> ReadFactsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[MaxBodyBytes];
            var total = 0;
            int read;
            while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken)) > 0)
            {
                total += read;
            }

            using var document = JsonDocument.Parse(buffer.AsMemory(0, total));
            return ExtractFacts(document.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or IOException or HttpRequestException or InvalidOperationException)
        {
            return Facts.Empty;
        }
    }

    /// <summary>
    /// Formas conocidas: Anthropic <c>{"type":"error","error":{"type":…,"message":…}}</c>; OpenAI <c>{"error":{"type","code","message"}}</c>;
    /// Gemini <c>{"error":{"status","message","details":[{"reason"}]}}</c> (a veces dentro de un arreglo).
    /// </summary>
    private static Facts ExtractFacts(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
        {
            root = root[0];
        }

        var error = root.Get("error") is { ValueKind: JsonValueKind.Object } nested ? nested : root;
        var tokens = new List<string?>
        {
            error.GetStringOrNull("type"),
            error.GetStringOrNull("code"),
            error.GetStringOrNull("status"),
            root.GetStringOrNull("type") is { } rootType && rootType != "error" ? rootType : null,
        };
        tokens.AddRange(error.GetArray("details").Select(d => d.GetStringOrNull("reason")));
        var type = string.Join(' ', tokens.Where(t => !string.IsNullOrEmpty(t))).ToLowerInvariant();
        var message = (error.GetStringOrNull("message") ?? string.Empty).ToLowerInvariant();
        return new Facts(type, message);
    }

    private static int? RetryAfterSeconds(RetryConditionHeaderValue? header)
    {
        double? seconds = header?.Delta?.TotalSeconds ?? (header?.Date is { } date ? (date - DateTimeOffset.UtcNow).TotalSeconds : null);
        return seconds is { } value ? (int)Math.Clamp(Math.Ceiling(value), 1, MaxRetryAfterSeconds) : null;
    }

    /// <summary>Identificador seguro para registrar: letras, dígitos y <c>._-</c> (varios separados por espacio), nada más y acotado.</summary>
    private static string SafeToken(string type)
    {
        var safe = new string(type.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-' or ' ').Take(80).ToArray());
        return safe.Length == 0 ? "desconocido" : safe;
    }
}
