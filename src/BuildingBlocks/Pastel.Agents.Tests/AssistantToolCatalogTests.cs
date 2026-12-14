using System.Text.Json;
using Xunit;

namespace Pastel.Agents.Tests;

/// <summary>Metadatos, visibilidad y matriz de autorización del catálogo del asistente (deniega por defecto).</summary>
public sealed class AssistantToolCatalogTests
{
    private static readonly string[] AllDemo = ["demo"];

    private static JsonElement Args(object? value = null) => JsonSerializer.SerializeToElement(value ?? new { });

    private static async Task<string[]> VisibleAsync(CatalogHarness harness, params string[] modules) =>
        [.. (await harness.Catalog.VisibleToolsAsync(CatalogHarness.Person, modules, CancellationToken.None)).Select(t => t.Name)];

    [Fact]
    public void Each_tool_exposes_the_metadata_the_assistant_needs_and_hidden_ones_do_not_exist()
    {
        using var harness = new CatalogHarness();
        var catalog = harness.Catalog;

        var echo = catalog.Find("demo_echo")!;
        Assert.Equal("demo", echo.Module);
        Assert.Equal(AgentScope.Read, echo.Scope);
        Assert.False(echo.Heavy);
        Assert.False(echo.RequiresConfirmation);
        Assert.Null(echo.Permission);
        Assert.Null(echo.UndoTool);
        Assert.Equal("Devuelve el texto recibido.", echo.Description);

        var order = catalog.Find("demo_create_order")!;
        Assert.Equal(AgentScope.Write, order.Scope);
        Assert.Equal(Demo.Orders, order.Permission);
        Assert.False(order.RequiresConfirmation);

        var edit = catalog.Find("demo_edit_item")!;
        Assert.True(edit.RequiresConfirmation, "Una acción de alto impacto exige confirmación aunque no elimine.");
        Assert.Equal("demo_undo", edit.UndoTool);

        var delete = catalog.Find("demo_delete_item")!;
        Assert.Equal(AgentScope.Delete, delete.Scope);
        Assert.True(delete.RequiresConfirmation, "Todo lo de nivel «eliminar» exige confirmación.");

        Assert.True(catalog.Find("demo_heavy_report")!.Heavy);
        Assert.Null(catalog.Find("demo_hidden"));
        Assert.Null(catalog.Find("demo_nope"));
        Assert.Equal(["demo"], catalog.Modules.Select(m => m.Code));
    }

