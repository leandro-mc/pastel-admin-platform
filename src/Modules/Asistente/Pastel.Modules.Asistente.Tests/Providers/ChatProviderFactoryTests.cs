using System.Net;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests.Providers;

public sealed class ChatProviderFactoryTests
{
    [Theory]
    [InlineData("gpt-4.1-mini", true)]
    [InlineData("gemini-2.5-flash", true)]
    [InlineData("claude-sonnet-4-5", true)]
    [InlineData("a", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("-gpt", false)]
    [InlineData("gpt/4", false)]
    [InlineData("gemini:generate", false)]
    [InlineData("gpt-4?x=1", false)]
    [InlineData("gpt 4", false)]
    [InlineData("gpt-4%2F", false)]
    [InlineData("gpt-4\n", false)]
    [InlineData("../models", false)]
    public void ModelIdentifiersCannotAlterAUrlPath(string? model, bool valid)
    {
        using var h = new ProviderHarness();

        Assert.Equal(valid, h.Factory.IsValidModel(model));
    }

    [Fact]
    public void ExposesTheThreeProvidersAndRejectsBadInput()
    {
        using var h = new ProviderHarness();

        Assert.Equal(["gemini", "openai", "anthropic"], h.Factory.Providers.Select(p => p.Id));
        Assert.All(h.Factory.Providers, p => Assert.True(h.Factory.IsValidModel(p.DefaultModel)));
        Assert.True(h.Factory.IsValidProvider("openai"));
        Assert.False(h.Factory.IsValidProvider("otro"));
        Assert.False(h.Factory.IsValidProvider(null));
        Assert.Throws<ArgumentException>(() => h.Factory.Create("otro", "m", ProviderHarness.Key));
        Assert.Throws<ArgumentException>(() => h.Factory.Create("openai", "../x", ProviderHarness.Key));
    }

    [Fact]
    public async Task OpenAiListKeepsOnlyChatModels()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.OK, """
            {"object":"list","data":[{"id":"gpt-4.1"},{"id":"gpt-4o-mini"},{"id":"o3-mini"},{"id":"o4-mini"},{"id":"chatgpt-4o-latest"},
            {"id":"text-embedding-3-small"},{"id":"whisper-1"},{"id":"tts-1"},{"id":"dall-e-3"},{"id":"gpt-image-1"},{"id":"gpt-4o-audio-preview"},
            {"id":"gpt-4o-realtime-preview"},{"id":"omni-moderation-latest"},{"id":"gpt-3.5-turbo-instruct"},{"id":"gpt-4o-search-preview"},
            {"id":"gpt-4o-transcribe"},{"id":"davinci-002"},{"id":"o1-pro"},{"id":"gpt/raro"},{"id":"omni"}]}
            """));

        var result = await h.Factory.ListModelsAsync("openai", ProviderHarness.Key, CancellationToken.None);

        Assert.Equal(["chatgpt-4o-latest", "gpt-4.1", "gpt-4o-mini", "o3-mini", "o4-mini"], result.Value.Select(m => m.Id));
        var request = Assert.Single(h.Handler.Requests);
        Assert.Equal("https://api.openai.com/v1/models", request.Uri.ToString());
        Assert.Equal("Bearer " + ProviderHarness.Key, request.Headers["authorization"]);
    }

    [Fact]
    public async Task GeminiListKeepsGenerateContentModelsWithoutThePrefix()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.OK, """
            {"models":[
            {"name":"models/gemini-2.5-flash","displayName":"Gemini 2.5 Flash","supportedGenerationMethods":["generateContent","countTokens"]},
            {"name":"models/gemini-2.5-pro","displayName":"Gemini 2.5 Pro","supportedGenerationMethods":["generateContent"]},
            {"name":"models/embedding-001","supportedGenerationMethods":["embedContent"]},
            {"name":"models/gemini-embedding-001","supportedGenerationMethods":["embedContent"]},
            {"name":"models/gemini-2.5-flash-preview-tts","supportedGenerationMethods":["generateContent"]},
            {"name":"models/gemma-3-27b-it","supportedGenerationMethods":["generateContent"]},
            {"name":"models/aqa","supportedGenerationMethods":["generateAnswer"]}]}
            """));

        var result = await h.Factory.ListModelsAsync("gemini", ProviderHarness.Key, CancellationToken.None);

        Assert.Equal(["gemini-2.5-flash", "gemini-2.5-pro"], result.Value.Select(m => m.Id));
        Assert.Equal("Gemini 2.5 Flash (gemini-2.5-flash)", result.Value[0].Label);
        var request = Assert.Single(h.Handler.Requests);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000", request.Uri.ToString());
        Assert.Equal(ProviderHarness.Key, request.Headers["x-goog-api-key"]);
    }

    [Fact]
    public async Task AnthropicListUsesTheDisplayNameAndSkipsInvalidIds()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.OK, """
            {"data":[{"type":"model","id":"claude-sonnet-4-5","display_name":"Claude Sonnet 4.5"},{"type":"model","id":"claude-x/../y","display_name":"Malo"},{"type":"model","id":"claude-haiku-4-5"}],"has_more":false}
            """));

        var result = await h.Factory.ListModelsAsync("anthropic", ProviderHarness.Key, CancellationToken.None);

        Assert.Equal(["claude-sonnet-4-5", "claude-haiku-4-5"], result.Value.Select(m => m.Id));
        Assert.Equal("Claude Sonnet 4.5 (claude-sonnet-4-5)", result.Value[0].Label);
        Assert.Equal("2023-06-01", h.Handler.Requests[0].Headers["anthropic-version"]);
    }

    [Fact]
    public async Task ListFailuresComeBackAsStableErrorsAndTolerateOddJson()
    {
        using var h = new ProviderHarness();
        h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.TooManyRequests, "{}", 5));
        var limited = await h.Factory.ListModelsAsync("openai", ProviderHarness.Key, CancellationToken.None);
        Assert.Equal(ProviderErrors.RateLimited, limited.Error.Code);
        Assert.Equal(5, limited.Error.RetryAfterSeconds);

        h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.OK, "no es json"));
        Assert.Equal(ProviderErrors.BadResponse, (await h.Factory.ListModelsAsync("gemini", ProviderHarness.Key, CancellationToken.None)).Error.Code);

        h.Handler.Respond(ProviderHarness.Json(HttpStatusCode.OK, """{"inesperado":true}"""));
        Assert.Empty((await h.Factory.ListModelsAsync("anthropic", ProviderHarness.Key, CancellationToken.None)).Value);

        Assert.Equal("asistente.settings.provider_invalid", (await h.Factory.ListModelsAsync("otro", ProviderHarness.Key, CancellationToken.None)).Error.Code);
    }
}
