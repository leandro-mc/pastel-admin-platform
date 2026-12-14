using System.Reflection;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Agora.Agents;
using Xunit;

namespace Pastel.Modules.Agora.Tests;

/// <summary>
/// Coherencia de la superficie de Ágora para agentes de IA (MCP): cada herramienta declara su aplicación, su nivel y el permiso
/// exacto que exige, y el permiso pertenece a su nivel. Lo que la API no comprueba al arrancar (nombres, duplicados, pistas de
/// efectos y límite de las «pesadas») se fija aquí por reflexión.
/// </summary>
public sealed class AgoraAgentDefinitionTests
{
    private static readonly AgentModuleDefinition Definition = AgoraAgent.Definition;

    private sealed record Tool(MethodInfo Method, McpServerToolAttribute Mcp, AgentToolAttribute Agent)
    {
        public string Name => Mcp.Name!;
    }

    private static List<Tool> Tools() => typeof(AgoraTools).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
        .Select(method => new Tool(
            method,
            method.GetCustomAttribute<McpServerToolAttribute>()!,
            method.GetCustomAttributes<AgentToolAttribute>(inherit: true).Single()))
        .ToList();

    [Fact]
    public void ThereAreToolsAndEveryMethodOfTheClassIsATool()
    {
        var tools = Tools();
        Assert.True(tools.Count >= 40, $"Se esperaban al menos 40 herramientas y hay {tools.Count}.");
        Assert.Equal(
            typeof(AgoraTools).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Length,
            tools.Count);
    }

    [Fact]
    public void ToolNamesArePrefixedSnakeCaseAndUnique()
    {
        var names = Tools().Select(tool => tool.Name).ToList();
        Assert.All(names, name => Assert.Matches(new Regex("^agora_[a-z]+(_[a-z]+)+$"), name));
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EveryToolBelongsToAgoraHasAKnownLevelAndASpanishDescription()
    {
        foreach (var tool in Tools())
        {
            Assert.Equal(AgoraPermissions.Code, tool.Agent.Module);
            Assert.True(AgentScope.IsKnown(tool.Agent.Scope), tool.Name);
            var description = tool.Method.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description;
            Assert.False(string.IsNullOrWhiteSpace(description), $"{tool.Name} no tiene descripción.");
        }
    }

    [Fact]
    public void EveryToolDeclaresAnExactPermissionThatBelongsToItsLevel()
    {
        foreach (var tool in Tools())
        {
            // Varios permisos habilitan cada nivel: sin permiso exacto la herramienta aceptaría cualquiera de ellos.
            var permission = tool.Agent.Permission;
            Assert.False(string.IsNullOrEmpty(permission), $"{tool.Name} debe declarar Permission.");
            Assert.True(Definition.CanRequire(tool.Agent.Scope, permission!), $"{tool.Name}: {permission} no pertenece al nivel {tool.Agent.Scope}.");
            Assert.Contains(permission!, AllPermissionCodes());
        }
    }

    [Fact]
    public void TheDefinitionUsesRealPermissionsAndDeleteIsNarrowerThanWrite()
    {
        Assert.Equal(AgoraPermissions.Access, Definition.AccessPermission);
        var known = AllPermissionCodes();
        Assert.All(Definition.ReadPermissions.Concat(Definition.WritePermissions).Concat(Definition.DeletePermissions), code => Assert.Contains(code, known));
        Assert.All(Definition.DeletePermissions, code => Assert.Contains(code, Definition.WritePermissions));

        // Eliminar nunca lo habilita lo personal ni la revisión: solo quien gestiona contenido o importa.
        Assert.DoesNotContain(AgoraPermissions.SavedManage, Definition.DeletePermissions);
        Assert.DoesNotContain(AgoraPermissions.ContentReview, Definition.DeletePermissions);
        Assert.Equal(AgentScope.All.OrderBy(x => x), Definition.ScopeDescriptions.Keys.OrderBy(x => x));
        Assert.Equal("/mcp/agora", Definition.ResourcePath);
    }

    [Fact]
    public void ReadToolsHaveNoSideEffectsAndOnlyDeleteToolsAreDestructive()
    {
        foreach (var tool in Tools())
        {
            switch (tool.Agent.Scope)
            {
                case AgentScope.Read:
                    Assert.True(tool.Mcp.ReadOnly, $"{tool.Name}: una herramienta de lectura debe ser ReadOnly.");
                    break;
                case AgentScope.Write:
                    Assert.False(tool.Mcp.ReadOnly, tool.Name);
                    Assert.False(tool.Mcp.Destructive, $"{tool.Name}: lo destructivo va en el nivel «eliminar».");
                    break;
                default:
                    Assert.False(tool.Mcp.ReadOnly, tool.Name);
                    Assert.True(tool.Mcp.Destructive, $"{tool.Name}: eliminar debe marcarse Destructive.");
                    break;
            }
        }
    }

    [Fact]
    public void OnlyTheBulkImportsAreHeavyAndNoReadToolIs()
    {
        var heavy = Tools().Where(tool => tool.Agent.Heavy).Select(tool => tool.Name).Order().ToList();
        Assert.Equal(["agora_import_articles", "agora_import_news"], heavy);
    }

    [Fact]
    public void NothingPublicSecretOrAboutReadingStateIsExposed()
    {
        // Lo anónimo no es para agentes; «seen» es la señal de lectura de la persona frente a la pantalla.
        string[] forbidden = ["_home", "_feed", "_seen", "_share", "_card", "secret", "password", "token", "_key"];
        Assert.All(Tools().Select(tool => tool.Name), name => Assert.DoesNotContain(forbidden, part => name.Contains(part, StringComparison.Ordinal)));
    }

    [Fact]
    public void EveryDeleteAndWriteToolOfAnAreaRequiresThePermissionOfThatArea()
    {
        // Revisión: solo la revisión. Importación: solo la importación. Lo personal: solo guardar.
        var byName = Tools().ToDictionary(tool => tool.Name, tool => tool.Agent.Permission);
        Assert.Equal(AgoraPermissions.ContentReview, byName["agora_verify_article"]);
        Assert.Equal(AgoraPermissions.ContentReview, byName["agora_withdraw_verification"]);
        Assert.Equal(AgoraPermissions.ContentImport, byName["agora_import_articles"]);
        Assert.Equal(AgoraPermissions.ContentImport, byName["agora_import_news"]);
        Assert.Equal(AgoraPermissions.ContentImport, byName["agora_delete_research_brief"]);
        Assert.Equal(AgoraPermissions.SavedManage, byName["agora_save_article"]);
        Assert.Equal(AgoraPermissions.ContentManage, byName["agora_publish_article"]);
        Assert.Equal(AgoraPermissions.ContentManage, byName["agora_delete_category"]);
    }

    private static HashSet<string> AllPermissionCodes() =>
        AgoraPermissions.Groups.SelectMany(group => group.Permissions).Select(permission => permission.Code).ToHashSet(StringComparer.Ordinal);
}
