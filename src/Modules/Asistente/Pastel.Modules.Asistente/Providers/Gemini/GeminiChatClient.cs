using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Gemini;

/// <summary>
/// Cliente de chat de Gemini (<c>POST models/{modelo}:streamGenerateContent?alt=sse</c>). El modelo ya pasó por <see cref="ModelIdentifier"/>
/// al crear el cliente, así que no puede alterar la ruta; la clave no forma parte de la URL.
/// </summary>
internal sealed class GeminiChatClient(GeminiProvider provider, ProviderTransport transport, string model, string apiKey)
    : ProviderChatClient(provider, transport, model, apiKey)
{
    protected override string StreamPath => $"models/{Uri.EscapeDataString(Model)}:streamGenerateContent?alt=sse";

    protected override JsonObject BuildRequest(PreparedChat chat, ChatOptions? options) =>
        GeminiRequestBuilder.Build(chat, Tools(options), options);

    protected override IStreamParser CreateParser() => new GeminiStreamParser(Transport);
}
