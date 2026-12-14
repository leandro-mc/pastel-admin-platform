using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.OpenAi;

/// <summary>OpenAI (Chat Completions). La clave va en <c>Authorization: Bearer</c>.</summary>
internal sealed class OpenAiProvider : ProviderDefinition
{
    /// <summary>Familias de chat con herramientas (lista permitida conservadora): <c>gpt-*</c>, <c>chatgpt-*</c> y la serie <c>o</c> (<c>o1</c>, <c>o3-mini</c>…).</summary>
    private static readonly string[] ChatPrefixes = ["gpt-", "chatgpt-"];

    /// <summary>Lo que NO sirve para este chat: otras modalidades, motores que no usan Chat Completions o no admiten herramientas.</summary>
    private static readonly string[] Excluded =
    [
        "embedding", "audio", "image", "moderation", "tts", "whisper", "transcribe", "realtime", "search", "instruct", "davinci", "babbage",
        "dall-e", "sora", "codex", "computer-use", "deep-research", "-pro", "-oss", "diarize", "omni-moderation",
    ];

    public override string Id => "openai";

    public override string Label => "OpenAI";

    public override string DefaultModel => "gpt-4.1-mini";

    public override Uri BaseAddress { get; } = new("https://api.openai.com/v1/");

    public override string ModelsPath => "models";

    public override void ApplyAuth(HttpRequestHeaders headers, string apiKey) =>
        headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);

    public override IReadOnlyList<ChatModelInfo> ParseModels(JsonElement root) =>
        root.GetArray("data")
            .Select(m => m.GetStringOrNull("id") ?? string.Empty)
            .Where(id => ModelIdentifier.IsValid(id) && IsChatModel(id))
            .OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => new ChatModelInfo(id, id))
            .ToList();

    public override IChatClient CreateClient(ProviderTransport transport, string model, string apiKey) =>
        new OpenAiChatClient(this, transport, model, apiKey);

    internal static bool IsChatModel(string id)
    {
        var chat = ChatPrefixes.Any(p => id.StartsWith(p, StringComparison.Ordinal))
            || (id.Length > 1 && id[0] == 'o' && char.IsAsciiDigit(id[1]));
        return chat && !Excluded.Any(x => id.Contains(x, StringComparison.Ordinal));
    }
}
