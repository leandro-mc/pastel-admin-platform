using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Chat;

/// <summary>Interpreta el flujo nativo de un proveedor y lo convierte en <see cref="ChatResponseUpdate"/> con llamadas a herramientas ya completas.</summary>
internal interface IStreamParser
{
    /// <summary>Verdadero cuando llegó el evento final del proveedor y no hace falta leer más.</summary>
    bool IsComplete { get; }

    IReadOnlyList<ChatResponseUpdate> Handle(SseEvent sse);

    /// <summary>Al terminar el flujo: último cambio con motivo de fin y uso de tokens. Falla con <c>bad_response</c> si el flujo quedó cortado.</summary>
    IReadOnlyList<ChatResponseUpdate> Finish();
}

/// <summary>
/// Base de los tres clientes: una sola llamada HTTP por turno del modelo, con clave en cabecera y flujo SSE nativo. Cada proveedor aporta
/// la ruta, la traducción de la solicitud y el intérprete del flujo. No habilita «thinking», ignora <see cref="ChatOptions.ModelId"/>
/// (el modelo lo fija la creación del cliente y ya está validado) y no conserva ni muestra la clave fuera de la cabecera.
/// </summary>
internal abstract class ProviderChatClient(ProviderDefinition definition, ProviderTransport transport, string model, string apiKey) : IChatClient
{
    private readonly ChatClientMetadata _metadata = new(definition.Id, null, model);

    protected string Model { get; } = model;

    protected ProviderTransport Transport { get; } = transport;

    /// <summary>Ruta relativa a la dirección base fija del proveedor.</summary>
    protected abstract string StreamPath { get; }

    protected abstract JsonObject BuildRequest(PreparedChat chat, ChatOptions? options);

    protected abstract IStreamParser CreateParser();

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var body = BuildRequest(ChatHistory.Prepare(messages, options), options);
        using var request = new HttpRequestMessage(HttpMethod.Post, StreamPath)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        definition.ApplyAuth(request.Headers, apiKey);
        using var call = await Transport.SendAsync(request, cancellationToken);

        var parser = CreateParser();
        while (!parser.IsComplete && await call.NextEventAsync() is { } sse)
        {
            foreach (var update in parser.Handle(sse))
            {
                yield return update;
            }
        }

        foreach (var update in parser.Finish())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceKey is not null)
        {
            return null;
        }

        return serviceType == typeof(ChatClientMetadata) ? _metadata : serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
    }

    /// <summary>Declaraciones de herramientas de las opciones (puede venir <see cref="AIFunction"/>, que también es una declaración).</summary>
    protected static IReadOnlyList<AIFunctionDeclaration> Tools(ChatOptions? options) =>
        options?.Tools?.OfType<AIFunctionDeclaration>().ToList() ?? [];

    protected static ChatResponseUpdate Update(string? messageId, string? modelId, params AIContent[] contents) =>
        new(ChatRole.Assistant, contents) { MessageId = messageId, ResponseId = messageId, ModelId = modelId };
}
