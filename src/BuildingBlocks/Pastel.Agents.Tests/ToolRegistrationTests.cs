using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Xunit;

namespace Pastel.Agents.Tests;

public sealed class ToolRegistrationTests
{
    private static readonly AgentModuleDefinition Demo =
        new("demo", "Demo", "demo.access", [], ["demo.items.manage", "demo.orders.manage"], ["demo.items.manage"], "x", new Dictionary<string, string>());

    [McpServerToolType]
    private sealed class GoodTools
    {
        [McpServerTool(Name = "demo_read"), AgentTool("demo", AgentScope.Read)]
        public string Read() => "ok";
    }

    [McpServerToolType]
    private sealed class UnmarkedTools
    {
        [McpServerTool(Name = "demo_unmarked")]
        public string Unmarked() => "peligro";
    }

    [McpServerToolType]
    private sealed class OtherModuleTools
    {
        [McpServerTool(Name = "demo_other"), AgentTool("agora", AgentScope.Read)]
        public string Other() => "ok";
    }

    [McpServerToolType]
    private sealed class UnknownScopeTools
    {
        [McpServerTool(Name = "demo_scope"), AgentTool("demo", "root")]
        public string Scope() => "ok";
    }

    [McpServerToolType]
    private sealed class ExactPermissionTools
    {
        [McpServerTool(Name = "demo_write"), AgentTool("demo", AgentScope.Write, Permission = "demo.orders.manage")]
        public string Write() => "ok";
    }

    [McpServerToolType]
    private sealed class AmbiguousWriteTools
    {
        [McpServerTool(Name = "demo_ambiguous"), AgentTool("demo", AgentScope.Write)]
        public string Write() => "ok";
    }

    [McpServerToolType]
    private sealed class ForeignPermissionTools
    {
        [McpServerTool(Name = "demo_foreign"), AgentTool("demo", AgentScope.Delete, Permission = "demo.orders.manage")]
        public string Delete() => "ok";
    }

    [Fact]
    public void A_write_tool_names_its_exact_permission_when_the_level_has_several()
    {
        new ServiceCollection().AddAgentTools<ExactPermissionTools>(Demo);
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAgentTools<AmbiguousWriteTools>(Demo));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAgentTools<ForeignPermissionTools>(Demo));
    }

    [Fact]
    public void A_tool_that_declares_its_module_and_level_is_registered()
    {
        var services = new ServiceCollection();
        services.AddAgentTools<GoodTools>(Demo);
        Assert.Contains(services, d => d.ServiceType == typeof(AgentModuleDefinition));
    }

    [Fact]
    public void A_tool_without_the_agent_mark_is_rejected_at_startup_so_it_can_never_be_served()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAgentTools<UnmarkedTools>(Demo));
        Assert.Contains("Unmarked", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tool_declaring_another_module_or_an_unknown_level_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAgentTools<OtherModuleTools>(Demo));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAgentTools<UnknownScopeTools>(Demo));
    }
}
