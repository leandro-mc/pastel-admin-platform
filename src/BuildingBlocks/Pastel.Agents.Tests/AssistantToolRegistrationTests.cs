using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Pastel.Agents.Tests;

/// <summary>Registro y validación del catálogo: nombres únicos y válidos, herramientas que no pueden ejecutarse aquí, subconjuntos de apps.</summary>
public sealed class AssistantToolRegistrationTests
{
    private static AssistantToolSet BuildSet(params Type[] toolTypes) =>
        new([.. toolTypes.Select(t => new AgentToolSource(t, Demo.Definition))], new ServiceCollection().BuildServiceProvider(), NullLogger<AssistantToolSet>.Instance);

    [Fact]
    public void A_name_repeated_across_classes_or_inside_one_stops_the_registration()
    {
        var services = new ServiceCollection().AddAgentTools<DemoTools>(Demo.Definition);
        var across = Assert.Throws<InvalidOperationException>(() => services.AddAgentTools<DuplicateNameTools>(Demo.Definition));
        Assert.Contains("demo_echo", across.Message, StringComparison.Ordinal);

        var within = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAgentTools<RepeatedInClassTools>(Demo.Definition));
        Assert.Contains("demo_same", within.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Registering_the_same_class_twice_is_not_a_repeated_name()
    {
        var services = new ServiceCollection().AddAgentTools<DemoTools>(Demo.Definition);
        services.AddAgentTools<DemoTools>(Demo.Definition);
        Assert.Equal(2, services.Count(d => d.ServiceType == typeof(AgentToolSource)));
    }

    [Fact]
    public void The_set_itself_also_rejects_repeated_names_even_if_the_registration_was_bypassed()
    {
        var error = Assert.Throws<InvalidOperationException>(() => BuildSet(typeof(DemoTools), typeof(DuplicateNameTools)));
        Assert.Contains("demo_echo", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(SpaceInNameTools))]
    [InlineData(typeof(LongNameTools))]
    [InlineData(typeof(UnnamedTools))]
    public void A_tool_name_must_be_explicit_and_match_the_provider_naming_rule(Type tools)
    {
        var error = Assert.Throws<InvalidOperationException>(() => AgentToolDiscovery.Declared(tools, Demo.Definition));
        Assert.Contains("nombre MCP", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("brisa_create_task", true)]
    [InlineData("a", true)]
    [InlineData("A-b_9", true)]
    [InlineData("", false)]
    [InlineData("con espacio", false)]
    [InlineData("punto.no", false)]
    [InlineData("acentó", false)]
    [InlineData("salto\n", false)]
    public void Valid_names_use_letters_digits_underscore_and_dash(string name, bool valid) =>
        Assert.Equal(valid, AgentToolDiscovery.IsValidName(name));

    [Fact]
    public void A_tool_that_needs_the_mcp_server_context_is_reported_and_not_offered()
    {
        var set = BuildSet(typeof(ServerBoundTools));
        Assert.Empty(set.Tools);
        Assert.Empty(set.Modules);
        var reason = Assert.Single(set.Unsupported);
        Assert.StartsWith("demo_server_bound:", reason, StringComparison.Ordinal);
        Assert.Null(set.Find("demo_server_bound"));
    }

    [Fact]
    public void An_undo_tool_must_exist_and_be_visible_to_the_assistant()
    {
        var missing = Assert.Throws<InvalidOperationException>(() => BuildSet(typeof(BrokenUndoTools)));
        Assert.Contains("demo_does_not_exist", missing.Message, StringComparison.Ordinal);

        var hidden = Assert.Throws<InvalidOperationException>(() => BuildSet(typeof(HiddenUndoTools)));
        Assert.Contains("demo_hidden_undo", hidden.Message, StringComparison.Ordinal);

        Assert.NotNull(BuildSet(typeof(DemoTools)).Find("demo_edit_item"));
    }

    [Fact]
    public async Task With_no_app_registered_the_catalog_exists_and_is_empty()
    {
        using var harness = new CatalogHarness(_ => { }, Demo.Access);

        Assert.Empty(harness.Catalog.Modules);
        Assert.Empty(await harness.Catalog.AccessibleModulesAsync(CatalogHarness.Person, CancellationToken.None));
        Assert.Empty(await harness.Catalog.VisibleToolsAsync(CatalogHarness.Person, ["demo"], CancellationToken.None));
        Assert.Null(harness.Catalog.Find("demo_echo"));
        var result = await harness.Catalog.InvokeAsync(CatalogHarness.Person, "demo_echo", default, true, harness.Request, CancellationToken.None);
        Assert.Equal(AssistantToolOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task Apps_that_are_not_deployed_contribute_nothing_and_those_that_are_keep_working()
    {
        using var harness = new CatalogHarness(s => s.AddAgentTools<DemoTools>(Demo.Definition), Demo.Access, "otra.access");

        Assert.Equal(["demo"], harness.Catalog.Modules.Select(m => m.Code));
        Assert.Equal(["demo"], (await harness.Catalog.AccessibleModulesAsync(CatalogHarness.Person, CancellationToken.None)).Select(m => m.Code));
        Assert.Empty(await harness.Catalog.VisibleToolsAsync(CatalogHarness.Person, ["otra"], CancellationToken.None));
    }

    [Fact]
    public async Task The_startup_check_builds_the_set_so_a_bad_registration_fails_before_serving()
    {
        using var harness = new CatalogHarness();
        var check = harness.Root.GetServices<Pastel.Platform.Modules.IPastelStartupTask>().OfType<AssistantToolStartupCheck>().Single();

        Assert.True(check.Order < 0, "Debe correr antes de las migraciones.");
        await check.RunAsync(harness.Root, CancellationToken.None);
    }
}
