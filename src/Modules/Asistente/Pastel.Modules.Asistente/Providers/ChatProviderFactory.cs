using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Asistente.Providers.Anthropic;
using Pastel.Modules.Asistente.Providers.Gemini;
using Pastel.Modules.Asistente.Providers.Http;
using Pastel.Modules.Asistente.Providers.OpenAi;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Providers;

/// <summary>
/// Fábrica de clientes de chat de los tres proveedores. Cada <see cref="IChatClient"/> usa un <c>HttpClient</c> con dirección fija; la clave
/// se valida (solo caracteres imprimibles, para que jamás rompa una cabecera ni aparezca en un mensaje de error) y vive únicamente en la
/// cabecera de autenticación. El tiempo máximo por llamada sale de <c>Asistente:ProviderTimeoutSeconds</c> (120 por defecto).
/// </summary>
internal sealed class ChatProviderFactory : IChatProviderFactory
{
    public const int DefaultTimeoutSeconds = 120;
    private const int MaxKeyLength = 1024;

    internal static readonly IReadOnlyList<ProviderDefinition> Definitions = [new GeminiProvider(), new OpenAiProvider(), new AnthropicProvider()];

    private readonly IHttpClientFactory _httpClients;
    private readonly Func<TimeSpan> _timeout;
    private readonly ILogger _logger;

    public ChatProviderFactory(IHttpClientFactory httpClients, IConfiguration configuration, ILoggerFactory loggers)
        : this(httpClients, () => ReadTimeout(configuration), loggers)
    {
    }

    internal ChatProviderFactory(IHttpClientFactory httpClients, Func<TimeSpan> timeout, ILoggerFactory loggers)
    {
        _httpClients = httpClients;
        _timeout = timeout;
        _logger = loggers.CreateLogger("Pastel.Modules.Asistente.Providers");
    }

    public IReadOnlyList<ChatProviderInfo> Providers { get; } = [.. Definitions.Select(d => d.Info)];

    public bool IsValidProvider(string? providerId) => Find(providerId) is not null;

    public bool IsValidModel(string? model) => ModelIdentifier.IsValid(model);

    public IChatClient Create(string providerId, string model, string apiKey)
    {
        var definition = Find(providerId) ?? throw new ArgumentException("Proveedor no soportado.", nameof(providerId));
        if (!ModelIdentifier.IsValid(model))
        {
            throw new ArgumentException("Modelo no válido.", nameof(model));
        }

        return definition.CreateClient(Transport(definition), model, CleanKey(apiKey));
    }

    public async Task<Result<IReadOnlyList<ChatModelInfo>>> ListModelsAsync(string providerId, string apiKey, CancellationToken cancellationToken)
    {
        var definition = Find(providerId);
        if (definition is null)
        {
            return Error.Validation("asistente.settings.provider_invalid", "Elige un proveedor de la lista.");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, definition.ModelsPath);
            definition.ApplyAuth(request.Headers, CleanKey(apiKey));
            using var call = await Transport(definition).SendAsync(request, cancellationToken);
            using var document = await call.ReadJsonAsync();
            return Result.Success(definition.ParseModels(document.RootElement));
        }
        catch (ProviderException ex)
        {
            return ProviderErrors.ToError(ex);
        }
    }

    private static ProviderDefinition? Find(string? providerId) => Definitions.FirstOrDefault(d => d.Id == providerId);

    private ProviderTransport Transport(ProviderDefinition definition) =>
        new(definition.Id, _httpClients.CreateClient(definition.HttpClientName), _timeout(), _logger);

    /// <summary>Solo ASCII imprimible sin espacios (las claves reales son así): nada que parta una cabecera ni aparezca en una excepción.</summary>
    private static string CleanKey(string apiKey)
    {
        var key = apiKey?.Trim() ?? string.Empty;
        if (key.Length is 0 or > MaxKeyLength || key.Any(c => c is < '!' or > '~'))
        {
            throw ProviderErrors.Create(ProviderErrors.Unauthorized);
        }

        return key;
    }

    private static TimeSpan ReadTimeout(IConfiguration configuration)
    {
        var seconds = configuration.GetValue<int?>("Asistente:ProviderTimeoutSeconds") ?? DefaultTimeoutSeconds;
        return TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 600));
    }
}