    [Fact]
    public void The_input_schema_is_the_one_mcp_serves_without_services_or_cancellation_tokens()
    {
        using var harness = new CatalogHarness();
        var schema = harness.Catalog.Find("demo_echo")!.InputSchema;

        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.Equal(["text", "times", "priority"], schema.GetProperty("properties").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["text"], schema.GetProperty("required").EnumerateArray().Select(n => n.GetString()));
        Assert.Equal("Texto a devolver.", schema.GetProperty("properties").GetProperty("text").GetProperty("description").GetString());

        var withService = harness.Catalog.Find("demo_with_service")!.InputSchema;
        Assert.Equal(["value"], withService.GetProperty("properties").EnumerateObject().Select(p => p.Name));

        var order = harness.Catalog.Find("demo_create_order")!.InputSchema.GetProperty("properties").GetProperty("order");
        Assert.True(order.ToString().Contains("customer", StringComparison.Ordinal) && order.ToString().Contains("lines", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_the_app_access_nothing_is_accessible_even_with_write_permissions()
    {
        using var harness = new CatalogHarness(null, Demo.Items, Demo.Orders);

        Assert.Empty(await harness.Catalog.AccessibleModulesAsync(CatalogHarness.Person, CancellationToken.None));
        Assert.Empty(await VisibleAsync(harness, "demo"));
        var result = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_create_order", Args(new { order = new { customer = "A", lines = Array.Empty<object>() } }), false, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Denied, result.Outcome);
        Assert.Equal("agents.permission.missing", result.ErrorCode);
        Assert.Empty(harness.Probe.Calls);
    }

    [Fact]
    public async Task Visibility_follows_the_exact_permission_of_each_tool_and_the_requested_apps()
    {
        using var reader = new CatalogHarness(null, Demo.Access);
        Assert.Equal(["demo"], (await reader.Catalog.AccessibleModulesAsync(CatalogHarness.Person, CancellationToken.None)).Select(m => m.Code));
        Assert.Equal(
            ["demo_boom", "demo_echo", "demo_fail", "demo_file", "demo_heavy_report", "demo_plain_text", "demo_second_permission", "demo_slow", "demo_static", "demo_who", "demo_with_service"],
            await VisibleAsync(reader, "demo"));

        using var orders = new CatalogHarness(null, Demo.Access, Demo.Orders);
        var ordersTools = await VisibleAsync(orders, "demo");
        Assert.Contains("demo_create_order", ordersTools);
        Assert.DoesNotContain("demo_edit_item", ordersTools);
        Assert.DoesNotContain("demo_delete_item", ordersTools);

        using var items = new CatalogHarness(null, Demo.Access, Demo.Items);
        var itemsTools = await VisibleAsync(items, "demo");
        Assert.Contains("demo_edit_item", itemsTools);
        Assert.Contains("demo_undo", itemsTools);
        Assert.Contains("demo_delete_item", itemsTools);
        Assert.DoesNotContain("demo_create_order", itemsTools);

        Assert.Empty(await VisibleAsync(items, "other"));
        Assert.Empty(await VisibleAsync(items));
        Assert.Equal(await VisibleAsync(items, "demo"), await VisibleAsync(items, "demo", "demo", "other"));
        Assert.DoesNotContain("demo_hidden", await VisibleAsync(items, "demo"));
    }

    [Fact]
    public async Task The_visible_list_is_sorted_by_name_so_the_prompt_prefix_is_stable()
    {
        using var harness = new CatalogHarness(null, Demo.Access, Demo.Items, Demo.Orders);
        var names = await VisibleAsync(harness, "demo");
        Assert.Equal([.. names.Order(StringComparer.Ordinal)], names);
    }

    [Fact]
    public async Task A_permission_taken_away_between_calls_denies_the_next_call_without_running_it()
    {
        using var harness = new CatalogHarness(null, Demo.Access, Demo.Items);
        var first = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_undo", Args(new { undoId = Guid.NewGuid() }), false, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Ok, first.Outcome);

        harness.Permissions.Granted.Remove(Demo.Items);
        var second = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_undo", Args(new { undoId = Guid.NewGuid() }), false, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Denied, second.Outcome);
        Assert.Equal("agents.permission.missing", second.ErrorCode);
        Assert.Equal(["undo"], harness.Probe.Calls);
    }

    [Fact]
    public async Task Hidden_and_unknown_tools_answer_unknown_and_never_run()
    {
        using var harness = new CatalogHarness(null, Demo.Access, Demo.Items, Demo.Orders);

        foreach (var name in new[] { "demo_hidden", "demo_nope", string.Empty, "DEMO_ECHO" })
        {
            var result = await harness.Catalog.InvokeAsync(CatalogHarness.Person, name, Args(), true, harness.Request, CancellationToken.None);
            Assert.Equal(AssistantToolOutcome.Unknown, result.Outcome);
        }

        Assert.Empty(harness.Probe.Calls);
    }

    [Fact]
    public async Task Delete_and_high_impact_tools_are_denied_without_confirmation_and_run_once_with_it()
    {
        using var harness = new CatalogHarness(null, Demo.Access, Demo.Items);
        var args = Args(new { id = Guid.NewGuid() });

        foreach (var name in new[] { "demo_delete_item", "demo_edit_item" })
        {
            var refused = await harness.Catalog.InvokeAsync(CatalogHarness.Person, name, args, false, harness.Request, CancellationToken.None);
            Assert.Equal(AssistantToolOutcome.Denied, refused.Outcome);
            Assert.Equal("assistant.confirmation_required", refused.ErrorCode);
        }

        Assert.Empty(harness.Probe.Calls);

        var deleted = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_delete_item", args, true, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Ok, deleted.Outcome);
        Assert.Equal(["delete_item"], harness.Probe.Calls);

        // Una escritura común no pide confirmación.
        var undo = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_undo", Args(new { undoId = Guid.NewGuid() }), false, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Ok, undo.Outcome);
    }

    [Fact]
    public async Task The_missing_permission_is_reported_before_the_missing_confirmation()
    {
        using var harness = new CatalogHarness(null, Demo.Access);
        var result = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_delete_item", Args(new { id = Guid.NewGuid() }), false, harness.Request, CancellationToken.None);
        Assert.Equal("agents.permission.missing", result.ErrorCode);
    }

    [Fact]
    public async Task A_different_or_missing_person_is_denied_for_listing_and_for_running()
    {
        using var harness = new CatalogHarness(null, Demo.Access, Demo.Items, Demo.Orders);
        var other = Guid.NewGuid();

        Assert.Empty(await harness.Catalog.AccessibleModulesAsync(other, CancellationToken.None));
        Assert.Empty(await harness.Catalog.VisibleToolsAsync(other, AllDemo, CancellationToken.None));
        Assert.Empty(await harness.Catalog.VisibleToolsAsync(Guid.Empty, AllDemo, CancellationToken.None));

        var asOther = await harness.Catalog.InvokeAsync(other, "demo_echo", Args(new { text = "x" }), true, harness.Request, CancellationToken.None);
        Assert.Equal((AssistantToolOutcome.Denied, "assistant.identity_mismatch"), (asOther.Outcome, asOther.ErrorCode));

        var empty = await harness.Catalog.InvokeAsync(Guid.Empty, "demo_echo", Args(new { text = "x" }), true, harness.Request, CancellationToken.None);
        Assert.Equal("assistant.identity_mismatch", empty.ErrorCode);

        using var anonymous = harness.NewRequest(null);
        var noSession = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_echo", Args(new { text = "x" }), true, anonymous.ServiceProvider, CancellationToken.None);
        Assert.Equal("assistant.identity_mismatch", noSession.ErrorCode);

        using var someoneElse = harness.NewRequest(other);
        var wrongSession = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_echo", Args(new { text = "x" }), true, someoneElse.ServiceProvider, CancellationToken.None);
        Assert.Equal("assistant.identity_mismatch", wrongSession.ErrorCode);

        // Ni siquiera «desconocida» se confunde con la identidad: lo que no existe se dice primero.
        var unknown = await harness.Catalog.InvokeAsync(other, "demo_nope", Args(), true, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Unknown, unknown.Outcome);
        Assert.Empty(harness.Probe.Calls);
    }

    [Fact]
    public async Task Each_request_runs_the_tool_as_the_person_of_that_request()
    {
        using var harness = new CatalogHarness(null, Demo.Access);
        var second = Guid.NewGuid();
        using var other = harness.NewRequest(second);

        var mine = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_who", Args(), false, harness.Request, CancellationToken.None);
        var theirs = await harness.Catalog.InvokeAsync(second, "demo_who", Args(), false, other.ServiceProvider, CancellationToken.None);

        Assert.Contains(CatalogHarness.Person.ToString(), mine.Text, StringComparison.Ordinal);
        Assert.Contains(second.ToString(), theirs.Text, StringComparison.Ordinal);
    }
}
