using System.Text.Json;
using Xunit;

namespace Pastel.Agents.Tests;

/// <summary>Enlace de argumentos, normalización de resultados y errores sin fugas al ejecutar una herramienta dentro del proceso.</summary>
public sealed class AssistantToolInvocationTests
{
    private static JsonElement Args(object? value = null) => JsonSerializer.SerializeToElement(value ?? new { });

    private static Task<AssistantToolResult> RunAsync(CatalogHarness harness, string tool, JsonElement arguments, bool confirmed = false, CancellationToken ct = default) =>
        harness.Catalog.InvokeAsync(CatalogHarness.Person, tool, arguments, confirmed, harness.Request, ct);

    private static CatalogHarness Everything() => new(null, Demo.Access, Demo.Items, Demo.Orders);

    [Fact]
    public async Task Primitive_arguments_bind_with_defaults_nullable_values_and_enums()
    {
        using var harness = Everything();

        var minimal = await RunAsync(harness, "demo_echo", Args(new { text = "hola" }));
        Assert.Equal(AssistantToolOutcome.Ok, minimal.Outcome);
        using (var doc = JsonDocument.Parse(minimal.Text))
        {
            Assert.Equal("hola", doc.RootElement.GetProperty("text").GetString());
            Assert.False(doc.RootElement.TryGetProperty("times", out _));
            Assert.Equal((int)Priority.Low, doc.RootElement.GetProperty("priority").GetInt32());
        }

        var full = await RunAsync(harness, "demo_echo", Args(new { text = "adiós", times = 3, priority = "High", ignored = "se ignora" }));
        Assert.Equal(AssistantToolOutcome.Ok, full.Outcome);
        using var fullDoc = JsonDocument.Parse(full.Text);
        Assert.Equal(3, fullDoc.RootElement.GetProperty("times").GetInt32());
        Assert.Equal((int)Priority.High, fullDoc.RootElement.GetProperty("priority").GetInt32());
    }

