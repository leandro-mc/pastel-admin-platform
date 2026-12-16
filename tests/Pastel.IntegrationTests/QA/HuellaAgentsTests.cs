using System.Reflection;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Huella.Agents;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Cómo se ofrece Huella al asistente integrado (reflexión, sin base de datos): qué herramientas piden confirmación aparte de las
/// de «eliminar», cuáles no se ofrecen en un chat y que la guía exista y quepa.
/// </summary>
public sealed class HuellaAssistantDefinitionTests
{
    /// <summary>Publicar hacia fuera y todo lo que gasta la IA de la persona (las siete «pesadas»).</summary>
    private static readonly string[] HighImpact =
    [
        "huella_achievements_ai_run", "huella_ai_run", "huella_cv_section_ai_run", "huella_publish", "huella_regenerate_cv_part",
        "huella_regenerate_text", "huella_sync_cv_pair", "huella_sync_text_pair",
    ];

    /// <summary>Descargas binarias, el respaldo completo y los paquetes de prompt (≥ 15 000 caracteres con un banco mínimo) con su importación.</summary>
    private static readonly string[] Hidden =
    [
        "huella_ai_package", "huella_ai_result", "huella_cv_section_package", "huella_cv_section_result", "huella_download_cv",
        "huella_download_letter", "huella_export_backup", "huella_export_studio_backup",
    ];

    private static readonly IReadOnlyList<(string Name, AgentToolAttribute Mark, McpServerToolAttribute Tool)> Tools = typeof(HuellaTools)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Select(m => (Tool: m.GetCustomAttribute<McpServerToolAttribute>(), Mark: m.GetCustomAttribute<AgentToolAttribute>()))
        .Where(x => x.Tool is not null && x.Mark is not null)
        .Select(x => (x.Tool!.Name!, x.Mark!, x.Tool!))
        .ToList();

    [Fact]
    public void Only_publishing_and_the_tools_that_spend_the_persons_ai_ask_for_confirmation_beyond_the_delete_level()
    {
        Assert.Equal(66, Tools.Count);
        Assert.Equal(HighImpact.Order(), Tools.Where(t => t.Mark.HighImpact).Select(t => t.Name).Order());
        Assert.All(Tools.Where(t => t.Mark.HighImpact), t =>
        {
            Assert.NotEqual(AgentScope.Delete, t.Mark.Scope);
            Assert.False(t.Tool.ReadOnly, $"{t.Name}: una lectura no pide confirmación.");
        });

        // Costo = confirmación: ninguna herramienta que gasta la IA de la persona queda sin pedirla.
        Assert.All(Tools.Where(t => t.Mark.Heavy), t => Assert.True(t.Mark.HighImpact, $"{t.Name}: gasta la IA y debe pedir confirmación."));
    }

    [Fact]
    public void Only_downloads_backups_and_prompt_dumps_are_hidden_and_no_write_or_delete_is_ever_hidden()
    {
        Assert.Equal(Hidden.Order(), Tools.Where(t => t.Mark.AssistantHidden).Select(t => t.Name).Order());
        Assert.All(Tools.Where(t => t.Mark.AssistantHidden), t => Assert.True(t.Tool.ReadOnly || t.Name is "huella_ai_result" or "huella_cv_section_result", $"{t.Name}: solo se oculta lo que no sirve en un chat."));
        Assert.All(Tools.Where(t => t.Mark.Scope == AgentScope.Delete), t => Assert.False(t.Mark.AssistantHidden || t.Mark.HighImpact));
        Assert.Contains(Tools, t => t.Name == "huella_import_backup" && t.Mark.Scope == AgentScope.Delete && !t.Mark.AssistantHidden);
        Assert.Contains(Tools, t => t.Name == "huella_import_studio_backup" && t.Mark.Scope == AgentScope.Delete && !t.Mark.AssistantHidden);
        Assert.Contains(Tools, t => t.Name == "huella_regenerate_public_link" && t.Mark.Scope == AgentScope.Delete && !t.Mark.AssistantHidden);
    }

    [Fact]
    public void Huella_has_no_real_undo_and_any_undo_tool_would_exist_in_the_module()
    {
        var names = Tools.Select(t => t.Name).ToHashSet();

        Assert.Empty(Tools.Where(t => t.Mark.UndoTool is not null).Select(t => t.Name));
        Assert.All(Tools.Where(t => t.Mark.UndoTool is not null), t => Assert.Contains(t.Mark.UndoTool!, names));
    }

    [Fact]
    public void The_assistant_guide_exists_fits_the_prompt_budget_and_names_only_tools_that_exist()
    {
        var guide = HuellaAgent.Definition.AssistantGuide;

        Assert.False(string.IsNullOrWhiteSpace(guide));
        Assert.True(guide!.Length <= 1500, $"La guía mide {guide.Length} caracteres.");

        // Lo que la guía manda usar existe y se ofrece; lo que dice que no existe, de verdad está oculto.
        var offered = Tools.Where(t => !t.Mark.AssistantHidden).Select(t => t.Name).ToHashSet();
        foreach (var name in new[] { "huella_get_bank", "huella_get_offer", "huella_review_cv", "huella_ai_run", "huella_edit_cv_line" })
        {
            Assert.Contains(name, offered);
            Assert.Contains(name, guide);
        }

        foreach (var name in new[] { "huella_ai_package", "huella_ai_result" })
        {
            Assert.DoesNotContain(name, offered);
            Assert.Contains(name, guide);
        }
    }
}
