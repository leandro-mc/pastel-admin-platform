using Pastel.Agents;
using Pastel.Modules.Asistente.Chat;
using Xunit;

namespace Pastel.Modules.Asistente.Tests;

/// <summary>El resumen de una herramienta es una línea para la persona: nunca un volcado de JSON (eso se abre ordenado con «Ver datos»).</summary>
public sealed class SummaryTests
{
    private static string Ok(string text) => ToolRunner.Summarize(new AssistantToolResult(AssistantToolOutcome.Ok, text));

    [Theory]
    [InlineData("""{"items":[{"id":"1"},{"id":"2"},{"id":"3"}],"totalCount":3}""", "3 elementos.")]
    [InlineData("""{"items":[{"id":"1"}],"totalCount":40,"page":1}""", "1 de 40 elementos.")]
    [InlineData("""{"items":[],"totalCount":0}""", "Sin resultados.")]
    [InlineData("""[{"id":"1"},{"id":"2"}]""", "2 elementos.")]
    [InlineData("""[{"id":"1"}]""", "1 elemento.")]
    public void A_json_list_is_summarised_by_how_many_items_it_has(string json, string expected) => Assert.Equal(expected, Ok(json));

    [Theory]
    [InlineData("""{"id":"01a2","title":"Pagar luz","completed":false}""")]
    [InlineData("""{"today":"2026-12-14","shipments":[]}""")]
    public void A_json_object_that_is_not_a_list_has_no_summary_so_nothing_is_dumped(string json) => Assert.Equal(string.Empty, Ok(json));

    [Fact]
    public void Plain_text_keeps_its_beginning_and_a_cut_json_is_treated_as_text()
    {
        Assert.Equal("Se activó la app Huella.", Ok("Se activó la app Huella."));
        Assert.StartsWith("{\"items\":[{\"id\"", Ok("""{"items":[{"id":"1","title":"corta"""));
    }

    [Fact]
    public void An_error_shows_its_message_not_the_envelope()
    {
        var error = new AssistantToolResult(
            AssistantToolOutcome.Error, """{"error":{"code":"brisa.task.not_found","message":"No encontramos esa tarea."}}""", "brisa.task.not_found");
        Assert.Equal("No encontramos esa tarea.", ToolRunner.Summarize(error));
    }
}
