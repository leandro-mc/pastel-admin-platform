using System.ComponentModel;
using System.Reflection;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Brisa.Agents;
using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Features.Import;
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
    public void The_time_zone_belongs_to_my_account_so_no_tool_can_change_it()
    {
        // Solo se lee (brisa_get_settings): la zona se cambia en «Mi cuenta», no desde Brisa ni desde un agente.
        Assert.Equal(["brisa_get_settings"], NamesWhere(t => t.Tool.Name!.Contains("settings", StringComparison.Ordinal) || t.Tool.Name.Contains("zone", StringComparison.Ordinal)));
        Assert.DoesNotContain("cambiar tu zona", BrisaAgent.Definition.ScopeDescriptions[AgentScope.Write], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("brisa_update_settings", BrisaAgent.Definition.Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("brisa_update_settings", BrisaAgent.Definition.AssistantGuide ?? string.Empty, StringComparison.Ordinal);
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

    private static string[] NamesWhere(Func<(MethodInfo Method, McpServerToolAttribute Tool, AgentToolAttribute Agent), bool> predicate) =>
        [.. Tools.Where(predicate).Select(t => t.Tool.Name!).Order(StringComparer.Ordinal)];

    [Fact]
    public void The_assistant_marks_are_exactly_the_reviewed_ones()
    {
        // Alto impacto sin ser «eliminar»: importar escribe muchas tareas de una vez (se revierte por lote, no una a una).
        Assert.Equal(["brisa_import_tasks"], NamesWhere(t => t.Agent.HighImpact));

        // Nada se oculta: ninguna salida de Brisa es enorme ni binaria (las listas van paginadas).
        Assert.Empty(NamesWhere(t => t.Agent.AssistantHidden));

        // Deshacer: marcar/reabrir y eliminar devuelven un undoId; importar devuelve el batchId del lote.
        Assert.Equal(["brisa_delete_task", "brisa_import_tasks", "brisa_set_task_completed"], NamesWhere(t => t.Agent.UndoTool is not null));
    }

    [Fact]
    public void High_impact_marks_only_go_on_writes_and_no_delete_tool_is_hidden_from_the_assistant()
    {
        // El nivel «eliminar» ya exige confirmación en el asistente: marcarlo sería redundante. Una lectura nunca la necesita.
        Assert.All(Tools.Where(t => t.Agent.HighImpact), t => Assert.Equal(AgentScope.Write, t.Agent.Scope));
        Assert.DoesNotContain(Tools, t => t.Agent.Scope == AgentScope.Delete && t.Agent.AssistantHidden);
    }

    [Fact]
    public void Every_undo_tool_exists_in_the_module_and_takes_one_guid_identifier()
    {
        var byName = Tools.ToDictionary(t => t.Tool.Name!, StringComparer.Ordinal);

        foreach (var t in Tools.Where(t => t.Agent.UndoTool is not null))
        {
            Assert.NotEqual(AgentScope.Read, t.Agent.Scope);
            Assert.True(byName.TryGetValue(t.Agent.UndoTool!, out var undo), $"{t.Tool.Name}: la herramienta de deshacer «{t.Agent.UndoTool}» no existe en Brisa.");
            Assert.NotEqual(t.Tool.Name, undo.Tool.Name);

            var arguments = undo.Method.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)).ToArray();
            var argument = Assert.Single(arguments);
            Assert.Equal(typeof(Guid), argument.ParameterType);
        }
    }

    [Fact]
    public void The_identifier_a_tool_returns_is_the_argument_its_undo_tool_takes_and_it_is_not_always_called_undoId()
    {
        // El nombre NO es uniforme: marcar y eliminar devuelven «undoId» (brisa_undo_change); importar devuelve «batchId» (brisa_revert_import).
        (string Tool, string Undo, Type Result, string ResultProperty, string Argument)[] expected =
        [
            ("brisa_set_task_completed", "brisa_undo_change", typeof(TaskChangeResponse), nameof(TaskChangeResponse.UndoId), "undoId"),
            ("brisa_delete_task", "brisa_undo_change", typeof(TaskDeletedResponse), nameof(TaskDeletedResponse.UndoId), "undoId"),
            ("brisa_import_tasks", "brisa_revert_import", typeof(ImportReport), nameof(ImportReport.BatchId), "batchId"),
        ];

        var byName = Tools.ToDictionary(t => t.Tool.Name!, StringComparer.Ordinal);

        foreach (var (tool, undo, result, property, argument) in expected)
        {
            Assert.Equal(undo, byName[tool].Agent.UndoTool);
            Assert.NotNull(result.GetProperty(property));

            var parameter = Assert.Single(byName[undo].Method.GetParameters(), p => p.ParameterType != typeof(CancellationToken));
            Assert.Equal(argument, parameter.Name);
            Assert.Equal(argument, char.ToLowerInvariant(property[0]) + property[1..]);
        }
    }

    [Fact]
    public void The_assistant_guide_is_present_short_and_plain_text()
    {
        var guide = BrisaAgent.Definition.AssistantGuide;

        Assert.False(string.IsNullOrWhiteSpace(guide));
        Assert.True(guide!.Length <= 1500, $"La guía mide {guide.Length} caracteres (máximo 1500).");
        Assert.DoesNotContain("**", guide, StringComparison.Ordinal);
        Assert.DoesNotContain("```", guide, StringComparison.Ordinal);
        Assert.DoesNotContain(guide.Split('\n'), line => line.TrimStart().StartsWith('#'));
    }
}
