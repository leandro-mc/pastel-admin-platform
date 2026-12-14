using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Agents;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Providers;
using Xunit;

namespace Pastel.Modules.Asistente.Tests;

public sealed class MessageContentTests
{
    [Fact]
    public void Canonical_content_keeps_calls_and_the_opaque_provider_fields()
    {
        var call = new FunctionCallContent("call_1", "brisa_create_task", new Dictionary<string, object?> { ["title"] = "Comprar pan" })
        {
            AdditionalProperties = new AdditionalPropertiesDictionary { ["thoughtSignature"] = "firma-opaca-123" },
        };

        var json = MessageContent.Serialize([new TextContent("Voy a crearla."), call]);
        var back = MessageContent.Deserialize(json);

        Assert.Equal("Voy a crearla.", Assert.IsType<TextContent>(back[0]).Text);
        var restored = Assert.IsType<FunctionCallContent>(back[1]);
        Assert.Equal("call_1", restored.CallId);
        Assert.Equal("brisa_create_task", restored.Name);
        Assert.Equal("Comprar pan", ((JsonElement)restored.Arguments!["title"]!).GetString());
        Assert.Equal("firma-opaca-123", ((JsonElement)restored.AdditionalProperties!["thoughtSignature"]!).GetString());
    }

    [Fact]
    public void A_result_comes_back_as_plain_text_and_an_unreadable_row_does_not_break_the_conversation()
    {
        var json = MessageContent.Serialize([new FunctionResultContent("call_1", "{\"ok\":true}")]);
        var restored = Assert.IsType<FunctionResultContent>(Assert.Single(MessageContent.Deserialize(json)));

        Assert.Equal("{\"ok\":true}", MessageContent.ResultText(restored));
        Assert.Empty(MessageContent.Deserialize("esto no es json"));
    }
}

public sealed class ToolLabelTests
{
    [Theory]
    [InlineData("Crea una tarea y la devuelve. Basta el título.", "Crear una tarea")]
    [InlineData("Lista tus tareas, de la modificada hace más tiempo a la más reciente.", "Listar tus tareas")]
    [InlineData("REEMPLAZA los datos de una tarea no eliminada: envía todos los campos.", "Reemplazar los datos de una tarea no eliminada")]
    [InlineData("Elimina una tarea (borrado lógico).", "Eliminar una tarea")]
    [InlineData("Tu zona horaria (IANA) y el «hoy» actual.", "Tu zona horaria")]
    [InlineData("", "brisa_x")]
    public void Takes_the_first_clause_and_puts_known_verbs_in_the_infinitive(string description, string expected) =>
        Assert.Equal(expected, ToolLabels.FromDescription(description, "brisa_x"));

    [Fact]
    public void A_very_long_clause_is_cut_at_a_word()
    {
        var label = ToolLabels.FromDescription("Desconocido " + string.Join(' ', Enumerable.Repeat("palabra", 30)), "x");
        Assert.True(label.Length <= 61);
        Assert.EndsWith("…", label, StringComparison.Ordinal);
    }
}

public sealed class ArgumentsDisplayTests
{
    [Fact]
    public void Long_texts_and_lists_are_trimmed_for_display_only()
    {
        var json = JsonSerializer.Serialize(new { notes = new string('x', 500), items = Enumerable.Range(0, 30).ToArray(), title = "corto" });
        var shown = ArgumentsDisplay.From(json)!.AsObject();

        Assert.Equal(ArgumentsDisplay.MaxStringChars + 1, shown["notes"]!.GetValue<string>().Length);
        Assert.Equal(ArgumentsDisplay.MaxItems + 1, shown["items"]!.AsArray().Count);
        Assert.Equal("corto", shown["title"]!.GetValue<string>());
    }

    [Fact]
    public void Garbage_arguments_show_as_an_empty_object() =>
        Assert.Empty(ArgumentsDisplay.From("{no es json")!.AsObject());
}

public sealed class ToolDescriptorTests
{
    [Theory]
    [InlineData("{\"undoId\":\"abc\"}", "abc")]
    [InlineData("{\"task\":{\"id\":1,\"undoId\":\"deep\"}}", "deep")]
    [InlineData("{\"undoId\":null}", null)]
    [InlineData("{\"a\":{\"b\":{\"c\":{\"d\":{\"undoId\":\"too-deep\"}}}}}", null)]
    [InlineData("texto que no es json", null)]
    [InlineData("{\"imported\":3,\"batchId\":\"lote-1\"}", "lote-1")]
    public void Finds_the_undo_id_the_tool_returned(string result, string? expected) =>
        Assert.Equal(expected, ToolDescriptors.FindUndoId(result));

