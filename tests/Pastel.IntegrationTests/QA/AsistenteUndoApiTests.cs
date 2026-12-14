using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Chat;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>«Deshacer» por HTTP real: usa el id que devolvió la herramienta, un solo uso, solo su dueño y con los permisos vigentes.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteUndoApiTests(AsistenteApiFactory factory) : IClassFixture<AsistenteApiFactory>
{
    private const string Api = "/api/asistente";

    private FakeAppState Catalog => factory.Services.GetRequiredService<FakeAppState>();

    private FakeProviderFactory Providers => factory.Services.GetRequiredService<FakeProviderFactory>();

    private static string NewKey() => "clave-undo-" + Guid.NewGuid().ToString("N");

    private async Task<(Guid Conversation, FakeAppState.FakeTask Task, ScriptedChatClient Script)> CompletedTaskAsync(HttpClient client, Guid owner)
    {
        var key = NewKey();
        await client.ConfigureAsync(key);
        var task = new FakeAppState.FakeTask { Title = "Pendiente " + Guid.NewGuid().ToString("N")[..6] };
        Catalog.TasksOf(owner).Add(task);
        var script = Providers.Script(key)
            .Calls(ScriptedChatClient.Call("u1", "brisa_set_task_completed", new { taskId = task.Id, completed = true }))
            .Text("Marqué la tarea como hecha.");
        var conversation = (await client.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        var reply = await client.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Marca la tarea como hecha" });
        Assert.True(reply.Of("tool_result").Single().GetProperty("undoAvailable").GetBoolean());
        Assert.True(task.Completed);
        return (conversation, task, script);
    }

    private static async Task<JsonElement> UndoAsync(HttpClient client, Guid conversation, string callId, HttpStatusCode expected)
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, $"{Api}/conversations/{conversation}/tool-calls/{callId}/undo");
        return expected == HttpStatusCode.OK ? await response.JsonAsync(expected) : await QaSupport.AssertProblemAsync(response, expected);
    }

    [RequiresPostgresFact]
    public async Task Undo_runs_the_undo_tool_with_the_returned_id_once_and_the_model_learns_about_it()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, task, script) = await CompletedTaskAsync(actors.A, actors.AId);

        using var before = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var part = (await before.JsonAsync(HttpStatusCode.OK)).GetProperty("messages")[1].GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("type").GetString() == "tool");
        Assert.True(part.GetProperty("undoAvailable").GetBoolean());

        var undone = await UndoAsync(actors.A, conversation, "u1", HttpStatusCode.OK);

        Assert.Equal("ok", undone.GetProperty("outcome").GetString());
        Assert.False(task.Completed);
        Assert.Contains(Catalog.Calls, c => c.Owner == actors.AId && c.Name == "brisa_undo_change" && c.Confirmed);
        using var after = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var partAfter = (await after.JsonAsync(HttpStatusCode.OK)).GetProperty("messages")[1].GetProperty("parts").EnumerateArray().Single(p => p.GetProperty("type").GetString() == "tool");
        Assert.False(partAfter.GetProperty("undoAvailable").GetBoolean());

        // Un segundo intento no ejecuta nada más.
        var again = await UndoAsync(actors.A, conversation, "u1", HttpStatusCode.Conflict);
        Assert.Equal("asistente.undo.used", again.GetProperty("code").GetString());
        Assert.Single(Catalog.Calls, c => c.Name == "brisa_undo_change");

        // Y el modelo se entera en el siguiente turno de que ese cambio ya no rige.
        script.Text("Entendido.");
        await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "¿Qué pasó con la tarea?" });
        var seen = string.Join('\n', script.Requests[^1].Messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Select(r => r.Result?.ToString()));
        Assert.Contains("deshizo este cambio", seen, StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task Undo_is_only_for_the_owner_the_known_call_and_calls_that_offer_it()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, task, _) = await CompletedTaskAsync(actors.A, actors.AId);
        await actors.B.ConfigureAsync(NewKey());
        var bConversation = (await actors.B.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        Assert.Equal("asistente.conversation.not_found", (await UndoAsync(actors.B, conversation, "u1", HttpStatusCode.NotFound)).GetProperty("code").GetString());
        Assert.Equal("asistente.tool_call.not_found", (await UndoAsync(actors.B, bConversation, "u1", HttpStatusCode.NotFound)).GetProperty("code").GetString());
        Assert.Equal("asistente.tool_call.not_found", (await UndoAsync(actors.A, conversation, "no-existe", HttpStatusCode.NotFound)).GetProperty("code").GetString());
        Assert.True(task.Completed);
        Assert.DoesNotContain(Catalog.Calls, c => c.Name == "brisa_undo_change");

        // Una llamada que no devolvió nada que deshacer no ofrece deshacer.
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        Providers.Script(key).Calls(ScriptedChatClient.Call("n1", "brisa_create_task", new { title = "Sin deshacer" })).Text("Creada.");
        var other = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        await actors.A.SseAsync($"{Api}/conversations/{other}/messages", new { text = "Crea una tarea" });
        Assert.Equal("asistente.undo.unavailable", (await UndoAsync(actors.A, other, "n1", HttpStatusCode.Conflict)).GetProperty("code").GetString());
    }

    [RequiresPostgresFact]
    public async Task Undo_is_denied_without_the_permission_and_stays_available_for_when_it_returns()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        Catalog.Reset();
        var (conversation, task, _) = await CompletedTaskAsync(actors.B, actors.BId);
        var readOnly = await AsistenteActors.CreateRoleAsync(factory, "asistente.access", "brisa.access");
        await AsistenteActors.SetRoleAsync(factory, actors.BId, readOnly);
        try
        {
            var denied = await UndoAsync(actors.B, conversation, "u1", HttpStatusCode.OK);
            Assert.Equal("denied", denied.GetProperty("outcome").GetString());
            Assert.True(task.Completed);
            Assert.DoesNotContain(Catalog.Calls, c => c.Name == "brisa_undo_change");
        }
        finally
        {
            await AsistenteActors.SetRoleAsync(factory, actors.BId, actors.BrisaRoleId);
        }

        var retried = await UndoAsync(actors.B, conversation, "u1", HttpStatusCode.OK);
        Assert.Equal("ok", retried.GetProperty("outcome").GetString());
        Assert.False(task.Completed);
    }
}
