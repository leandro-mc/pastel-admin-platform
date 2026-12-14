using System.ComponentModel;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Balance.Agents;
using Xunit;

namespace Pastel.Modules.Balance.Tests;

/// <summary>
/// Coherencia de la superficie de agentes de Balance (<c>/mcp/balance</c>): cada herramienta declara su nivel y el permiso exacto de su
/// endpoint web, los nombres son únicos y llevan el prefijo del módulo, y lo que no debe exponerse (invitación y unirse) no aparece.
/// </summary>
public sealed class AgentDefinitionTests
{
    private static readonly MethodInfo[] ToolMethods = typeof(BalanceTools).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
        .ToArray();

    private static string NameOf(MethodInfo method) => method.GetCustomAttribute<McpServerToolAttribute>()!.Name!;

    private static AgentToolAttribute MarkOf(MethodInfo method) => method.GetCustomAttributes<AgentToolAttribute>(inherit: false).Single();

    private static string[] NamesAt(string scope) => [.. ToolMethods.Where(m => MarkOf(m).Scope == scope).Select(NameOf).Order(StringComparer.Ordinal)];

    [Fact]
    public void Tool_names_are_unique_snake_case_with_the_module_prefix()
    {
        var names = ToolMethods.Select(NameOf).ToArray();
        Assert.NotEmpty(names);
        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.All(names, name => Assert.Matches("^balance_[a-z]+(_[a-z]+)+$", name));
    }

    [Fact]
    public void Every_tool_declares_the_module_a_known_level_and_the_exact_permission_of_that_level()
    {
        var definition = BalanceAgent.Definition;
        Assert.Equal("balance", definition.Code);
        Assert.Equal(BalancePermissions.Access, definition.AccessPermission);
        Assert.Equal("/mcp/balance", definition.ResourcePath);

        foreach (var method in ToolMethods)
        {
            var mark = MarkOf(method);
            Assert.Equal(BalancePermissions.Code, mark.Module);
            Assert.True(AgentScope.IsKnown(mark.Scope), NameOf(method));
            Assert.NotNull(mark.Permission);
            Assert.True(definition.CanRequire(mark.Scope, mark.Permission!), $"{NameOf(method)}: el permiso no pertenece a su nivel.");

            // Misma política que la API web: leer = balance.access; toda escritura (crear, editar y eliminar) = balance.groups.manage.
            var expected = mark.Scope == AgentScope.Read ? BalancePermissions.Access : BalancePermissions.GroupsManage;
            Assert.Equal(expected, mark.Permission);
        }
    }

    [Fact]
    public void Every_permission_of_the_definition_exists_in_the_module_catalog()
    {
        var catalog = BalancePermissions.Groups.SelectMany(g => g.Permissions.Select(p => p.Code)).ToHashSet(StringComparer.Ordinal);
        var definition = BalanceAgent.Definition;
        Assert.Contains(definition.AccessPermission, catalog);
        Assert.All(definition.ReadPermissions.Concat(definition.WritePermissions).Concat(definition.DeletePermissions), p => Assert.Contains(p, catalog));
    }

    [Fact]
    public void The_module_registers_without_failing_the_startup_checks()
    {
        var services = new ServiceCollection();
        services.AddAgentTools<BalanceTools>(BalanceAgent.Definition);
        Assert.Contains(services, d => d.ServiceType == typeof(AgentModuleDefinition));
    }

    [Fact]
    public void Annotations_match_the_level_so_clients_can_warn_before_a_destructive_call()
    {
        foreach (var method in ToolMethods)
        {
            var tool = method.GetCustomAttribute<McpServerToolAttribute>()!;
            switch (MarkOf(method).Scope)
            {
                case AgentScope.Read:
                    Assert.True(tool.ReadOnly, $"{tool.Name} lee y debe marcarse ReadOnly.");
                    break;
                case AgentScope.Write:
                    Assert.False(tool.ReadOnly, tool.Name);
                    Assert.False(tool.Destructive, $"{tool.Name} es reversible: Destructive = false.");
                    break;
                default:
                    Assert.False(tool.ReadOnly, tool.Name);
                    Assert.True(tool.Destructive, $"{tool.Name} es del nivel eliminar: Destructive = true.");
                    break;
            }
        }
    }

    [Fact]
    public void Delete_level_holds_exactly_the_irreversible_actions()
    {
        // Decisión de seguridad: lo difícil de revertir, lo masivo y lo que entrega o quita el control de un grupo solo existe con «eliminar».
        Assert.Equal(
            [
                "balance_delete_expense", "balance_delete_group", "balance_leave_group", "balance_link_participant",
                "balance_remove_participant", "balance_save_expense_sheet", "balance_set_participant_role",
            ],
            NamesAt(AgentScope.Delete));
        Assert.DoesNotContain(NamesAt(AgentScope.Write), name => name.Contains("delete", StringComparison.Ordinal) || name.Contains("remove", StringComparison.Ordinal));
        Assert.DoesNotContain(NamesAt(AgentScope.Read), name => !name.Contains("_get_", StringComparison.Ordinal) && !name.Contains("_list_", StringComparison.Ordinal));
    }

