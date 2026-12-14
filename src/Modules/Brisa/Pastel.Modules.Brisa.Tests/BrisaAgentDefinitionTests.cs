using System.ComponentModel;
using System.Reflection;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Brisa.Agents;
using Xunit;

namespace Pastel.Modules.Brisa.Tests;

/// <summary>
/// Coherencia de la superficie de Brisa para agentes (MCP): cada herramienta declara su nivel, sus permisos son los de ese nivel,
/// los nombres siguen la convención y nada puede apuntar a otra persona. El resto (permisos vivos, aislamiento, validaciones) se
/// prueba contra el servidor real en <c>BrisaAgentsTests</c> (integración).
/// </summary>
public sealed partial class BrisaAgentDefinitionTests
{
    private static readonly string[] ParametersThatNameAPerson = ["userid", "ownerid", "personid", "accountid", "user", "owner", "email"];

    private static IReadOnlyList<(MethodInfo Method, McpServerToolAttribute Tool, AgentToolAttribute Agent)> Tools { get; } =
        typeof(BrisaTools).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(m => (m, m.GetCustomAttribute<McpServerToolAttribute>()!, m.GetCustomAttributes<AgentToolAttribute>(inherit: false).Single()))
            .ToArray();

    [GeneratedRegex("^brisa_[a-z]+(_[a-z]+)+$")]
    private static partial Regex SnakeCase();

    [Fact]
    public void The_module_exposes_tools_and_every_one_declares_brisa_and_a_known_level()
    {
        Assert.NotEmpty(Tools);
        Assert.All(Tools, t =>
        {
            Assert.Equal("brisa", t.Agent.Module);
            Assert.True(AgentScope.IsKnown(t.Agent.Scope), $"{t.Method.Name}: nivel desconocido «{t.Agent.Scope}».");
        });

        // Los tres niveles existen: lectura, escritura y eliminación (Brisa elimina tareas y revierte importaciones).
        Assert.Contains(Tools, t => t.Agent.Scope == AgentScope.Read);
        Assert.Contains(Tools, t => t.Agent.Scope == AgentScope.Write);
        Assert.Contains(Tools, t => t.Agent.Scope == AgentScope.Delete);
    }

    [Fact]
    public void Tool_names_use_the_brisa_prefix_in_snake_case_without_duplicates()
    {
        var names = Tools.Select(t => t.Tool.Name ?? string.Empty).ToArray();

        Assert.All(names, name => Assert.Matches(SnakeCase(), name));
        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Every_exact_permission_of_a_tool_belongs_to_its_level_and_levels_with_several_permissions_require_one()
    {
        var definition = BrisaAgent.Definition;

        Assert.All(Tools, t =>
        {
            if (t.Agent.Permission is { } permission)
            {
                Assert.True(definition.CanRequire(t.Agent.Scope, permission), $"{t.Tool.Name}: «{permission}» no pertenece al nivel «{t.Agent.Scope}».");
            }
            else if (t.Agent.Scope != AgentScope.Read)
            {
                // Sin permiso propio, el nivel debe tener uno solo (si no, la herramienta debe elegir el suyo).
                Assert.Single(definition.PermissionsFor(t.Agent.Scope));
            }
        });
    }

    [Fact]
    public void The_definition_matches_the_two_permissions_of_the_module_and_the_web_endpoints()
    {
        var definition = BrisaAgent.Definition;
        var known = BrisaPermissions.Groups.SelectMany(g => g.Permissions).Select(p => p.Code).ToHashSet(StringComparer.Ordinal);

        Assert.Equal("brisa", definition.Code);
        Assert.Equal("/mcp/brisa", definition.ResourcePath);
        Assert.Equal(BrisaPermissions.Access, definition.AccessPermission);
        Assert.Empty(definition.ReadPermissions);
        Assert.Equal([BrisaPermissions.ItemsManage], definition.WritePermissions);
        Assert.Equal([BrisaPermissions.ItemsManage], definition.DeletePermissions);
        Assert.All(definition.WritePermissions.Concat(definition.DeletePermissions).Append(definition.AccessPermission), p => Assert.Contains(p, known));

        // Cada nivel tiene su texto para la pantalla de aprobación.
        Assert.All(AgentScope.All, scope => Assert.False(string.IsNullOrWhiteSpace(definition.ScopeDescriptions.GetValueOrDefault(scope))));
        Assert.False(string.IsNullOrWhiteSpace(definition.Instructions));
    }

    [Fact]
    public void Read_tools_have_no_side_effects_and_only_the_import_preview_is_read_only_above_the_read_level()
    {
        foreach (var t in Tools)
        {
            if (t.Agent.Scope == AgentScope.Read)
            {
                Assert.True(t.Tool.ReadOnly, $"{t.Tool.Name}: una herramienta de lectura debe declararse ReadOnly.");
            }
            else if (t.Tool.ReadOnly)
            {
                // La vista previa solo lee, pero la web la exige a quien puede gestionar pendientes: se queda en «crear y editar».
                Assert.Equal("brisa_preview_import", t.Tool.Name);
                Assert.Equal(AgentScope.Write, t.Agent.Scope);
            }
        }
    }

    [Fact]
    public void Deleting_and_reverting_live_only_in_the_delete_level_and_are_the_only_destructive_tools()
    {
        var destructive = Tools.Where(t => !t.Tool.ReadOnly && t.Tool.Destructive).Select(t => t.Tool.Name!).Order().ToArray();
        var delete = Tools.Where(t => t.Agent.Scope == AgentScope.Delete).Select(t => t.Tool.Name!).Order().ToArray();

        Assert.Equal(["brisa_delete_task", "brisa_revert_import"], delete);
        Assert.Equal(delete, destructive);
        Assert.DoesNotContain(
            Tools.Where(t => t.Agent.Scope != AgentScope.Delete),
            t => t.Tool.Name!.Contains("delete", StringComparison.Ordinal) || t.Tool.Name.Contains("revert", StringComparison.Ordinal));
    }

    [Fact]
    public void No_tool_takes_the_person_as_an_argument_and_every_argument_is_documented()
    {
        foreach (var t in Tools)
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Method.GetCustomAttribute<DescriptionAttribute>()?.Description), $"{t.Tool.Name}: falta la descripción.");

            foreach (var parameter in t.Method.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)))
            {
                Assert.DoesNotContain(parameter.Name!.ToLowerInvariant(), ParametersThatNameAPerson);
                Assert.False(
                    string.IsNullOrWhiteSpace(parameter.GetCustomAttribute<DescriptionAttribute>()?.Description),
                    $"{t.Tool.Name}: el argumento «{parameter.Name}» no tiene descripción.");
            }
        }
    }
}
