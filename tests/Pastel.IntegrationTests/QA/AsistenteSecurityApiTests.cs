using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Persistence;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>Reglas de seguridad y límites del Asistente de punta a punta: frecuencia, un turno por conversación, consumo, auditoría y la clave.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteSecurityApiTests(AsistenteApiFactory factory) : IClassFixture<AsistenteApiFactory>
{
    private const string Api = "/api/asistente";

    private FakeAppState Catalog => factory.Services.GetRequiredService<FakeAppState>();

    private FakeProviderFactory Providers => factory.Services.GetRequiredService<FakeProviderFactory>();

    private static string NewKey() => "clave-seg-" + Guid.NewGuid().ToString("N");

    [RequiresPostgresFact]
    public async Task Sending_too_many_messages_a_minute_is_a_429_with_a_stable_code()
    {
        await using var limited = new AsistenteApiFactory(new Dictionary<string, string?> { ["Asistente:MessagesPerMinute"] = "2" });
        var actors = await AsistenteActors.ForAsync(limited);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var providers = limited.Services.GetRequiredService<FakeProviderFactory>();
        providers.Script(key).Text("Uno.").Text("Dos.").Text("Tres.");
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        Assert.Equal("end", (await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "uno" })).StopReason);
        Assert.Equal("end", (await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "dos" })).StopReason);

        using var third = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{conversation}/messages", new { text = "tres" });
        Assert.Equal("asistente.rate_limited", (await QaSupport.AssertProblemAsync(third, HttpStatusCode.TooManyRequests)).GetProperty("code").GetString());
        Assert.True(third.Headers.Contains("Retry-After"));

        // El límite es por persona: otra persona sigue pudiendo escribir.
        var otherKey = NewKey();
        await actors.B.ConfigureAsync(otherKey);
        providers.Script(otherKey).Text("Hola.");
        var other = (await actors.B.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        Assert.Equal("end", (await actors.B.SseAsync($"{Api}/conversations/{other}/messages", new { text = "hola" })).StopReason);
    }

    [RequiresPostgresFact]
    public async Task A_second_message_while_a_turn_is_running_is_a_409_busy_and_the_first_still_finishes()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Providers.Script(key).Custom((_, _) => BlockedAsync(entered, gate.Task));
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        var first = actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Primero" });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
        using var second = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{conversation}/messages", new { text = "Segundo" });
        Assert.Equal("asistente.conversation.busy", (await QaSupport.AssertProblemAsync(second, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        gate.SetResult();

        var reply = await first.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal("end", reply.StopReason);
        // Con el turno terminado la conversación vuelve a aceptar mensajes.
        Providers.Script(key).Text("Ya.");
        Assert.Equal("end", (await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Tercero" })).StopReason);
    }

    [RequiresPostgresFact]
    public async Task The_days_usage_is_added_up_per_person()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var before = await UsageOfAsync(actors.AId);
        Providers.Script(key)
            .Then(new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("Uno."), new UsageContent(new UsageDetails { InputTokenCount = 100, OutputTokenCount = 20 })]))
            .Then(new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("Dos."), new UsageContent(new UsageDetails { InputTokenCount = 40, OutputTokenCount = 5 })]));
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        var first = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "uno" });
        Assert.Equal(100, first.Of("usage").Single().GetProperty("inputTokens").GetInt64());
        await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "dos" });

        var after = await UsageOfAsync(actors.AId);
        Assert.Equal((140L, 25L, 2), (after.In - before.In, after.Out - before.Out, after.Requests - before.Requests));
        Assert.Equal(Math.Max(before.Rows, 1), after.Rows);
    }

    [RequiresPostgresFact]
    public async Task The_audit_names_the_tool_and_outcome_but_never_arguments_content_or_the_key()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        const string secretTitle = "Titulo-confidencial-9f3a";
        Providers.Script(key)
            .Calls(ScriptedChatClient.Call("s1", "brisa_create_task", new { title = secretTitle }))
            .Text("Creada.")
            .Custom((_, _) => ThrowAsync(new InvalidOperationException($"Fallo interno con la clave {key} y {secretTitle}")));
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        var ok = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = $"Crea una tarea {secretTitle}" });
        var failed = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Otra" });

        // Un fallo inesperado que lleva la clave en su mensaje no llega a la persona.
        Assert.Equal("platform.unexpected", failed.Of("error").Single().GetProperty("code").GetString());
        var everything = string.Join('\n', failed.Events.Concat(ok.Events).Select(e => e.Data.GetRawText()));
        Assert.DoesNotContain(key, everything, StringComparison.Ordinal);
        Assert.DoesNotContain("Fallo interno", everything, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var entries = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().AuditLogs.AsNoTracking()
            .Where(e => e.ActorUserId == actors.AId && e.Module == "asistente").ToListAsync();
        Assert.Contains(entries, e => e.Action == "assistant.tool.executed" && e.Target == "brisa_create_task");
        var audited = string.Join('\n', entries.Select(e => $"{e.Action} {e.Target} {e.DetailsJson}"));
        Assert.DoesNotContain(key, audited, StringComparison.Ordinal);
        Assert.DoesNotContain(secretTitle, audited, StringComparison.Ordinal);
        Assert.All(entries, e => Assert.StartsWith("assistant.tool.", e.Action, StringComparison.Ordinal));
    }

    private async Task<(long In, long Out, int Requests, int Rows)> UsageOfAsync(Guid owner)
    {
        using var scope = factory.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AsistenteDbContext>().Usage.AsNoTracking().Where(u => u.OwnerId == owner).ToListAsync();
        return (rows.Sum(r => r.InputTokens), rows.Sum(r => r.OutputTokens), rows.Sum(r => r.Requests), rows.Count);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> BlockedAsync(TaskCompletionSource entered, Task gate)
    {
        entered.SetResult();
        await gate;
        yield return new ChatResponseUpdate(ChatRole.Assistant, "Listo.");
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> ThrowAsync(Exception exception)
    {
        await Task.Yield();
        throw exception;
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }
}
