using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Anthropic;

/// <summary>Anthropic (Messages API). La clave va en <c>x-api-key</c> con <c>anthropic-version</c>.</summary>
internal sealed class AnthropicProvider : ProviderDefinition
{
    public const string ApiVersion = "2023-06-01";

    public override string Id => "anthropic";

    public override string Label => "Anthropic Claude";

    public override string DefaultModel => "claude-sonnet-4-5";

    public override Uri BaseAddress { get; } = new("https://api.anthropic.com/v1/");

    public override string ModelsPath => "models?limit=1000";

    public override void ApplyAuth(HttpRequestHeaders headers, string apiKey)
    {
        headers.TryAddWithoutValidation("x-api-key", apiKey);
        headers.TryAddWithoutValidation("anthropic-version", ApiVersion);
    }

    public override IReadOnlyList<ChatModelInfo> ParseModels(JsonElement root) =>
        root.GetArray("data")
            .Select(m => (Id: m.GetStringOrNull("id") ?? string.Empty, Name: m.GetStringOrNull("display_name")))
            .Where(m => ModelIdentifier.IsValid(m.Id))
            .Select(m => new ChatModelInfo(m.Id, string.IsNullOrWhiteSpace(m.Name) ? m.Id : $"{m.Name} ({m.Id})"))
            .ToList();

    public override IChatClient CreateClient(ProviderTransport transport, string model, string apiKey) =>
        new AnthropicChatClient(this, transport, model, apiKey);
}
