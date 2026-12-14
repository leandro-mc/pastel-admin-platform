using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Chat;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>El chat del Asistente por HTTP real: flujo SSE completo, cabeceras para el borde, aislamiento y errores previos al flujo.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteChatApiTests(AsistenteApiFactory factory) : IClassFixture<AsistenteApiFactory>
{
    private const string Api = "/api/asistente";

    private FakeAppState Catalog => factory.Services.GetRequiredService<FakeAppState>();

    private FakeProviderFactory Providers => factory.Services.GetRequiredService<FakeProviderFactory>();

    private static string NewKey() => "clave-chat-" + Guid.NewGuid().ToString("N");

    [RequiresPostgresFact]
    public async Task A_full_turn_loads_the_app_writes_directly_and_ends_with_done_with_the_edge_headers()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        Providers.Script(key)
            .Calls(ScriptedChatClient.Call("l1", "assistant_load_app", new { app = "brisa" }))
            .Calls(ScriptedChatClient.Call("c1", "brisa_create_task", new { title = "Pagar luz" }))
            .Text("Creé la tarea Pagar luz.");
        var conversation = (await actors.A.CreateConversationAsync("all")).GetProperty("id").GetGuid();

        var reply = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Crea una tarea para pagar la luz" });

        Assert.Equal(HttpStatusCode.OK, reply.Status);
        Assert.StartsWith("text/event-stream", reply.Response.Content.Headers.ContentType!.MediaType, StringComparison.Ordinal);
        Assert.Contains("no-transform", string.Join(',', reply.Response.Headers.CacheControl?.ToString() ?? string.Empty), StringComparison.Ordinal);
        Assert.Equal("no", reply.Response.Headers.GetValues("X-Accel-Buffering").Single());
        Assert.Equal("turn_start", reply.Names[0]);
        Assert.Equal("done", reply.Names[^1]);
        Assert.Equal("end", reply.StopReason);
        Assert.Equal(0, reply.Events[^1].Data.GetProperty("pendingActions").GetInt32());
        Assert.Equal(["ok", "ok"], reply.Of("tool_result").Select(r => r.GetProperty("outcome").GetString()!).ToArray());
        Assert.Contains("Pagar luz", string.Concat(reply.Of("text_delta").Select(d => d.GetProperty("text").GetString())), StringComparison.Ordinal);
        Assert.Contains(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_create_task" && !c.Confirmed);
        Assert.Contains(Catalog.TasksOf(actors.AId), t => t.Title == "Pagar luz");

        // La clave nunca aparece en el flujo ni en sus cabeceras; el historial guardado muestra el mensaje con sus herramientas.
        Assert.DoesNotContain(key, string.Join('\n', reply.Events.Select(e => e.Data.GetRawText())), StringComparison.Ordinal);
        Assert.DoesNotContain(key, reply.Response.Headers.ToString(), StringComparison.Ordinal);
        using var detail = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var body = await detail.JsonAsync(HttpStatusCode.OK);
        Assert.Equal("Crea una tarea para pagar la luz", body.GetProperty("title").GetString());
        var messages = body.GetProperty("messages");
        Assert.Equal(["user", "assistant"], messages.EnumerateArray().Select(m => m.GetProperty("role").GetString()!).ToArray());
        var tools = messages[1].GetProperty("parts").EnumerateArray().Where(p => p.GetProperty("type").GetString() == "tool").ToList();
        Assert.Equal(["assistant_load_app", "brisa_create_task"], tools.Select(t => t.GetProperty("name").GetString()!).ToArray());
        Assert.Equal(reply.Events[0].Data.GetProperty("messageId").GetGuid(), messages[1].GetProperty("id").GetGuid());
    }

    [RequiresPostgresFact]
    public async Task The_stream_opens_and_sends_turn_start_before_the_provider_answers_and_pings_keep_it_alive()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Providers.Script(key).Custom((_, _) => SlowAnswerAsync(gate.Task));
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        var original = SseWriter.PingInterval;
        SseWriter.PingInterval = TimeSpan.FromMilliseconds(40);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Api}/conversations/{conversation}/messages")
            {
                Content = System.Net.Http.Json.JsonContent.Create(new { text = "Hola" }),
            };
            request.Headers.Add("X-CSRF-TOKEN", await QaSupport.CsrfTokenAsync(actors.A));
            using var response = await actors.A.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));

            // Con el proveedor todavía bloqueado ya llegaron las cabeceras, turn_start y al menos un ping.
            var seen = new List<string>();
            while (!(seen.Contains("event: turn_start") && seen.Contains(": ping")))
            {
                seen.Add((await reader.ReadLineAsync(timeout.Token))!);
            }

            gate.SetResult();
            while (await reader.ReadLineAsync(timeout.Token) is { } line)
            {
                seen.Add(line);
            }

            Assert.Equal("event: done", seen.Last(l => l.StartsWith("event: ", StringComparison.Ordinal)));
            Assert.Contains(seen, l => l.Contains("Hola de vuelta", StringComparison.Ordinal));
        }
        finally
        {
            SseWriter.PingInterval = original;
            gate.TrySetResult();
        }
    }

    [RequiresPostgresFact]
    public async Task Errors_before_the_stream_opens_are_plain_problems_and_a_foreign_conversation_is_a_404()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var mine = (await actors.A.CreateConversationAsync("all")).GetProperty("id").GetGuid();

        // Otra persona no puede escribir en mi conversación ni saber que existe.
        await actors.B.ConfigureAsync(NewKey());
        var foreign = await actors.B.SseAsync($"{Api}/conversations/{mine}/messages", new { text = "hola" });
        Assert.Equal(HttpStatusCode.NotFound, foreign.Status);
        Assert.Empty(foreign.Events);
        using var unknown = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{Guid.NewGuid()}/messages", new { text = "hola" });
        Assert.Equal("asistente.conversation.not_found", (await QaSupport.AssertProblemAsync(unknown, HttpStatusCode.NotFound)).GetProperty("code").GetString());

        using var empty = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{mine}/messages", new { text = "   " });
        Assert.Equal("asistente.message.empty", (await QaSupport.AssertProblemAsync(empty, HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        using var tooLong = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{mine}/messages", new { text = new string('a', 20_000) });
        Assert.Equal("asistente.message.too_long", (await QaSupport.AssertProblemAsync(tooLong, HttpStatusCode.BadRequest)).GetProperty("code").GetString());

        // Sin clave guardada no hay con qué responder.
        var other = (await actors.NoApps.CreateConversationAsync("all")).GetProperty("id").GetGuid();
        using var unconfigured = await QaSupport.SendAsync(actors.NoApps, HttpMethod.Post, $"{Api}/conversations/{other}/messages", new { text = "hola" });
        Assert.Equal("asistente.settings.not_configured", (await QaSupport.AssertProblemAsync(unconfigured, HttpStatusCode.Conflict)).GetProperty("code").GetString());
    }

    [RequiresPostgresFact]
    public async Task A_provider_failure_arrives_as_an_error_event_without_the_key_and_done_still_closes_the_stream()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        Providers.Script(key).Fail(new Pastel.Modules.Asistente.Providers.ProviderException("asistente.provider.rate_limited", "El proveedor pidió esperar un momento.", 12));
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        var reply = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Hola" });

        Assert.Equal(HttpStatusCode.OK, reply.Status);
        var error = reply.Of("error").Single();
        Assert.Equal("asistente.provider.rate_limited", error.GetProperty("code").GetString());
        Assert.Equal(12, error.GetProperty("retryAfterSeconds").GetInt32());
        Assert.Equal("error", reply.StopReason);
        Assert.Equal("done", reply.Names[^1]);
        Assert.DoesNotContain(key, string.Join('\n', reply.Events.Select(e => e.Data.GetRawText())), StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task A_permission_removed_in_the_middle_of_a_turn_is_noticed_by_the_next_call_and_the_next_step()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var key = NewKey();
        await actors.B.ConfigureAsync(key);
        var readOnly = await AsistenteActors.CreateRoleAsync(factory, "asistente.access", "brisa.access");
        var script = Providers.Script(key)
            .Calls(ScriptedChatClient.Call("a1", "brisa_list_tasks"))
            .Custom((_, _) => RevokeThenCreateAsync(actors, readOnly))
            .Text("No tengo permiso para crear tareas.");
        var conversation = (await actors.B.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        try
        {
            var reply = await actors.B.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Lista y crea una tarea" });

            // El permiso se retiró mientras el modelo pensaba: la llamada ya no pasa y el paso siguiente ni ofrece la herramienta.
            Assert.Equal(["ok", "denied"], reply.Of("tool_result").Select(r => r.GetProperty("outcome").GetString()!).ToArray());
            Assert.DoesNotContain(Catalog.Calls, c => c.Owner == actors.BId && c.Name == "brisa_create_task");
            Assert.DoesNotContain(Catalog.TasksOf(actors.BId), t => t.Title == "No debe existir");
            Assert.DoesNotContain("brisa_create_task", script.Requests[2].Options!.Tools!.Select(t => t.Name));
            Assert.Contains("brisa_list_tasks", script.Requests[2].Options!.Tools!.Select(t => t.Name));
            Assert.Equal("end", reply.StopReason);
        }
        finally
        {
            await AsistenteActors.SetRoleAsync(factory, actors.BId, actors.BrisaRoleId);
        }
    }

    private static async IAsyncEnumerable<Microsoft.Extensions.AI.ChatResponseUpdate> RevokeThenCreateAsync(AsistenteActors actors, Guid readOnlyRole)
    {
        await AsistenteActors.SetRoleAsync(actors.Factory, actors.BId, readOnlyRole);
        yield return new Microsoft.Extensions.AI.ChatResponseUpdate(
            Microsoft.Extensions.AI.ChatRole.Assistant, [ScriptedChatClient.Call("a2", "brisa_create_task", new { title = "No debe existir" })]);
    }

    private static async IAsyncEnumerable<Microsoft.Extensions.AI.ChatResponseUpdate> SlowAnswerAsync(Task gate)
    {
        await gate;
        yield return new Microsoft.Extensions.AI.ChatResponseUpdate(Microsoft.Extensions.AI.ChatRole.Assistant, "Hola de vuelta");
    }
}
