using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>Ajustes, alcances y conversaciones del Asistente por HTTP real contra PostgreSQL: permisos, CSRF, aislamiento y la clave de solo escritura.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteSettingsApiTests(AsistenteApiFactory factory) : IClassFixture<AsistenteApiFactory>
{
    private const string Api = "/api/asistente";

    [RequiresPostgresFact]
    public async Task Anonymous_gets_401_and_a_person_without_asistente_access_gets_403_on_every_route()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        using var anonymous = AsistenteActors.NewClient(factory);
        var id = Guid.NewGuid();
        (HttpMethod Method, string Path, object? Body)[] routes =
        [
            (HttpMethod.Get, "/settings", null), (HttpMethod.Put, "/settings", new { provider = "openai", model = "m", apiKey = "clave-123456" }),
            (HttpMethod.Delete, "/settings/key", null), (HttpMethod.Post, "/settings/models", new { provider = "openai" }),
            (HttpMethod.Get, "/scopes", null), (HttpMethod.Get, "/conversations", null), (HttpMethod.Post, "/conversations", new { scope = "all" }),
            (HttpMethod.Get, $"/conversations/{id}", null), (HttpMethod.Patch, $"/conversations/{id}", new { title = "x" }),
            (HttpMethod.Delete, $"/conversations/{id}", null), (HttpMethod.Post, $"/conversations/{id}/messages", new { text = "hola" }),
            (HttpMethod.Post, $"/conversations/{id}/actions/{id}/decision", new { decision = "approve" }),
            (HttpMethod.Post, $"/conversations/{id}/tool-calls/c1/undo", null),
        ];

        foreach (var (method, path, body) in routes)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, method, Api + path, body));
            Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(actors.NoAssistant, method, Api + path, body));
        }
    }

    [RequiresPostgresFact]
    public async Task Writes_without_the_csrf_header_are_rejected_before_anything_changes()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        (HttpMethod Method, string Path, object? Body)[] writes =
        [
            (HttpMethod.Put, "/settings", new { provider = "openai", model = "gpt-4.1-mini", apiKey = "clave-sin-csrf-123" }),
            (HttpMethod.Post, "/conversations", new { scope = "all" }),
            (HttpMethod.Post, $"/conversations/{Guid.NewGuid()}/messages", new { text = "hola" }),
            (HttpMethod.Post, $"/conversations/{Guid.NewGuid()}/actions/{Guid.NewGuid()}/decision", new { decision = "approve" }),
            (HttpMethod.Post, $"/conversations/{Guid.NewGuid()}/tool-calls/c1/undo", null),
        ];

        foreach (var (method, path, body) in writes)
        {
            using var request = new HttpRequestMessage(method, Api + path) { Content = System.Net.Http.Json.JsonContent.Create(body) };
            using var response = await actors.A.SendAsync(request);
            await QaSupport.AssertProblemAsync(response, HttpStatusCode.Forbidden);
        }
    }

    [RequiresPostgresFact]
    public async Task The_key_is_write_only_encrypted_at_rest_and_kept_when_omitted_for_the_same_provider()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = "sk-secreta-" + Guid.NewGuid().ToString("N");

        using var first = await QaSupport.SendAsync(actors.A, HttpMethod.Put, Api + "/settings", new { provider = "openai", model = "gpt-4.1-mini", apiKey = key });
        var text = await first.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.DoesNotContain(key, text, StringComparison.Ordinal);
        using var saved = JsonDocument.Parse(text);
        Assert.True(saved.RootElement.GetProperty("configured").GetBoolean());
        Assert.True(saved.RootElement.GetProperty("hasKey").GetBoolean());
        Assert.False(saved.RootElement.TryGetProperty("apiKey", out _));
        Assert.Equal(3, saved.RootElement.GetProperty("providers").GetArrayLength());

        // En la base solo hay texto cifrado, atado a esa persona.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsistenteDbContext>();
            var stored = await db.Settings.AsNoTracking().SingleAsync(s => s.OwnerId == actors.AId);
            Assert.DoesNotContain(key, stored.ProtectedKey!, StringComparison.Ordinal);
            Assert.NotEqual(key, stored.ProtectedKey);
        }

        // Cambiar solo el modelo conserva la clave; cambiar de proveedor sin clave nueva la exige.
        using var sameProvider = await QaSupport.SendAsync(actors.A, HttpMethod.Put, Api + "/settings", new { provider = "openai", model = "gpt-4.1" });
        Assert.True((await sameProvider.JsonAsync(HttpStatusCode.OK)).GetProperty("hasKey").GetBoolean());
        using var otherProvider = await QaSupport.SendAsync(actors.A, HttpMethod.Put, Api + "/settings", new { provider = "gemini", model = "gemini-2.5-flash" });
        Assert.Equal("asistente.settings.key_required", (await QaSupport.AssertProblemAsync(otherProvider, HttpStatusCode.BadRequest)).GetProperty("code").GetString());

        using var get = await actors.A.GetAsync(Api + "/settings");
        var body = await get.Content.ReadAsStringAsync();
        Assert.DoesNotContain(key, body, StringComparison.Ordinal);
        Assert.Contains("\"model\":\"gpt-4.1\"", body, StringComparison.Ordinal);

        // Borrar la clave deja la configuración incompleta; otra persona no se entera.
        using var deleted = await QaSupport.SendAsync(actors.A, HttpMethod.Delete, Api + "/settings/key");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var after = await actors.A.GetAsync(Api + "/settings");
        var afterJson = await after.JsonAsync(HttpStatusCode.OK);
        Assert.False(afterJson.GetProperty("configured").GetBoolean());
        Assert.False(afterJson.GetProperty("hasKey").GetBoolean());
        using var other = await actors.B.GetAsync(Api + "/settings");
        Assert.False((await other.JsonAsync(HttpStatusCode.OK)).GetProperty("hasKey").GetBoolean());
    }

    [RequiresPostgresFact]
    public async Task Invalid_provider_model_and_keys_are_rejected_with_stable_codes()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        async Task<string> CodeAsync(object body)
        {
            using var response = await QaSupport.SendAsync(actors.NoApps, HttpMethod.Put, Api + "/settings", body);
            return (await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest)).GetProperty("code").GetString()!;
        }

        Assert.Equal("asistente.settings.provider_invalid", await CodeAsync(new { provider = "otro", model = "m", apiKey = "clave-123456" }));
        Assert.Equal("asistente.settings.model_invalid", await CodeAsync(new { provider = "openai", model = "../../etc", apiKey = "clave-123456" }));
        Assert.Equal("asistente.settings.model_invalid", await CodeAsync(new { provider = "openai", model = "a:b", apiKey = "clave-123456" }));
        Assert.Equal("asistente.settings.key_required", await CodeAsync(new { provider = "openai", model = "gpt-4.1-mini" }));
        Assert.Equal("asistente.settings.key_required", await CodeAsync(new { provider = "openai", model = "gpt-4.1-mini", apiKey = "con espacios dentro" }));
        Assert.Equal("asistente.settings.key_required", await CodeAsync(new { provider = "openai", model = "gpt-4.1-mini", apiKey = "x\r\nInjected: 1" }));
    }

    [RequiresPostgresFact]
    public async Task Testing_the_key_lists_models_and_a_provider_failure_is_a_clean_502_without_the_key()
    {
        var actors = await AsistenteActors.ForAsync(factory);

        using var good = await QaSupport.SendAsync(actors.B, HttpMethod.Post, Api + "/settings/models", new { provider = "openai", apiKey = "buena-clave-123456" });
        var models = (await good.JsonAsync(HttpStatusCode.OK)).GetProperty("models");
        Assert.Equal("modelo-uno", models[0].GetProperty("id").GetString());

        using var bad = await QaSupport.SendAsync(actors.B, HttpMethod.Post, Api + "/settings/models", new { provider = "openai", apiKey = "mala-clave-123456" });
        var problem = await QaSupport.AssertProblemAsync(bad, HttpStatusCode.BadGateway);
        Assert.Equal("asistente.provider.unauthorized", problem.GetProperty("code").GetString());
        Assert.DoesNotContain("mala-clave-123456", problem.GetRawText(), StringComparison.Ordinal);

        // Sin clave propia ni guardada, no hay con qué probar.
        using var none = await QaSupport.SendAsync(actors.NoApps, HttpMethod.Post, Api + "/settings/models", new { provider = "openai" });
        Assert.Equal("asistente.settings.key_required", (await QaSupport.AssertProblemAsync(none, HttpStatusCode.BadRequest)).GetProperty("code").GetString());
    }

    [RequiresPostgresFact]
    public async Task Scopes_list_only_the_apps_the_person_can_use()
    {
        var actors = await AsistenteActors.ForAsync(factory);

        using var a = await actors.A.GetAsync(Api + "/scopes");
        var apps = (await a.JsonAsync(HttpStatusCode.OK)).GetProperty("apps");
        Assert.Equal("brisa", Assert.Single(apps.EnumerateArray()).GetProperty("code").GetString());

        using var none = await actors.NoApps.GetAsync(Api + "/scopes");
        Assert.Equal(0, (await none.JsonAsync(HttpStatusCode.OK)).GetProperty("apps").GetArrayLength());
    }

    [RequiresPostgresFact]
    public async Task Conversations_can_be_created_listed_renamed_and_deleted_only_by_their_owner()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var created = await actors.A.CreateConversationAsync("brisa");
        var id = created.GetProperty("id").GetString()!;
        Assert.Equal("brisa", created.GetProperty("scope").GetString());
        Assert.Equal(0, created.GetProperty("pendingActions").GetInt32());

        using var list = await actors.A.GetAsync($"{Api}/conversations?scope=brisa");
        var listed = await list.JsonAsync(HttpStatusCode.OK);
        Assert.Contains(listed.GetProperty("items").EnumerateArray(), c => c.GetProperty("id").GetString() == id);

        using var rename = await QaSupport.SendAsync(actors.A, HttpMethod.Patch, $"{Api}/conversations/{id}", new { title = "  Mis pendientes  " });
        Assert.Equal("Mis pendientes", (await rename.JsonAsync(HttpStatusCode.OK)).GetProperty("title").GetString());
        foreach (var bad in new[] { "", "   ", new string('x', 81), "con\nsalto" })
        {
            using var invalid = await QaSupport.SendAsync(actors.A, HttpMethod.Patch, $"{Api}/conversations/{id}", new { title = bad });
            Assert.Equal("asistente.conversation.title_invalid", (await QaSupport.AssertProblemAsync(invalid, HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        }

        // La persona B no la ve, no la lee, no la renombra ni la borra (404), y no figura en su lista.
        using var otherGet = await actors.B.GetAsync($"{Api}/conversations/{id}");
        await QaSupport.AssertProblemAsync(otherGet, HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.B, HttpMethod.Patch, $"{Api}/conversations/{id}", new { title = "robada" }));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.B, HttpMethod.Delete, $"{Api}/conversations/{id}"));
        using var otherList = await actors.B.GetAsync($"{Api}/conversations");
        Assert.DoesNotContain(id, await otherList.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NoContent, await QaSupport.StatusOfAsync(actors.A, HttpMethod.Delete, $"{Api}/conversations/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.A, HttpMethod.Delete, $"{Api}/conversations/{id}"));
    }

    [RequiresPostgresFact]
    public async Task A_scope_must_be_all_or_an_app_the_person_can_access()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        foreach (var scope in new[] { "cosecha", "no-existe", "", "brisa/../x" })
        {
            using var response = await QaSupport.SendAsync(actors.NoApps, HttpMethod.Post, Api + "/conversations", new { scope });
            var code = (await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest)).GetProperty("code").GetString();
            Assert.Equal("asistente.scope.invalid", code);
        }

        using var brisa = await QaSupport.SendAsync(actors.NoApps, HttpMethod.Post, Api + "/conversations", new { scope = "brisa" });
        await QaSupport.AssertProblemAsync(brisa, HttpStatusCode.BadRequest);
    }

    [RequiresPostgresFact]
    public async Task Listing_is_paged_newest_first_and_purges_what_exceeds_the_retention()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var old = Guid.CreateVersion7();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsistenteDbContext>();
            var stale = DateTimeOffset.UtcNow.AddDays(-91);
            db.Conversations.Add(new Conversation { OwnerId = actors.AId, Id = old, Scope = "all", Title = "Vieja", CreatedAt = stale, UpdatedAt = stale });
            db.Messages.Add(new StoredMessage { OwnerId = actors.AId, ConversationId = old, Seq = 1, Role = MessageRoles.User, ContentJson = MessageContent.Text("antigua"), CreatedAt = stale });
            await db.SaveChangesAsync();
        }

        for (var i = 0; i < 3; i++)
        {
            await actors.A.CreateConversationAsync();
        }

        using var page = await actors.A.GetAsync($"{Api}/conversations?page=1&pageSize=2");
        var first = await page.JsonAsync(HttpStatusCode.OK);
        Assert.Equal(2, first.GetProperty("items").GetArrayLength());
        Assert.True(first.GetProperty("total").GetInt32() >= 3);
        var dates = first.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("updatedAt").GetDateTimeOffset()).ToList();
        Assert.Equal(dates.OrderByDescending(d => d), dates);
        Assert.DoesNotContain(first.GetProperty("items").EnumerateArray(), c => c.GetProperty("id").GetString() == old.ToString());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsistenteDbContext>();
            Assert.False(await db.Conversations.AnyAsync(c => c.Id == old));
            Assert.False(await db.Messages.AnyAsync(m => m.ConversationId == old));
        }
    }

    [RequiresPostgresFact]
    public async Task The_conversation_cap_is_enforced_with_409()
    {
        await using var limited = new AsistenteApiFactory(new Dictionary<string, string?> { ["Asistente:MaxConversations"] = "2" });
        var actors = await AsistenteActors.ForAsync(limited);

        await actors.A.CreateConversationAsync();
        await actors.A.CreateConversationAsync();
        using var third = await QaSupport.SendAsync(actors.A, HttpMethod.Post, Api + "/conversations", new { scope = "all" });
        Assert.Equal("asistente.conversation.too_many", (await QaSupport.AssertProblemAsync(third, HttpStatusCode.Conflict)).GetProperty("code").GetString());
    }
}
