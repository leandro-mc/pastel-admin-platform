using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Agora.Domain;
using Pastel.Modules.Agora.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>Host del Asistente con el catálogo REAL (las herramientas de verdad de las cinco apps); solo el proveedor de IA es un guion.</summary>
public sealed class AsistenteRealCatalogFactory : AsistenteApiFactory
{
    protected override bool UseFakeCatalog => false;
}

/// <summary>
/// Prueba de humo de punta a punta: chat → motor → catálogo real → handlers reales de Brisa → PostgreSQL. Comprueba que lo que el núcleo y el puente
/// prueban por separado funciona unido: escribir directo, eliminar solo tras la confirmación, deshacer, aislamiento entre personas y permisos vigentes.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteRealCatalogTests(AsistenteRealCatalogFactory factory) : IClassFixture<AsistenteRealCatalogFactory>
{
    private const string Api = "/api/asistente";

    private FakeProviderFactory Providers => factory.Services.GetRequiredService<FakeProviderFactory>();

    private static string NewKey() => "clave-real-" + Guid.NewGuid().ToString("N");

    private static string? ResultOf(IReadOnlyList<ChatMessage> messages, string callId) =>
        messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().LastOrDefault(r => r.CallId == callId)?.Result?.ToString();

    private static string? IdOf(string? json)
    {
        if (json is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return Find(document.RootElement);

        static string? Find(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Name.Equals("id", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                    {
                        return property.Value.GetString();
                    }
                }

                foreach (var property in element.EnumerateObject())
                {
                    if (Find(property.Value) is { } nested)
                    {
                        return nested;
                    }
                }
            }

            return null;
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> DeleteCreatedTask(IReadOnlyList<ChatMessage> messages, Action<string?> seenList)
    {
        seenList(ResultOf(messages, "l1"));
        yield return new ChatResponseUpdate(
            ChatRole.Assistant, [ScriptedChatClient.Call("d1", "brisa_delete_task", new { taskId = IdOf(ResultOf(messages, "c1")) })]);
        await Task.Yield();
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> CaptureThenSay(string? value, Action<string?> sink, string text)
    {
        sink(value);
        yield return new ChatResponseUpdate(ChatRole.Assistant, text);
        await Task.Yield();
    }

    /// <summary>Un turno en el que el modelo lista las tareas y dice lo que vio: devuelve el texto real que la herramienta le entregó.</summary>
    private async Task<string?> ListedByAsync(HttpClient client, string callId)
    {
        var key = NewKey();
        await client.ConfigureAsync(key);
        string? seen = null;
        Providers.Script(key)
            .Calls(ScriptedChatClient.Call(callId, "brisa_list_tasks", new { pageSize = 100 }))
            .Custom((_, messages) => CaptureThenSay(ResultOf(messages, callId), text => seen = text, "Listo."));
        var conversation = (await client.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        var reply = await client.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Lista mis tareas" });
        Assert.Equal(HttpStatusCode.OK, reply.Status);
        Assert.Equal("end", reply.StopReason);
        return seen;
    }

    [RequiresPostgresFact]
    public async Task Real_brisa_tools_create_directly_delete_only_after_a_click_and_undo_restores_the_task()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var title = "Humo " + Guid.NewGuid().ToString("N")[..8];
        string? seenWhileCreating = null;
        string? seenAfterDelete = null;
        var script = Providers.Script(key)
            .Calls(ScriptedChatClient.Call("c1", "brisa_create_task", new { title }))
            .Calls(ScriptedChatClient.Call("l1", "brisa_list_tasks", new { pageSize = 100 }))
            .Custom((_, messages) => DeleteCreatedTask(messages, text => seenWhileCreating = text));
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();

        var first = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = $"Crea la tarea {title} y elimínala" });

        // Crear y listar corrieron directo con las herramientas reales; eliminar quedó esperando el clic.
        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal("pending_confirmation", first.StopReason);
        Assert.Equal(["ok", "ok"], first.Of("tool_result").Select(r => r.GetProperty("outcome").GetString()!));
        Assert.Contains(title, seenWhileCreating);
        var action = first.Of("confirmation_required").Single().GetProperty("actionId").GetGuid();

        // Otra persona no ve esa tarea (aislamiento con los handlers reales).
        Assert.DoesNotContain(title, await ListedByAsync(actors.B, "lb"));

        // La acción pendiente sigue ahí (listar con otra conversación no la toca); se aprueba y el turno continúa con el resultado real.
        script.Calls(ScriptedChatClient.Call("l2", "brisa_list_tasks", new { pageSize = 100 }))
            .Custom((_, messages) => CaptureThenSay(ResultOf(messages, "l2"), text => seenAfterDelete = text, "Listo, la eliminé."));
        var decided = await actors.A.SseAsync($"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });

        Assert.Equal(HttpStatusCode.OK, decided.Status);
        Assert.Equal("end", decided.StopReason);
        var deleted = decided.Of("tool_result").First();
        Assert.Equal("ok", deleted.GetProperty("outcome").GetString());
        Assert.True(deleted.GetProperty("undoAvailable").GetBoolean());
        Assert.DoesNotContain(title, seenAfterDelete);

        // Deshacer restaura la tarea.
        using var undo = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{Api}/conversations/{conversation}/tool-calls/d1/undo");
        Assert.Equal("ok", (await undo.JsonAsync(HttpStatusCode.OK)).GetProperty("outcome").GetString());
        Assert.Contains(title, await ListedByAsync(actors.A, "lc"));
    }

    [RequiresPostgresFact]
    public async Task Real_agora_article_deletion_waits_for_a_click_rejecting_keeps_the_piece_and_approving_deletes_it_with_no_undo()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var role = await AsistenteActors.CreateRoleAsync(factory, "asistente.access", "agora.access", "agora.content.manage", "agora.content.delete");
        var articleId = await SeedArchivedPieceAsync();
        var script = Providers.Script(key).Calls(ScriptedChatClient.Call("d1", "agora_delete_article", new { articleId }));
        try
        {
            await AsistenteActors.SetRoleAsync(factory, actors.AId, role);
            var conversation = (await actors.A.CreateConversationAsync("agora")).GetProperty("id").GetGuid();

            // El modelo la pide: queda esperando el clic y no se borra nada.
            var first = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Elimina esa pieza" });
            Assert.Equal(HttpStatusCode.OK, first.Status);
            Assert.Equal("pending_confirmation", first.StopReason);
            var rejected = first.Of("confirmation_required").Single().GetProperty("actionId").GetGuid();
            Assert.True(await PieceExistsAsync(articleId));

            // Rechazar no la ejecuta: la pieza sigue ahí.
            script.Text("Entendido, no la eliminé.");
            var refused = await actors.A.SseAsync($"{Api}/conversations/{conversation}/actions/{rejected}/decision", new { decision = "reject" });
            Assert.Equal("reject", refused.Of("action_resolved").Single().GetProperty("decision").GetString());
            Assert.True(await PieceExistsAsync(articleId));

            // Aprobar la ejecuta con los argumentos guardados; no ofrece «deshacer» porque no hay forma de recuperarla.
            script.Calls(ScriptedChatClient.Call("d2", "agora_delete_article", new { articleId }));
            var again = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Sí, elimínala" });
            Assert.Equal("pending_confirmation", again.StopReason);
            Assert.True(await PieceExistsAsync(articleId));
            var action = again.Of("confirmation_required").Single().GetProperty("actionId").GetGuid();
            script.Text("Listo, la eliminé.");
            var approved = await actors.A.SseAsync($"{Api}/conversations/{conversation}/actions/{action}/decision", new { decision = "approve" });

            Assert.Equal("end", approved.StopReason);
            var result = approved.Of("tool_result").First();
            Assert.Equal("ok", result.GetProperty("outcome").GetString());
            Assert.False(result.GetProperty("undoAvailable").GetBoolean());
            Assert.False(await PieceExistsAsync(articleId));
        }
        finally
        {
            await AsistenteActors.SetRoleAsync(factory, actors.AId, actors.BrisaRoleId);
        }
    }

    private async Task<Guid> SeedArchivedPieceAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgoraDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Slug = $"asistente-{suffix}", Name = $"Asistente {suffix}" };
        var now = DateTimeOffset.UtcNow;
        var article = new Article
        {
            Slug = $"archivada-{suffix}",
            Title = $"Pieza archivada {suffix}",
            Summary = "Resumen de prueba.",
            Status = ArticleStatus.Archived,
            CategoryId = category.Id,
            AuthorUserId = Guid.NewGuid(),
            AuthorName = "Autoría de prueba",
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Categories.Add(category);
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        return article.Id;
    }

    private async Task<bool> PieceExistsAsync(Guid articleId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AgoraDbContext>().Articles.AnyAsync(a => a.Id == articleId);
    }

    [RequiresPostgresFact]
    public async Task A_person_who_loses_brisa_access_cannot_use_its_tools_even_in_an_existing_conversation()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var onlyAssistant = await AsistenteActors.CreateRoleAsync(factory, "asistente.access");
        Providers.Script(key).Calls(ScriptedChatClient.Call("r1", "brisa_list_tasks", new { })).Text("No pude.");
        var conversation = (await actors.A.CreateConversationAsync("all")).GetProperty("id").GetGuid();
        try
        {
            await AsistenteActors.SetRoleAsync(factory, actors.AId, onlyAssistant);
            var reply = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Lista mis tareas" });

            Assert.Equal(HttpStatusCode.OK, reply.Status);
            Assert.DoesNotContain(reply.Of("tool_result"), r => r.GetProperty("outcome").GetString() == "ok");
        }
        finally
        {
            await AsistenteActors.SetRoleAsync(factory, actors.AId, actors.BrisaRoleId);
        }
    }
}
