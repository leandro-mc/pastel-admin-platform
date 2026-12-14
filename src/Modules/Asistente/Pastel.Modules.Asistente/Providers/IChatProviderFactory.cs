using Microsoft.Extensions.AI;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Providers;

/// <summary>Proveedor de IA que la persona puede elegir.</summary>
/// <param name="Id">Identificador estable: <c>gemini</c>, <c>openai</c> o <c>anthropic</c>.</param>
/// <param name="Label">Nombre para mostrar.</param>
/// <param name="DefaultModel">Modelo sugerido si la persona no elige uno.</param>
internal sealed record ChatProviderInfo(string Id, string Label, string DefaultModel);

/// <summary>Modelo ofrecido por un proveedor.</summary>
internal sealed record ChatModelInfo(string Id, string Label);

/// <summary>
/// Crea clientes de chat (<see cref="IChatClient"/>, el tipo estándar de .NET) con llamadas a herramientas y respuesta en flujo para cada
/// proveedor. Contrato (<c>MODULE.md</c> «Proveedores»): URL fijas (sin SSRF), clave en cabecera y nunca en la URL ni en los registros,
/// cuerpos de error del proveedor sin reenviar, lectura de respuestas acotada y tiempos de espera. Cada cliente acepta
/// <c>ChatOptions.Tools</c> como <c>AIFunctionDeclaration</c> y devuelve <c>FunctionCallContent</c>, <c>TextContent</c> y <c>UsageContent</c>.
/// </summary>
internal interface IChatProviderFactory
{
    IReadOnlyList<ChatProviderInfo> Providers { get; }

    bool IsValidProvider(string? providerId);

    /// <summary>Letras, dígitos y <c>.-_</c>; nada que altere la ruta de la URL (ni <c>/</c> ni <c>:</c>); ≤ 100.</summary>
    bool IsValidModel(string? model);

    /// <summary>Cliente listo para usar con la clave de la persona. Los errores de red o del proveedor salen como excepciones de <see cref="ProviderException"/>.</summary>
    IChatClient Create(string providerId, string model, string apiKey);

    /// <summary>Modelos disponibles (también sirve para probar la clave). Falla con un error estable <c>asistente.provider.*</c>.</summary>
    Task<Result<IReadOnlyList<ChatModelInfo>>> ListModelsAsync(string providerId, string apiKey, CancellationToken cancellationToken);
}

/// <summary>
/// Fallo de un proveedor con un código estable (<c>asistente.provider.unauthorized</c>, <c>rate_limited</c>, <c>unreachable</c>, <c>timeout</c>,
/// <c>bad_response</c>, <c>model_not_found</c>, <c>context_too_long</c>) y un mensaje en español apto para la persona (sin el cuerpo del proveedor).
/// </summary>
internal sealed class ProviderException(string code, string message, int? retryAfterSeconds = null) : Exception(message)
{
    public string Code { get; } = code;

    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
