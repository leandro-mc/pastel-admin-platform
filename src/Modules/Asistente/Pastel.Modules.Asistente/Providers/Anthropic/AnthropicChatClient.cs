using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Anthropic;

/// <summary>Cliente de chat de Anthropic (<c>POST v1/messages</c> en flujo). Ver <see cref="AnthropicRequestBuilder"/> y <see cref="AnthropicStreamParser"/>.</summary>
internal sealed class AnthropicChatClient(AnthropicProvider provider, ProviderTransport transport, string model, string apiKey)
    : ProviderChatClient(provider, transport, model, apiKey)
{
    protected override string StreamPath => "messages";

    protected override JsonObject BuildRequest(PreparedChat chat, ChatOptions? options) =>
        AnthropicRequestBuilder.Build(Model, chat, Tools(options), options);

    protected override IStreamParser CreateParser() => new AnthropicStreamParser(Transport);
}
