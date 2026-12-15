using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>El resultado guardado de una herramienta (para «Ver datos»): solo su dueño, solo en su conversación, y el resumen de la tarjeta nunca es un volcado de JSON.</summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AsistenteToolResultApiTests(AsistenteApiFactory factory) : IClassFixture<AsistenteApiFactory>
{
    private const string Api = "/api/asistente";

    private FakeProviderFactory Providers => factory.Services.GetRequiredService<FakeProviderFactory>();

    private static string NewKey() => "clave-result-" + Guid.NewGuid().ToString("N");

    [RequiresPostgresFact]
    public async Task The_stored_result_is_served_to_its_owner_only_and_the_card_summary_is_not_json()
    {
        var actors = await AsistenteActors.ForAsync(factory);
        var key = NewKey();
        await actors.A.ConfigureAsync(key);
        var title = "Dato " + Guid.NewGuid().ToString("N")[..8];
        Providers.Script(key)
            .Calls(ScriptedChatClient.Call("c1", "brisa_create_task", new { title }))
            .Calls(ScriptedChatClient.Call("l1", "brisa_list_tasks", new { }))
            .Text("Listo.");
        var conversation = (await actors.A.CreateConversationAsync("brisa")).GetProperty("id").GetGuid();
        var reply = await actors.A.SseAsync($"{Api}/conversations/{conversation}/messages", new { text = "Crea y lista" });
        Assert.Equal("end", reply.StopReason);

        // La persona dueña lee el resultado tal cual lo devolvió la herramienta.
        using var mine = await actors.A.GetAsync($"{Api}/conversations/{conversation}/tool-calls/l1");
        var result = await mine.JsonAsync(HttpStatusCode.OK);
        Assert.Equal("l1", result.GetProperty("toolCallId").GetString());
        Assert.False(result.GetProperty("truncated").GetBoolean());
        Assert.Contains(title, result.GetProperty("result").GetString());

        // La tarjeta de la conversación resume la lista en una línea; lo creado no vuelca nada.
        using var detail = await actors.A.GetAsync($"{Api}/conversations/{conversation}");
        var parts = (await detail.JsonAsync(HttpStatusCode.OK)).GetProperty("messages")[1].GetProperty("parts")
            .EnumerateArray().Where(p => p.GetProperty("type").GetString() == "tool").ToList();
        Assert.Equal("", parts.Single(p => p.GetProperty("toolCallId").GetString() == "c1").GetProperty("summary").GetString());
        Assert.Matches(@"^\d+ elementos?\.$", parts.Single(p => p.GetProperty("toolCallId").GetString() == "l1").GetProperty("summary").GetString());

        // Otra persona no ve la conversación ni, por tanto, sus datos; y una llamada que no existe tampoco.
        using var foreign = await actors.B.GetAsync($"{Api}/conversations/{conversation}/tool-calls/l1");
        await QaSupport.AssertProblemAsync(foreign, HttpStatusCode.NotFound);
        using var unknown = await actors.A.GetAsync($"{Api}/conversations/{conversation}/tool-calls/no-existe");
        await QaSupport.AssertProblemAsync(unknown, HttpStatusCode.NotFound);

        // Sin sesión: 401.
        using var anonymous = QaSupport.NewClient(factory);
        using var denied = await anonymous.GetAsync($"{Api}/conversations/{conversation}/tool-calls/l1");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }
}
