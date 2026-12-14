using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Chat;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers.Gemini;

/// <summary>Google Gemini (API de Generative Language, <c>v1beta</c>). La clave va en <c>x-goog-api-key</c>, nunca en <c>?key=</c>.</summary>
internal sealed class GeminiProvider : ProviderDefinition
{
    /// <summary>Modelos <c>gemini-*</c> con <c>generateContent</c> que no sirven para este chat (otras modalidades o sin herramientas).</summary>
    private static readonly string[] Excluded = ["tts", "image", "embedding", "live", "audio", "robotics", "computer-use", "aqa", "learnlm"];

    public override string Id => "gemini";

    public override string Label => "Google Gemini";

    public override string DefaultModel => "gemini-2.5-flash";

    public override Uri BaseAddress { get; } = new("https://generativelanguage.googleapis.com/v1beta/");

    public override string ModelsPath => "models?pageSize=1000";

    public override void ApplyAuth(HttpRequestHeaders headers, string apiKey) =>
        headers.TryAddWithoutValidation("x-goog-api-key", apiKey);

    public override IReadOnlyList<ChatModelInfo> ParseModels(JsonElement root) =>
        root.GetArray("models")
            .Where(m => m.GetArray("supportedGenerationMethods").Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == "generateContent"))
            .Select(m => (Id: (m.GetStringOrNull("name") ?? string.Empty).Replace("models/", string.Empty, StringComparison.Ordinal), Name: m.GetStringOrNull("displayName")))
            .Where(m => ModelIdentifier.IsValid(m.Id) && m.Id.StartsWith("gemini", StringComparison.Ordinal) && !Excluded.Any(x => m.Id.Contains(x, StringComparison.Ordinal)))
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .Select(m => new ChatModelInfo(m.Id, string.IsNullOrWhiteSpace(m.Name) ? m.Id : $"{m.Name} ({m.Id})"))
            .ToList();

    public override IChatClient CreateClient(ProviderTransport transport, string model, string apiKey) =>
        new GeminiChatClient(this, transport, model, apiKey);
}
