using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.OpenAi;

/// <summary>Cliente de chat de OpenAI (<c>POST chat/completions</c> en flujo). Ver <see cref="OpenAiRequestBuilder"/> y <see cref="OpenAiStreamParser"/>.</summary>
internal sealed class OpenAiChatClient(OpenAiProvider provider, ProviderTransport transport, string model, string apiKey)
    : ProviderChatClient(provider, transport, model, apiKey)
{
    protected override string StreamPath => "chat/completions";

    protected override JsonObject BuildRequest(PreparedChat chat, ChatOptions? options) =>
        OpenAiRequestBuilder.Build(Model, chat, Tools(options), options);

    protected override IStreamParser CreateParser() => new OpenAiStreamParser(Transport);
}
