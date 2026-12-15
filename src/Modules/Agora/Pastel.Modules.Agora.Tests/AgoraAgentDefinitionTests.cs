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

        // Eliminar una pieza no es gestionar: tiene su propio permiso.
        Assert.Equal(AgoraPermissions.ContentDelete, byName["agora_delete_article"]);
    }

    [Fact]
    public void DeletingPiecesIsReservedToAdministrationAndIsAConfirmedLevelWithoutUndo()
    {
        var module = new AgoraModule();
        var roles = module.SuggestedRoles.ToDictionary(role => role.Name, role => role.PermissionCodes);
        Assert.Contains(AgoraPermissions.ContentDelete, roles["Ágora — Administración"]);
        Assert.DoesNotContain(AgoraPermissions.ContentDelete, roles["Ágora — Autor"]);
        Assert.DoesNotContain(AgoraPermissions.ContentDelete, roles["Ágora — Revisor"]);
        Assert.DoesNotContain(AgoraPermissions.ContentDelete, module.EveryAccountPermissions);

        // Nivel «eliminar» (el asistente siempre pide confirmación), visible para el asistente y sin deshacer: no hay cómo recuperarla.
        var tool = Tools().Single(candidate => candidate.Name == "agora_delete_article");
        Assert.Equal(AgentScope.Delete, tool.Agent.Scope);
        Assert.True(tool.Mcp.Destructive);
        Assert.False(tool.Agent.AssistantHidden);
        Assert.Null(tool.Agent.UndoTool);
        Assert.Contains(AgoraPermissions.ContentDelete, Definition.DeletePermissions);
        Assert.Contains("agora_delete_article", Definition.Instructions, StringComparison.Ordinal);
    }

    private static List<string> NamesWhere(Func<Tool, bool> predicate) =>
        Tools().Where(predicate).Select(tool => tool.Name).Order(StringComparer.Ordinal).ToList();

    [Fact]
    public void TheAssistantMarksAreExactlyTheReviewedOnes()
    {
        // Alto impacto sin ser «eliminar»: lo que cambia lo que ve el público, firma a nombre de la persona o escribe en bloque.
        Assert.Equal(
            [
                "agora_add_correction", "agora_create_news", "agora_import_articles", "agora_import_news",
                "agora_publish_article", "agora_set_daily_picks", "agora_verify_article",
            ],
            NamesWhere(tool => tool.Agent.HighImpact));

        // Oculta: la lista de slugs guardados no se pagina y es redundante con agora_list_saved.
        Assert.Equal(["agora_list_saved_slugs"], NamesWhere(tool => tool.Agent.AssistantHidden));

        // Ágora no devuelve identificadores de deshacer: despublicar, archivar o retirar la verificación son acciones propias, sin undoId.
        Assert.Empty(NamesWhere(tool => tool.Agent.UndoTool is not null));
    }

    [Fact]
    public void HighImpactOnlyMarksWritesAndNoDeleteToolIsHiddenFromTheAssistant()
    {
        // El nivel «eliminar» ya exige confirmación en el asistente (marcarlo sería redundante); una lectura nunca la necesita.
        Assert.All(Tools().Where(tool => tool.Agent.HighImpact), tool => Assert.Equal(AgentScope.Write, tool.Agent.Scope));
        Assert.DoesNotContain(Tools(), tool => tool.Agent.Scope == AgentScope.Delete && tool.Agent.AssistantHidden);
    }

    [Fact]
    public void EveryUndoToolIfAnyExistsInTheModule()
    {
        var names = Tools().Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        Assert.All(Tools().Where(tool => tool.Agent.UndoTool is not null), tool => Assert.Contains(tool.Agent.UndoTool!, names));
    }

    [Fact]
    public void TheAssistantGuideIsPresentShortAndPlainText()
    {
        var guide = Definition.AssistantGuide;

        Assert.False(string.IsNullOrWhiteSpace(guide));
        Assert.True(guide!.Length <= 1500, $"La guía mide {guide.Length} caracteres (máximo 1500).");
        Assert.DoesNotContain("**", guide, StringComparison.Ordinal);
        Assert.DoesNotContain("```", guide, StringComparison.Ordinal);
        Assert.DoesNotContain(guide.Split('\n'), line => line.TrimStart().StartsWith('#'));
    }

    [Fact]
    public void EveryRequiredArgumentIsDescribedForTheModel()
    {
        foreach (var tool in Tools())
        {
            var required = tool.Method.GetParameters().Where(parameter => parameter.ParameterType != typeof(CancellationToken) && !parameter.HasDefaultValue);
            Assert.All(
                required,
                parameter => Assert.False(
                    string.IsNullOrWhiteSpace(parameter.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description),
                    $"{tool.Name}: el argumento obligatorio «{parameter.Name}» no tiene descripción."));
        }
    }

    private static HashSet<string> AllPermissionCodes() =>
        AgoraPermissions.Groups.SelectMany(group => group.Permissions).Select(permission => permission.Code).ToHashSet(StringComparer.Ordinal);
}
