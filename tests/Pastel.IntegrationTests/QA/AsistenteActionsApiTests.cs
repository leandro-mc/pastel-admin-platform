using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>Confirmaciones del Asistente por HTTP real: eliminar exige un clic, se decide una sola vez, solo su dueño, y los permisos se revisan al ejecutar.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteActionsApiTests(AsistenteApiFactory factory) : IClassFixture<AsistenteApiFactory>
{
    private const string Api = "/api/asistente";

    private FakeAppState Catalog => factory.Services.GetRequiredService<FakeAppState>();

    private FakeProviderFactory Providers => factory.Services.GetRequiredService<FakeProviderFactory>();

    private static string NewKey() => "clave-act-" + Guid.NewGuid().ToString("N");

    /// <summary>Deja a la persona con una tarea y una confirmación de eliminarla esperando; devuelve la conversación, la acción y la tarea.</summary>
    private async Task<(Guid Conversation, Guid Action, string TaskId, ScriptedChatClient Script, SseReply Reply)> PendingDeleteAsync(HttpClient client, Guid owner, string title)
    {
        var key = NewKey();
        await client.ConfigureAsync(key);
        var task = new FakeAppState.FakeTask { Title = title };
        Catalog.TasksOf(owner).Add(task);
        var script = Providers.Script(key).Calls(ScriptedChatClient.Call("d1", "brisa_delete_task", new { taskId = task.Id, confirmed = true }));
        var conversation = (await client.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        var reply = await client.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = $"Elimina la tarea {title}" });
        Assert.Equal("pending_confirmation", reply.StopReason);
        return (conversation, reply.Of("confirmation_required").Single().GetProperty("actionId").GetGuid(), task.Id, script, reply);
    }

    [RequiresPostgresFact]
    public async Task Deleting_waits_for_a_click_then_approving_runs_the_stored_arguments_once_and_the_turn_continues()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, script, first) = await PendingDeleteAsync(actors.A, actors.AId, "Vieja " + Guid.NewGuid().ToString("N")[..6]);

        // Nada se ejecutó todavía; la tarjeta sobrevive a recargar y trae cuándo vence.
        Assert.DoesNotContain(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task");
        Assert.Contains(Catalog.TasksOf(actors.AId), t => t.Id == taskId);
        Assert.Equal(1, first.Events[^1].Data.GetProperty("pendingActions").GetInt32());
        using var before = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var beforeJson = await before.JsonAsync(HttpStatusCode.OK);
        Assert.Equal(1, beforeJson.GetProperty("pendingActions").GetArrayLength());
        var waiting = beforeJson.GetProperty("messages")[1].GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("type").GetString() == "tool");
        Assert.Equal("pending_confirmation", waiting.GetProperty("status").GetString());
        Assert.True(DateTimeOffset.TryParse(waiting.GetProperty("expiresAt").GetString(), out _));
        var assistantMessageId = beforeJson.GetProperty("messages")[1].GetProperty("id").GetGuid();

        script.Text("Listo, eliminé la tarea.");
        var decided = await actors.A.SseAsync($"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });

        Assert.Equal(HttpStatusCode.OK, decided.Status);
        Assert.Equal(["turn_start", "tool_result", "action_resolved", "text_delta", "done"], decided.Names);
        Assert.Equal(assistantMessageId, decided.Events[0].Data.GetProperty("messageId").GetGuid());
        Assert.Equal("ok", decided.Of("tool_result").Single().GetProperty("outcome").GetString());
        Assert.Equal("end", decided.StopReason);
        Assert.Single(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task" && c.Confirmed);
        Assert.DoesNotContain(Catalog.TasksOf(actors.AId), t => t.Id == taskId);

        // Una segunda decisión sobre la misma acción no ejecuta nada.
        using var again = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });
        Assert.Equal("asistente.action.already_decided", (await QaSupport.AssertProblemAsync(again, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        Assert.Single(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task");

        using var after = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var afterJson = await after.JsonAsync(HttpStatusCode.OK);
        Assert.Equal(0, afterJson.GetProperty("pendingActions").GetArrayLength());
        var done = afterJson.GetProperty("messages")[1].GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("type").GetString() == "tool");
        Assert.Equal("ok", done.GetProperty("status").GetString());
        Assert.False(done.TryGetProperty("expiresAt", out var expires) && expires.ValueKind == JsonValueKind.String);
    }

    [RequiresPostgresFact]
    public async Task Two_simultaneous_approvals_run_the_tool_exactly_once()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, script, _) = await PendingDeleteAsync(actors.A, actors.AId, "Doble clic " + Guid.NewGuid().ToString("N")[..6]);
        script.Text("Listo.");
        var path = $"{Api}/conversations/{conversation}/actions/{action}/decision";

        // Un solo token CSRF para las dos peticiones: pedirlo en paralelo con la misma cookie las invalidaría entre sí.
        var token = await QaSupport.CsrfTokenAsync(actors.A);
        async Task<HttpStatusCode> ApproveAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = System.Net.Http.Json.JsonContent.Create(new { decision = "approve" }) };
            request.Headers.Add("X-CSRF-TOKEN", token);
            using var response = await actors.A.SendAsync(request);
            await response.Content.ReadAsStringAsync();
            return response.StatusCode;
        }

        var statuses = await Task.WhenAll(ApproveAsync(), ApproveAsync());

        // Uno ejecuta; el otro choca con el turno en curso o con la decisión ya tomada (409): nunca se ejecuta dos veces.
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], statuses.Order().ToArray());
        Assert.Single(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task");
        Assert.DoesNotContain(Catalog.TasksOf(actors.AId), t => t.Id == taskId);
    }

    [RequiresPostgresFact]
    public async Task Rejecting_never_runs_the_tool_and_tells_the_model_the_person_cancelled()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, script, _) = await PendingDeleteAsync(actors.A, actors.AId, "Conservar " + Guid.NewGuid().ToString("N")[..6]);
        script.Text("Entendido, no la eliminé.");

        var decided = await actors.A.SseAsync($"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "reject" });

        Assert.Equal("reject", decided.Of("action_resolved").Single().GetProperty("decision").GetString());
        Assert.Equal("end", decided.StopReason);
        Assert.DoesNotContain(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task");
        Assert.Contains(Catalog.TasksOf(actors.AId), t => t.Id == taskId);
        var seen = string.Join('\n', script.Requests[^1].Messages.SelectMany(m => m.Contents).OfType<Microsoft.Extensions.AI.FunctionResultContent>().Select(r => r.Result?.ToString()));
        Assert.Contains("canceló", seen, StringComparison.Ordinal);
        using var detail = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var part = (await detail.JsonAsync(HttpStatusCode.OK)).GetProperty("messages")[1].GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("type").GetString() == "tool");
        Assert.Equal("rejected", part.GetProperty("status").GetString());
    }

    [RequiresPostgresFact]
    public async Task Another_person_cannot_see_or_decide_a_confirmation_and_bad_requests_change_nothing()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, _, _) = await PendingDeleteAsync(actors.A, actors.AId, "Ajena " + Guid.NewGuid().ToString("N")[..6]);
        await actors.B.ConfigureAsync(NewKey());
        var bConversation = (await actors.B.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        async Task<string> CodeAsync(HttpClient who, Guid conversationId, Guid actionId, object body, HttpStatusCode status)
        {
            using var response = await QaSupport.SendAsync(who, HttpMethod.Post, $"{Api}/conversations/{conversationId}/actions/{actionId}/decision", body);
            return (await QaSupport.AssertProblemAsync(response, status)).GetProperty("code").GetString()!;
        }

        // B no puede decidir la acción de A: ni con la conversación de A ni con la suya propia.
        Assert.Equal("asistente.conversation.not_found", await CodeAsync(actors.B, conversation, action, new { decision = "approve" }, HttpStatusCode.NotFound));
        Assert.Equal("asistente.action.not_found", await CodeAsync(actors.B, bConversation, action, new { decision = "approve" }, HttpStatusCode.NotFound));
        // A tampoco la puede aplicar desde otra de sus conversaciones, ni inventar una.
        var other = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        Assert.Equal("asistente.action.not_found", await CodeAsync(actors.A, other, action, new { decision = "approve" }, HttpStatusCode.NotFound));
        Assert.Equal("asistente.action.not_found", await CodeAsync(actors.A, conversation, Guid.NewGuid(), new { decision = "approve" }, HttpStatusCode.NotFound));
        // La decisión es solo «approve» o «reject»; el cliente no manda argumentos.
        Assert.Equal("asistente.action.decision_invalid", await CodeAsync(actors.A, conversation, action, new { decision = "ejecutar" }, HttpStatusCode.BadRequest));
        Assert.Equal("asistente.action.decision_invalid", await CodeAsync(actors.A, conversation, action, new { }, HttpStatusCode.BadRequest));

        Assert.DoesNotContain(Catalog.Calls, c => c.Name == "brisa_delete_task");
        Assert.Contains(Catalog.TasksOf(actors.AId), t => t.Id == taskId);
        using var db = factory.Services.CreateScope();
        var stored = await db.ServiceProvider.GetRequiredService<AsistenteDbContext>().PendingActions.AsNoTracking().SingleAsync(a => a.Id == action);
        Assert.Equal(ActionStatuses.Pending, stored.Status);
    }

    [RequiresPostgresFact]
    public async Task A_permission_removed_before_confirming_denies_the_action_and_nothing_is_deleted()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, script, _) = await PendingDeleteAsync(actors.B, actors.BId, "Sin permiso " + Guid.NewGuid().ToString("N")[..6]);
        script.Text("No tengo permiso para eso.");
        var readOnly = await AsistenteActors.CreateRoleAsync(factory, "asistente.access", "brisa.access");
        await AsistenteActors.SetRoleAsync(factory, actors.BId, readOnly);
        try
        {
            var decided = await actors.B.SseAsync($"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });

            Assert.Equal("denied", decided.Of("tool_result").Single().GetProperty("outcome").GetString());
            Assert.Equal("done", decided.Names[^1]);
            Assert.DoesNotContain(Catalog.Calls, c => c.Owner == actors.BId && c.Name == "brisa_delete_task");
            Assert.Contains(Catalog.TasksOf(actors.BId), t => t.Id == taskId);
        }
        finally
        {
            await AsistenteActors.SetRoleAsync(factory, actors.BId, actors.BrisaRoleId);
        }
    }

    [RequiresPostgresFact]
    public async Task An_expired_confirmation_cannot_be_approved_and_the_next_message_closes_it_without_running_it()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, script, _) = await PendingDeleteAsync(actors.A, actors.AId, "Vencida " + Guid.NewGuid().ToString("N")[..6]);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AsistenteDbContext>().PendingActions.Where(a => a.Id == action)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        using var late = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });
        Assert.Equal("asistente.action.expired", (await QaSupport.AssertProblemAsync(late, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        script.Text("Dime de nuevo qué quieres.");
        var next = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Hola otra vez" });

        Assert.Equal("expired", next.Of("action_resolved").Single().GetProperty("decision").GetString());
        Assert.Equal("end", next.StopReason);
        Assert.DoesNotContain(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task");
        Assert.Contains(Catalog.TasksOf(actors.AId), t => t.Id == taskId);
        using var detail = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var part = (await detail.JsonAsync(HttpStatusCode.OK)).GetProperty("messages")[1].GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("type").GetString() == "tool");
        Assert.Equal("expired", part.GetProperty("status").GetString());
    }

    [RequiresPostgresFact]
    public async Task Writing_a_new_message_cancels_the_open_confirmation_instead_of_leaving_it_to_run_later()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, action, taskId, script, _) = await PendingDeleteAsync(actors.A, actors.AId, "Cambié de idea " + Guid.NewGuid().ToString("N")[..6]);
        script.Text("De acuerdo.");

        var next = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Mejor déjala" });

        Assert.Equal("reject", next.Of("action_resolved").Single().GetProperty("decision").GetString());
        using var late = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });
        Assert.Equal("asistente.action.already_decided", (await QaSupport.AssertProblemAsync(late, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        Assert.DoesNotContain(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_delete_task");
        Assert.Contains(Catalog.TasksOf(actors.AId), t => t.Id == taskId);
    }
}