    [Theory]
    [InlineData("""{"type":"object","properties":{"undoId":{"type":"string","format":"uuid"}},"required":["undoId"]}""", "undoId")]
    [InlineData("""{"type":"object","properties":{"batchId":{"type":"string","format":"uuid"},"note":{"type":"string"}}}""", "batchId")]
    [InlineData("""{"type":"object","properties":{"batchId":{"type":"string"},"note":{"type":"string"}},"required":["batchId"]}""", "batchId")]
    [InlineData("""{"type":"object","properties":{"lote":{"type":"string"}}}""", "lote")]
    [InlineData("""{"type":"object","properties":{"a":{"type":"string"},"b":{"type":"string"}}}""", "undoId")]
    [InlineData("""{"type":"object"}""", "undoId")]
    public void The_undo_argument_is_the_only_guid_of_the_undo_tool(string schema, string expected) =>
        Assert.Equal(expected, ToolDescriptors.UndoArgumentName(System.Text.Json.JsonDocument.Parse(schema).RootElement));

    [Fact]
    public void An_unknown_tool_is_described_without_trusting_it()
    {
        var tool = ToolDescriptors.Describe("brisa_inventada", "{}", _ => null);
        Assert.False(tool.Known);
        Assert.False(tool.RequiresConfirmation);
        Assert.Equal("brisa", tool.Module);
    }
}

public sealed class ConversationLocksTests
{
    [Fact]
    public void Only_one_turn_per_conversation_and_it_is_released_on_dispose()
    {
        var locks = new ConversationLocks();
        var id = Guid.CreateVersion7();

        var first = locks.TryEnter(id);
        Assert.NotNull(first);
        Assert.Null(locks.TryEnter(id));
        Assert.NotNull(locks.TryEnter(Guid.CreateVersion7()));
        first.Dispose();
        first.Dispose();
        Assert.NotNull(locks.TryEnter(id));
    }
}

public sealed class UnavailableProviderTests
{
    [Fact]
    public async Task Without_the_providers_package_nothing_is_valid_and_use_fails_with_a_stable_code()
    {
        var factory = new UnavailableChatProviderFactory();

        Assert.Empty(factory.Providers);
        Assert.False(factory.IsValidProvider("openai"));
        Assert.True(factory.IsValidModel("gpt-4.1-mini"));
        Assert.False(factory.IsValidModel("../etc/passwd"));
        Assert.Equal("asistente.provider.unreachable", Assert.Throws<ProviderException>(() => factory.Create("openai", "m", "clave-123456")).Code);
        var models = await factory.ListModelsAsync("openai", "clave-123456", CancellationToken.None);
        Assert.Equal("asistente.provider.unreachable", models.Error.Code);
    }
}

