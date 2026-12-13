using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Xunit;

namespace Pastel.Agents.Tests;

public sealed class ToolRegistrationTests
{
    private static readonly AgentModuleDefinition Demo =
        new("demo", "Demo", "demo.read", "demo.write", "demo.delete", "x", new Dictionary<string, string>());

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