    [Fact]
    public void Access_secrets_and_joining_are_never_exposed()
    {
        var names = ToolMethods.Select(NameOf).ToArray();
        Assert.DoesNotContain(names, name => new[] { "invitation", "join", "token", "secret", "password", "code" }.Any(word => name.Contains(word, StringComparison.Ordinal)));
    }

    [Fact]
    public void Tools_never_take_an_account_or_user_argument_because_identity_comes_from_the_token()
    {
        var parameters = ToolMethods.SelectMany(m => m.GetParameters()).Select(p => p.Name!).ToArray();
        Assert.DoesNotContain(parameters, name => name.Contains("account", StringComparison.OrdinalIgnoreCase) || name.Contains("user", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Every_tool_and_argument_is_described_in_spanish_for_the_agent()
    {
        foreach (var method in ToolMethods)
        {
            Assert.False(string.IsNullOrWhiteSpace(method.GetCustomAttribute<DescriptionAttribute>()?.Description), $"{NameOf(method)} sin descripción.");
            foreach (var parameter in method.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)))
            {
                Assert.False(string.IsNullOrWhiteSpace(parameter.GetCustomAttribute<DescriptionAttribute>()?.Description), $"{NameOf(method)}.{parameter.Name} sin descripción.");
            }
        }

        var definition = BalanceAgent.Definition;
        Assert.All(AgentScope.All, scope => Assert.False(string.IsNullOrWhiteSpace(definition.ScopeDescriptions[scope])));
        Assert.False(string.IsNullOrWhiteSpace(definition.Instructions));
    }

    private static string[] NamesWhere(Func<AgentToolAttribute, bool> predicate) =>
        [.. ToolMethods.Where(m => predicate(MarkOf(m))).Select(NameOf).Order(StringComparer.Ordinal)];

    [Fact]
    public void The_assistant_marks_are_exactly_the_reviewed_ones()
    {
        // Alto impacto sin ser «eliminar»: reexpresa todos los montos sin convertirlos, y bloquea las escrituras de todo el grupo.
        Assert.Equal(["balance_change_group_currency", "balance_close_group"], NamesWhere(mark => mark.HighImpact));

        // Ocultas en el chat: la hoja de gastos devuelve todos los gastos sin paginar y se guarda en bloque (hasta 500 cambios, con borrados);
        // el chat tiene balance_list_expenses (paginada) y agregar, editar y eliminar de a uno, cada eliminación con su confirmación.
        Assert.Equal(["balance_get_expense_sheet", "balance_save_expense_sheet"], NamesWhere(mark => mark.AssistantHidden));

        // Balance no devuelve identificadores de deshacer: cerrar y reabrir o cambiar la moneda se revierten con su herramienta, sin undoId.
        Assert.Empty(NamesWhere(mark => mark.UndoTool is not null));
    }

    [Fact]
    public void High_impact_only_marks_writes_and_the_only_hidden_delete_tool_is_the_bulk_sheet_save()
    {
        // El nivel «eliminar» ya exige confirmación en el asistente (marcarlo sería redundante); una lectura nunca la necesita.
        Assert.All(ToolMethods.Where(m => MarkOf(m).HighImpact), m => Assert.Equal(AgentScope.Write, MarkOf(m).Scope));

        // Una eliminación oculta es una decisión explícita, nunca un descuido: solo el guardado en bloque de la hoja.
        Assert.Equal(["balance_save_expense_sheet"], NamesWhere(mark => mark.Scope == AgentScope.Delete && mark.AssistantHidden));
    }

    [Fact]
    public void Every_undo_tool_if_any_exists_in_the_module()
    {
        var names = ToolMethods.Select(NameOf).ToHashSet(StringComparer.Ordinal);
        Assert.All(ToolMethods.Where(m => MarkOf(m).UndoTool is not null), m => Assert.Contains(MarkOf(m).UndoTool!, names));
    }

    [Fact]
    public void The_assistant_guide_is_present_short_and_plain_text()
    {
        var guide = BalanceAgent.Definition.AssistantGuide;

        Assert.False(string.IsNullOrWhiteSpace(guide));
        Assert.True(guide!.Length <= 1500, $"La guía mide {guide.Length} caracteres (máximo 1500).");
        Assert.DoesNotContain("**", guide, StringComparison.Ordinal);
        Assert.DoesNotContain("```", guide, StringComparison.Ordinal);
        Assert.DoesNotContain(guide.Split('\n'), line => line.TrimStart().StartsWith('#'));
    }
}