    [Fact]
    public async Task Complex_arguments_bind_nested_objects_lists_and_dates()
    {
        using var harness = Everything();
        var result = await RunAsync(harness, "demo_create_order", Args(new
        {
            order = new
            {
                customer = "Ana",
                lines = new[] { new { product = "Pan", quantity = 2 }, new { product = "Miel", quantity = 5 } },
                deliverOn = "2026-12-24T10:00:00+00:00",
            },
        }));

        Assert.Equal(AssistantToolOutcome.Ok, result.Outcome);
        using var doc = JsonDocument.Parse(result.Text);
        Assert.Equal("Ana", doc.RootElement.GetProperty("customer").GetString());
        Assert.Equal(7, doc.RootElement.GetProperty("units").GetInt32());
        Assert.Contains("2026-12-24", doc.RootElement.GetProperty("deliverOn").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undefined_or_null_arguments_count_as_an_empty_object_and_other_shapes_are_rejected()
    {
        using var harness = Everything();

        Assert.Equal(AssistantToolOutcome.Ok, (await RunAsync(harness, "demo_heavy_report", default)).Outcome);
        Assert.Equal(AssistantToolOutcome.Ok, (await RunAsync(harness, "demo_heavy_report", JsonSerializer.SerializeToElement<object?>(null))).Outcome);

        foreach (var shape in new object[] { new[] { 1, 2 }, "texto", 7, true })
        {
            var result = await RunAsync(harness, "demo_heavy_report", Args(shape));
            Assert.Equal((AssistantToolOutcome.Error, "assistant.tool.invalid_arguments"), (result.Outcome, result.ErrorCode));
        }
    }

    [Fact]
    public async Task Invalid_arguments_name_the_parameters_without_echoing_values_and_the_tool_never_runs()
    {
        using var harness = Everything();

        var missing = await RunAsync(harness, "demo_echo", Args());
        Assert.Equal((AssistantToolOutcome.Error, "assistant.tool.invalid_arguments"), (missing.Outcome, missing.ErrorCode));
        Assert.Contains("«text»", missing.Text, StringComparison.Ordinal);
        Assert.Contains("falta", missing.Text, StringComparison.Ordinal);

        var wrongType = await RunAsync(harness, "demo_echo", Args(new { text = "ok", times = "SECRETO-123", priority = "Medium" }));
        Assert.Equal("assistant.tool.invalid_arguments", wrongType.ErrorCode);
        Assert.Contains("«times»", wrongType.Text, StringComparison.Ordinal);
        Assert.Contains("«priority»", wrongType.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRETO-123", wrongType.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Medium", wrongType.Text, StringComparison.Ordinal);

        var badGuid = await RunAsync(harness, "demo_undo", Args(new { undoId = "no-es-un-guid" }));
        Assert.Contains("«undoId»", badGuid.Text, StringComparison.Ordinal);

        var badNull = await RunAsync(harness, "demo_undo", Args(new { undoId = (string?)null }));
        Assert.Equal("assistant.tool.invalid_arguments", badNull.ErrorCode);

        var badOrder = await RunAsync(harness, "demo_create_order", Args(new { order = new { customer = "A", lines = "no son renglones" } }));
        Assert.Contains("«order»", badOrder.Text, StringComparison.Ordinal);

        foreach (var text in new[] { missing.Text, wrongType.Text, badGuid.Text, badNull.Text, badOrder.Text })
        {
            Assert.DoesNotContain("System.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        }

        Assert.Empty(harness.Probe.Calls);
    }

    [Fact]
    public async Task A_tool_exception_returns_a_generic_error_and_only_the_log_keeps_the_detail_without_arguments()
    {
        using var harness = Everything();
        var result = await RunAsync(harness, "demo_boom", Args(new { secret = "VALOR-DEL-ARGUMENTO" }));

        Assert.Equal((AssistantToolOutcome.Error, "assistant.tool.failed"), (result.Outcome, result.ErrorCode));
        foreach (var leak in new[] { "Npgsql", "hunter2", "Handler.cs", "VALOR-DEL-ARGUMENTO", "InvalidOperation", "   at ", "db.interno" })
        {
            Assert.DoesNotContain(leak, result.Text, StringComparison.Ordinal);
        }

        Assert.Contains(harness.Log.Entries, e => e.StartsWith("Error: ", StringComparison.Ordinal) && e.Contains("demo_boom", StringComparison.Ordinal));
        Assert.Contains(harness.Log.Exceptions, e => e.ToString().Contains("hunter2", StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Log.Entries, e => e.Contains("VALOR-DEL-ARGUMENTO", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Business_errors_keep_their_stable_code_and_a_permission_denied_by_the_tool_counts_as_denied()
    {
        using var harness = Everything();

        var fail = await RunAsync(harness, "demo_fail", Args());
        Assert.Equal((AssistantToolOutcome.Error, "demo.item.not_found"), (fail.Outcome, fail.ErrorCode));
        using var failDoc = JsonDocument.Parse(fail.Text);
        Assert.Equal("No existe ese artículo.", failDoc.RootElement.GetProperty("error").GetProperty("message").GetString());

        var second = await RunAsync(harness, "demo_second_permission", Args());
        Assert.Equal((AssistantToolOutcome.Denied, "agents.permission.missing"), (second.Outcome, second.ErrorCode));
    }

    [Fact]
    public async Task Results_are_normalized_to_text_and_binary_blocks_never_reach_the_model()
    {
        using var harness = Everything();

        var file = await RunAsync(harness, "demo_file", Args());
        Assert.Equal(AssistantToolOutcome.Ok, file.Outcome);
        Assert.Contains("informe.pdf", file.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("AQIDBA", file.Text, StringComparison.Ordinal); // Los bytes (1, 2, 3, 4) en base64.

        var plain = await RunAsync(harness, "demo_plain_text", Args());
        Assert.Equal(new AssistantToolResult(AssistantToolOutcome.Ok, "hola"), plain);

        var fromStatic = await RunAsync(harness, "demo_static", Args());
        Assert.Contains("fromStatic", fromStatic.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Services_are_injected_from_the_request_and_stay_out_of_the_schema()
    {
        using var harness = Everything();
        var result = await RunAsync(harness, "demo_with_service", Args(new { value = "x" }));

        Assert.Equal(AssistantToolOutcome.Ok, result.Outcome);
        using var doc = JsonDocument.Parse(result.Text);
        Assert.True(doc.RootElement.GetProperty("sameProbe").GetBoolean());
    }

    [Fact]
    public async Task Cancelling_the_token_cancels_the_call_instead_of_reporting_a_failure()
    {
        using var harness = Everything();
        using var cts = new CancellationTokenSource();
        var running = RunAsync(harness, "demo_slow", Args(), ct: cts.Token);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(harness, "demo_slow", Args(), ct: new CancellationToken(canceled: true)));
    }
}
