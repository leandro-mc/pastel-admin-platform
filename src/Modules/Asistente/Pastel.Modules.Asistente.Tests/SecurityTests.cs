using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Pastel.Modules.Asistente.Security;
using Xunit;

namespace Pastel.Modules.Asistente.Tests;

public sealed class AiKeyProtectorTests
{
    private static AiKeyProtector Create(string secret = "una-clave-de-firma-solo-para-pruebas-1234567890") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = secret }).Build());

    [Fact]
    public void Round_trips_and_never_stores_the_key_in_clear()
    {
        var protector = Create();
        var owner = Guid.CreateVersion7();
        const string apiKey = "sk-prueba-AAAABBBBCCCCDDDD";

        var stored = protector.Protect(apiKey, owner, "openai");

        Assert.DoesNotContain(apiKey, stored, StringComparison.Ordinal);
        Assert.Equal(-1, Convert.FromBase64String(stored).AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(apiKey)));
        Assert.True(protector.TryUnprotect(stored, owner, "openai", out var clear));
        Assert.Equal(apiKey, clear);
    }

    [Fact]
    public void The_same_key_encrypts_differently_each_time()
    {
        var protector = Create();
        var owner = Guid.CreateVersion7();
        Assert.NotEqual(protector.Protect("clave-igual-123456", owner, "gemini"), protector.Protect("clave-igual-123456", owner, "gemini"));
    }

    [Fact]
    public void A_stored_key_cannot_be_moved_to_another_person_or_provider()
    {
        var protector = Create();
        var owner = Guid.CreateVersion7();
        var stored = protector.Protect("clave-de-a-123456", owner, "anthropic");

        Assert.False(protector.TryUnprotect(stored, Guid.CreateVersion7(), "anthropic", out var other));
        Assert.Empty(other);
        Assert.False(protector.TryUnprotect(stored, owner, "openai", out _));
    }

    [Fact]
    public void A_tampered_or_garbage_value_is_unreadable_instead_of_throwing()
    {
        var protector = Create();
        var owner = Guid.CreateVersion7();
        var bytes = Convert.FromBase64String(protector.Protect("clave-123456789", owner, "gemini"));
        bytes[^1] ^= 0x01;

        Assert.False(protector.TryUnprotect(Convert.ToBase64String(bytes), owner, "gemini", out _));
        Assert.False(protector.TryUnprotect("esto no es base64!!", owner, "gemini", out _));
        Assert.False(protector.TryUnprotect("AAAA", owner, "gemini", out _));
        Assert.False(protector.TryUnprotect(null, owner, "gemini", out _));
        Assert.False(protector.TryUnprotect("  ", owner, "gemini", out _));
    }

    [Fact]
    public void Rotating_the_signing_secret_makes_stored_keys_unreadable()
    {
        var owner = Guid.CreateVersion7();
        var stored = Create("secreto-uno-secreto-uno-secreto-uno").Protect("clave-123456789", owner, "gemini");

        Assert.False(Create("secreto-dos-secreto-dos-secreto-dos").TryUnprotect(stored, owner, "gemini", out _));
    }

    [Fact]
    public void Without_a_signing_key_it_refuses_to_start()
    {
        var empty = new ConfigurationBuilder().Build();
        Assert.Throws<InvalidOperationException>(() => new AiKeyProtector(empty));
    }
}

public sealed class OptionsTests
{
    private static string[] Failures(Action<AsistenteOptions> change)
    {
        var options = new AsistenteOptions();
        change(options);
        return new AsistenteOptionsValidator().Validate(null, options).Failures?.ToArray() ?? [];
    }

    [Fact]
    public void Defaults_match_the_contract_and_are_valid()
    {
        var o = new AsistenteOptions();
        Assert.Equal((8000, 12, 24000, 60000, 4096), (o.MaxUserMessageChars, o.MaxToolStepsPerTurn, o.MaxToolResultChars, o.HistoryTokenBudget, o.MaxOutputTokens));
        Assert.Equal((20, 10, 200, 30, 90, 120), (o.MessagesPerMinute, o.HeavyCallsPerMinute, o.MaxConversations, o.PendingActionMinutes, o.RetentionDays, o.ProviderTimeoutSeconds));
        Assert.Empty(Failures(_ => { }));
    }

    [Theory]
    [InlineData("MaxToolStepsPerTurn", 0)]
    [InlineData("MaxToolStepsPerTurn", 500)]
    [InlineData("MessagesPerMinute", -1)]
    [InlineData("PendingActionMinutes", 0)]
    [InlineData("RetentionDays", 0)]
    [InlineData("MaxConversations", 0)]
    [InlineData("MaxToolResultChars", 10)]
    public void Out_of_range_values_fail_at_startup_with_the_option_name(string name, int value)
    {
        var failures = Failures(o => typeof(AsistenteOptions).GetProperty(name)!.SetValue(o, value));
        var failure = Assert.Single(failures);
        Assert.Contains($"Asistente:{name}", failure, StringComparison.Ordinal);
    }
}

public sealed class AssistantLimiterTests
{
    [Fact]
    public void Allows_up_to_the_limit_per_person_then_recovers_after_a_minute()
    {
        var limiter = new AssistantLimiter();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var t0 = DateTimeOffset.Parse("2026-12-14T12:00:00Z");

        for (var i = 0; i < 3; i++)
        {
            Assert.True(limiter.TryAcquire(a, LimitKind.Message, 3, t0.AddSeconds(i)));
        }

        Assert.False(limiter.TryAcquire(a, LimitKind.Message, 3, t0.AddSeconds(10)));
        Assert.True(limiter.TryAcquire(b, LimitKind.Message, 3, t0.AddSeconds(10)), "El límite es por persona.");
        Assert.True(limiter.TryAcquire(a, LimitKind.HeavyCall, 3, t0.AddSeconds(10)), "Cada tipo de límite cuenta aparte.");
        Assert.True(limiter.TryAcquire(a, LimitKind.Message, 3, t0.AddSeconds(61)));
    }
}

public sealed class AssistantAuditTests
{
    [Fact]
    public async Task Records_tool_app_level_and_outcome_but_never_arguments_or_content()
    {
        var sink = new RecordingAudit();
        var audit = new AssistantAudit(sink, NullLogger<AssistantAudit>.Instance);
        var owner = Guid.CreateVersion7();

        await audit.RecordAsync(AssistantAudit.Executed, owner, "brisa_create_task", "brisa", "write", "ok", null);

        var record = Assert.Single(sink.Records);
        Assert.Equal("assistant.tool.executed", record.Action);
        Assert.Equal("asistente", record.Module);
        Assert.Equal(owner, record.ActorUserId);
        Assert.Equal("brisa_create_task", record.Target);
        var json = JsonSerializer.Serialize(record.After);
        Assert.Contains("\"app\":\"brisa\"", json, StringComparison.Ordinal);
        Assert.Contains("\"outcome\":\"ok\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("argument", json, StringComparison.OrdinalIgnoreCase);
        Assert.Null(record.Before);
    }

    [Fact]
    public async Task A_failing_audit_never_breaks_the_turn()
    {
        var audit = new AssistantAudit(new RecordingAudit { Fail = true }, NullLogger<AssistantAudit>.Instance);
        await audit.RecordAsync(AssistantAudit.Denied, Guid.CreateVersion7(), "x_tool", "x", "read", "denied", "agents.permission.missing");
    }
}