public sealed class ConversationViewTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-14T12:00:00Z");
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly Guid Conversation = Guid.CreateVersion7();

    private static readonly FakeCatalog Catalog = new FakeCatalog().WithApp(
        "brisa", "Brisa", null,
        FakeCatalog.Tool("brisa", "brisa_set_task_completed", AgentScope.Write, "Marca una tarea como hecha.", undo: "brisa_undo_change"),
        FakeCatalog.Tool("brisa", "brisa_delete_task", AgentScope.Delete, "Elimina una tarea."));

    private static StoredMessage Row(int seq, string role, IEnumerable<AIContent> content, string? toolCallId = null, ToolMeta? meta = null, DateTimeOffset? undoUsed = null) => new()
    {
        OwnerId = Owner,
        ConversationId = Conversation,
        Seq = seq,
        Role = role,
        ContentJson = MessageContent.Serialize(content),
        ToolCallId = toolCallId,
        MetaJson = meta?.ToJson(),
        UndoUsedAt = undoUsed,
        CreatedAt = Now.AddSeconds(seq),
    };

    private static FunctionCallContent Call(string id, string name) => new(id, name, new Dictionary<string, object?> { ["taskId"] = "t1" });

    [Fact]
    public void The_assistant_rows_between_two_user_messages_form_one_message_with_text_and_tool_parts()
    {
        var rows = new List<StoredMessage>
        {
            Row(1, MessageRoles.User, [new TextContent("marca la tarea")]),
            Row(2, MessageRoles.Assistant, [new TextContent("Listo, la marco."), Call("c1", "brisa_set_task_completed")]),
            Row(3, MessageRoles.Tool, [new FunctionResultContent("c1", "{}")], "c1", new ToolMeta(ToolStatus.Ok, "Hecho", "undo-1")),
            Row(4, MessageRoles.Assistant, [new TextContent("Quedó hecha.")]),
        };

        var views = ConversationViewBuilder.Build(rows, [], Catalog.Find, Now);

        Assert.Equal(2, views.Count);
        Assert.Equal("user", views[0].Role);
        Assert.Equal(rows[1].Id, views[1].Id);
        var parts = views[1].Parts;
        Assert.Equal("Listo, la marco.", Assert.IsType<TextPartView>(parts[0]).Text);
        var tool = Assert.IsType<ToolPartView>(parts[1]);
        Assert.Equal((ToolStatus.Ok, "brisa", "write", true), (tool.Status, tool.Module, tool.Scope, tool.UndoAvailable));
        Assert.Equal("Marcar una tarea como hecha", tool.Label);
        Assert.Equal("Quedó hecha.", Assert.IsType<TextPartView>(parts[2]).Text);
    }

    [Fact]
    public void Undo_is_offered_only_while_unused_and_only_when_the_tool_declares_one()
    {
        FunctionCallContent[] calls = [Call("c1", "brisa_set_task_completed"), Call("c2", "brisa_set_task_completed"), Call("c3", "brisa_delete_task")];
        var rows = new List<StoredMessage>
        {
            Row(1, MessageRoles.Assistant, calls),
            Row(2, MessageRoles.Tool, [new FunctionResultContent("c1", "x")], "c1", new ToolMeta(ToolStatus.Ok, "", "u1")),
            Row(3, MessageRoles.Tool, [new FunctionResultContent("c2", "x")], "c2", new ToolMeta(ToolStatus.Ok, "", "u2"), undoUsed: Now),
            Row(4, MessageRoles.Tool, [new FunctionResultContent("c3", "x")], "c3", new ToolMeta(ToolStatus.Ok, "", "u3")),
        };

        var tools = ConversationViewBuilder.Build(rows, [], Catalog.Find, Now).Single().Parts.OfType<ToolPartView>().ToList();

        Assert.Equal([true, false, false], tools.Select(t => t.UndoAvailable));
    }

    [Fact]
    public void A_call_waiting_for_confirmation_shows_its_action_until_it_expires_then_becomes_expired()
    {
        var action = new PendingAction
        {
            OwnerId = Owner,
            ConversationId = Conversation,
            ToolCallId = "c1",
            ToolName = "brisa_delete_task",
            ArgumentsJson = "{\"taskId\":\"t1\"}",
            CreatedAt = Now,
            ExpiresAt = Now.AddMinutes(30),
        };
        var rows = new List<StoredMessage> { Row(1, MessageRoles.Assistant, [Call("c1", "brisa_delete_task")]) };

        var waiting = (ToolPartView)ConversationViewBuilder.Build(rows, [action], Catalog.Find, Now.AddMinutes(1)).Single().Parts.Single();
        var late = (ToolPartView)ConversationViewBuilder.Build(rows, [action], Catalog.Find, Now.AddMinutes(31)).Single().Parts.Single();

        Assert.Equal((ToolStatus.PendingConfirmation, action.Id), (waiting.Status, waiting.ActionId));
        Assert.Equal(action.ExpiresAt, waiting.ExpiresAt);
        Assert.Equal(ToolStatus.Expired, late.Status);
        Assert.Null(late.ExpiresAt);
        Assert.Single(ConversationViewBuilder.PendingViews([action], Catalog.Find, Now.AddMinutes(1)));
        Assert.Empty(ConversationViewBuilder.PendingViews([action], Catalog.Find, Now.AddMinutes(31)));
    }

    [Fact]
    public void A_call_without_result_or_action_is_shown_as_interrupted()
    {
        var rows = new List<StoredMessage> { Row(1, MessageRoles.Assistant, [Call("c1", "brisa_delete_task")]) };
        var tool = (ToolPartView)ConversationViewBuilder.Build(rows, [], Catalog.Find, Now).Single().Parts.Single();
        Assert.Equal(ToolStatus.Interrupted, tool.Status);
    }
}
