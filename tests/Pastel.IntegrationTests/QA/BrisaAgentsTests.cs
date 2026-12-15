using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Servidor MCP de Brisa (<c>/mcp/brisa</c>) contra la API real y la base aislada: niveles, permisos vivos, aislamiento entre
/// cuentas, que cada área pasa por los manejadores de la web (mismos resultados y mismos códigos de error) y revocación
/// inmediata. Las cuentas se crean por prueba con roles propios para poder quitarles permisos sin afectar a otras pruebas.
/// El flujo OAuth y los límites generales están en <see cref="AgentsMcpTests"/> (Huella) y <see cref="AgentsKitTests"/>.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class BrisaAgentsTests(IdentityApiFactory factory) : IClassFixture<IdentityApiFactory>, IDisposable
{
    private const string Access = "brisa.access";
    private const string Manage = "brisa.items.manage";
    private const string TasksPath = "/api/brisa/tasks";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private static readonly string[] ReadTools = ["brisa_get_settings", "brisa_list_import_batches", "brisa_list_tasks"];

    private static readonly string[] WriteTools =
    [
        "brisa_create_task", "brisa_import_tasks", "brisa_preview_import", "brisa_set_task_completed",
        "brisa_undo_change", "brisa_update_task",
    ];

    private static readonly string[] DeleteTools = ["brisa_delete_task", "brisa_revert_import"];

    private static string[] Sorted(IEnumerable<string> names) => [.. names.Order(StringComparer.Ordinal)];

    private readonly AgentsKit _kit = new(factory, "brisa");

    public void Dispose() => _kit.Dispose();

    // ---------------------------------------------------------------- Niveles

    [RequiresPostgresFact]
    public async Task Each_level_exposes_exactly_its_tools_and_a_tool_outside_the_level_cannot_be_called()
    {
        var person = await NewAccountAsync("niveles", Access, Manage);
        var session = await _kit.SessionAsync(person.Email, person.Password);

        var read = await _kit.ConnectAsync(session, "read");
        Assert.Equal(Sorted(ReadTools), Sorted(await _kit.ToolNamesAsync(read.Token)));

        var write = await _kit.ConnectAsync(session, "read", "write");
        Assert.Equal(Sorted(ReadTools.Concat(WriteTools)), Sorted(await _kit.ToolNamesAsync(write.Token)));

        var all = await _kit.ConnectAsync(session, "read", "write", "delete");
        Assert.Equal(Sorted(ReadTools.Concat(WriteTools).Concat(DeleteTools)), Sorted(await _kit.ToolNamesAsync(all.Token)));

        // Una herramienta que el nivel no incluye no existe para ese agente: llamarla por nombre falla y no cambia nada.
        var task = await OkAsync(all.Token, "brisa_create_task", new { title = "Solo con eliminar" });
        var taskId = task.GetProperty("id").GetString();
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(write.Token, "tools/call", new { name = "brisa_delete_task", arguments = new { taskId } })));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(write.Token, "tools/call", new { name = "brisa_revert_import", arguments = new { batchId = Guid.NewGuid() } })));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(read.Token, "tools/call", new { name = "brisa_create_task", arguments = new { title = "No debería crearse" } })));
        Assert.Contains(await ListIdsAsync(read.Token), id => id == taskId);
        Assert.DoesNotContain(await ListTitlesAsync(read.Token), title => title == "No debería crearse");
    }

    // ---------------------------------------------------------------- Permisos vivos

    [RequiresPostgresFact]
    public async Task A_person_cannot_grant_a_level_her_account_lacks_and_losing_a_permission_denies_the_call_at_once()
    {
        // Solo «Usar Brisa»: puede conectar un agente de lectura, pero no concederle escribir ni eliminar.
        var viewer = await NewAccountAsync("lectora", Access);
        var viewerSession = await _kit.SessionAsync(viewer.Email, viewer.Password);
        using (var write = await _kit.TryApproveAsync(viewerSession, ["read", "write"]))
        {
            Assert.Equal(HttpStatusCode.BadRequest, write.StatusCode);
        }

        using (var delete = await _kit.TryApproveAsync(viewerSession, ["read", "delete"]))
        {
            Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        }

        var readOnly = await _kit.ConnectAsync(viewerSession, "read");
        Assert.Equal(Sorted(ReadTools), Sorted(await _kit.ToolNamesAsync(readOnly.Token)));
        Assert.Empty(await ListIdsAsync(readOnly.Token));

        // Sin acceso a Brisa no se conecta ningún agente.
        var member = await _kit.SessionAsync(MemberEmail, MemberPassword);
        using (var denied = await _kit.TryApproveAsync(member, ["read"]))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        // Con todo concedido, quitarle a la cuenta «Gestionar pendientes» niega escribir y eliminar de inmediato; leer sigue.
        var person = await NewAccountAsync("viva", Access, Manage);
        var session = await _kit.SessionAsync(person.Email, person.Password);
        var grant = await _kit.ConnectAsync(session, "read", "write", "delete");
        var created = await OkAsync(grant.Token, "brisa_create_task", new { title = "Antes de perder el permiso" });
        var taskId = created.GetProperty("id").GetString();

        await SetPermissionsAsync(person.RoleId, Access);
        Assert.Equal("agents.permission.missing", await ErrorCodeAsync(grant.Token, "brisa_create_task", new { title = "Ya no" }));
        Assert.Equal("agents.permission.missing", await ErrorCodeAsync(grant.Token, "brisa_delete_task", new { taskId }));
        Assert.Equal("agents.permission.missing", await ErrorCodeAsync(grant.Token, "brisa_import_tasks", new { content = "[]" }));
        Assert.Equal("agents.permission.missing", await ErrorCodeAsync(grant.Token, "brisa_preview_import", new { content = "[]" }));
        Assert.Contains(await ListIdsAsync(grant.Token), id => id == taskId);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(session, HttpMethod.Post, TasksPath, new { title = "La web tampoco" }));

        // Sin el acceso a la aplicación tampoco se lee.
        await SetPermissionsAsync(person.RoleId);
        Assert.Equal("agents.permission.missing", await ErrorCodeAsync(grant.Token, "brisa_list_tasks"));
        Assert.Equal("agents.permission.missing", await ErrorCodeAsync(grant.Token, "brisa_get_settings"));

        // Es una comprobación viva, no una baja: al recuperar los permisos, la misma concesión vuelve a funcionar.
        await SetPermissionsAsync(person.RoleId, Access, Manage);
        Assert.Contains(await ListIdsAsync(grant.Token), id => id == taskId);
        await OkAsync(grant.Token, "brisa_create_task", new { title = "De nuevo" });
    }

    // ---------------------------------------------------------------- Aislamiento

    [RequiresPostgresFact]
    public async Task Two_people_never_see_or_touch_each_others_pending_tasks_through_their_agents()
    {
        var a = await NewAccountAsync("aislaA", Access, Manage);
        var b = await NewAccountAsync("aislaB", Access, Manage);
        var agentA = (await _kit.ConnectAsync(await _kit.SessionAsync(a.Email, a.Password), "read", "write", "delete")).Token;
        var agentB = (await _kit.ConnectAsync(await _kit.SessionAsync(b.Email, b.Password), "read", "write", "delete")).Token;

        // A tiene una tarea, una cambiada con su «undoId», una eliminada con su «undoId» y un lote importado.
        var task = await OkAsync(agentA, "brisa_create_task", new { title = "Pendiente solo de A", scheduledDate = "2026-10-18" });
        var taskId = task.GetProperty("id").GetString()!;
        var version = task.GetProperty("version").GetString();
        var changed = await OkAsync(agentA, "brisa_set_task_completed", new { taskId, completed = true });
        var changeUndo = changed.GetProperty("undoId").GetString();
        var removed = await OkAsync(agentA, "brisa_create_task", new { title = "Eliminada de A", scheduledDate = "2026-10-18" });
        var removedId = removed.GetProperty("id").GetString()!;
        var deleteUndo = (await OkAsync(agentA, "brisa_delete_task", new { taskId = removedId })).GetProperty("undoId").GetString();
        var imported = await OkAsync(agentA, "brisa_import_tasks", new { content = Archive(Guid.NewGuid(), Guid.NewGuid(), "2026-10-15") });
        var batchId = imported.GetProperty("batchId").GetString();

        // B no ve nada de A.
        Assert.DoesNotContain(await ListIdsAsync(agentB), id => id == taskId || id == removedId);
        Assert.DoesNotContain(await ListTitlesAsync(agentB), title => title.Contains("de A", StringComparison.Ordinal) || title.StartsWith("Importada", StringComparison.Ordinal));
        Assert.Empty(await ListIdsAsync(agentB, new { updatedSince = "2020-01-01T00:00:00Z" }));
        Assert.DoesNotContain(
            (await OkAsync(agentB, "brisa_list_import_batches")).EnumerateArray(), batch => batch.GetProperty("id").GetString() == batchId);
        Assert.Equal("America/Costa_Rica", (await OkAsync(agentB, "brisa_get_settings")).GetProperty("timeZoneId").GetString());

        // Ni edita, ni marca, ni elimina, ni deshace, ni revierte lo de A: todo es «no encontrado».
        Assert.Equal("brisa.task.not_found", await ErrorCodeAsync(agentB, "brisa_update_task", new { taskId, title = "De B", scheduledDate = "2026-10-18", version }));
        Assert.Equal("brisa.task.not_found", await ErrorCodeAsync(agentB, "brisa_set_task_completed", new { taskId, completed = false }));
        Assert.Equal("brisa.task.not_found", await ErrorCodeAsync(agentB, "brisa_delete_task", new { taskId }));
        Assert.Equal("brisa.undo.not_found", await ErrorCodeAsync(agentB, "brisa_undo_change", new { undoId = changeUndo }));
        Assert.Equal("brisa.undo.not_found", await ErrorCodeAsync(agentB, "brisa_undo_change", new { undoId = deleteUndo }));
        Assert.Equal("brisa.import.not_found", await ErrorCodeAsync(agentB, "brisa_revert_import", new { batchId }));

        // Un argumento «userId» no existe: aunque lo envíe, la persona sale del token.
        var spoofed = await _kit.CallAsync(agentB, "brisa_list_tasks", new { userId = a.Id, ownerId = a.Id });
        Assert.DoesNotContain(taskId, spoofed.Text, StringComparison.Ordinal);

        // Lo de A quedó intacto: la tarea sigue hecha, la eliminada sigue eliminada y el lote sigue vigente.
        var mine = (await ListAsync(agentA)).Single(t => t.GetProperty("id").GetString() == taskId);
        Assert.True(mine.GetProperty("completed").GetBoolean());
        Assert.Equal("Pendiente solo de A", mine.GetProperty("title").GetString());
        Assert.DoesNotContain(await ListIdsAsync(agentA), id => id == removedId);
        Assert.False((await OkAsync(agentA, "brisa_list_import_batches")).EnumerateArray()
            .Single(x => x.GetProperty("id").GetString() == batchId).TryGetProperty("revertedAt", out _));

        // B puede importar el mismo archivo: los ids se resuelven por dueño.
        var otherImport = await OkAsync(agentB, "brisa_import_tasks", new { content = Archive(Guid.NewGuid(), Guid.NewGuid(), "2026-10-15") });
        Assert.Equal(2, otherImport.GetProperty("toCreate").GetInt32());
    }

    // ---------------------------------------------------------------- Áreas funcionales: tareas

    [RequiresPostgresFact]
    public async Task Tasks_go_through_the_web_handlers_so_data_and_error_codes_match_the_web()
    {
        var person = await NewAccountAsync("tareas", Access, Manage);
        var web = await _kit.SessionAsync(person.Email, person.Password);
        var grant = await _kit.ConnectAsync(web, "read", "write", "delete");
        var agent = grant.Token;
        var today = (await OkAsync(agent, "brisa_get_settings")).GetProperty("today").GetString();

        // Alta rápida: basta el título; el día es «hoy» de la persona, con prioridad Media y un color de la paleta.
        var title = "Tarea del agente " + Guid.NewGuid().ToString("N")[..8];
        var created = await OkAsync(agent, "brisa_create_task", new { title });
        var id = created.GetProperty("id").GetString()!;
        Assert.Equal(today, created.GetProperty("scheduledDate").GetString());
        Assert.Equal("MEDIUM", created.GetProperty("priority").GetString());
        Assert.Matches("^#[0-9A-Fa-f]{6}$", created.GetProperty("colorHex").GetString()!);
        Assert.False(created.GetProperty("completed").GetBoolean());

        // La web ve lo del agente y el agente ve lo de la web: es el mismo almacén y la misma persona.
        var seenByWeb = await WebListAsync(web);
        Assert.Contains(seenByWeb, t => t.GetProperty("id").GetString() == id && t.GetProperty("title").GetString() == title);
        using var fromWeb = await QaSupport.SendAsync(web, HttpMethod.Post, TasksPath, new { title = "Creada en la web", scheduledDate = "2026-10-18" });
        Assert.Equal(HttpStatusCode.Created, fromWeb.StatusCode);
        Assert.Contains(await ListTitlesAsync(agent), t => t == "Creada en la web");

        // Entradas inválidas: el mismo código que devuelve la web con el mismo cuerpo.
        await AssertSameCodeAsAsync(web, agent, "brisa.task.title_required", new { title = "  " });
        await AssertSameCodeAsAsync(web, agent, "brisa.task.day_after_deadline", new { title = "X", scheduledDate = "2026-10-20", dueDate = "2026-10-18" });
        await AssertSameCodeAsAsync(web, agent, "brisa.task.date_invalid", new { title = "X", scheduledDate = "31/02/2026" });
        await AssertSameCodeAsAsync(web, agent, "brisa.task.title_too_long", new { title = new string('x', 151) });
        await AssertSameCodeAsAsync(web, agent, "brisa.task.color_invalid", new { title = "X", colorHex = "rojo" });
        await AssertSameCodeAsAsync(web, agent, "brisa.task.priority_invalid", new { title = "X", priority = "URGENT" });
        Assert.DoesNotContain(await ListTitlesAsync(agent), t => t == "X" || t.StartsWith("xxxx", StringComparison.Ordinal));

        // Editar reemplaza los datos y exige la versión leída: una versión vieja no pisa nada (409), una ilegible se pide de nuevo.
        var version = created.GetProperty("version").GetString();
        var edited = await OkAsync(agent, "brisa_update_task", new
        {
            taskId = id,
            title = "Editada por el agente",
            scheduledDate = "2026-10-18",
            dueDate = "2026-10-25",
            notes = "Notas nuevas",
            priority = "HIGH",
            colorHex = "#F6DDCE",
            version,
        });
        Assert.Equal("Editada por el agente", edited.GetProperty("title").GetString());
        Assert.Equal("2026-10-25", edited.GetProperty("dueDate").GetString());
        Assert.Equal("HIGH", edited.GetProperty("priority").GetString());
        Assert.NotEqual(version, edited.GetProperty("version").GetString());
        Assert.Equal(
            "brisa.task.changed",
            await ErrorCodeAsync(agent, "brisa_update_task", new { taskId = id, title = "Con versión vieja", scheduledDate = "2026-10-18", version }));
        Assert.Equal(
            "brisa.task.version_required",
            await ErrorCodeAsync(agent, "brisa_update_task", new { taskId = id, title = "Sin versión legible", scheduledDate = "2026-10-18", version = "no-es-un-numero" }));
        Assert.Equal(
            "brisa.task.day_after_deadline",
            await ErrorCodeAsync(agent, "brisa_update_task", new
            {
                taskId = id,
                title = "Día tras el límite",
                scheduledDate = "2026-10-30",
                dueDate = "2026-10-25",
                version = edited.GetProperty("version").GetString(),
            }));
        var stored = (await WebListAsync(web)).Single(t => t.GetProperty("id").GetString() == id);
        Assert.Equal("Editada por el agente", stored.GetProperty("title").GetString());

        // Leer por páginas y la lectura incremental que informa lo eliminado, como la web.
        await OkAsync(agent, "brisa_create_task", new { title = "Segunda", scheduledDate = "2026-10-18" });
        var page = await OkAsync(agent, "brisa_list_tasks", new { page = 1, pageSize = 1 });
        Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.True(page.GetProperty("totalCount").GetInt32() >= 3);
        var since = edited.GetProperty("updatedAt").GetDateTimeOffset().AddSeconds(-1).ToString("O");
        var removed = await OkAsync(agent, "brisa_delete_task", new { taskId = id });
        Assert.NotNull(removed.GetProperty("undoId").GetString());
        Assert.DoesNotContain(await ListIdsAsync(agent), listed => listed == id);
        var changes = await ListAsync(agent, new { updatedSince = since });
        Assert.True(changes.Single(t => t.GetProperty("id").GetString() == id).TryGetProperty("deletedAt", out _));

        // La actividad del agente queda registrada sin el contenido de las tareas.
        var activity = await _kit.GetJsonAsync(web, $"/api/agents/grants/{grant.GrantId}/activity");
        Assert.Contains("brisa_create_task", activity.EnumerateArray().Select(x => x.GetProperty("tool").GetString()));
        Assert.DoesNotContain(title, activity.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("Notas nuevas", activity.GetRawText(), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- Áreas funcionales: marcar y deshacer

    [RequiresPostgresFact]
    public async Task Completing_reopening_deleting_and_undoing_follow_the_web_rules()
    {
        var person = await NewAccountAsync("deshacer", Access, Manage);
        var web = await _kit.SessionAsync(person.Email, person.Password);
        var agent = (await _kit.ConnectAsync(web, "read", "write", "delete")).Token;
        var created = await OkAsync(agent, "brisa_create_task", new { title = "Para deshacer", scheduledDate = "2026-10-18" });
        var id = created.GetProperty("id").GetString()!;

        // Marcar fija «completedAt» en el servidor y devuelve el «undoId»; pedir el mismo estado no cambia nada.
        var done = await OkAsync(agent, "brisa_set_task_completed", new { taskId = id, completed = true });
        Assert.True(done.GetProperty("task").GetProperty("completed").GetBoolean());
        Assert.True(done.TryGetProperty("undoId", out _));

        // El instante se lee de lo guardado (la base conserva microsegundos; la respuesta inmediata trae más precisión).
        var completedAt = (await ListAsync(agent)).Single(t => t.GetProperty("id").GetString() == id).GetProperty("completedAt").GetDateTimeOffset();
        var repeated = await OkAsync(agent, "brisa_set_task_completed", new { taskId = id, completed = true });
        Assert.False(repeated.TryGetProperty("undoId", out _));
        Assert.Equal(completedAt, repeated.GetProperty("task").GetProperty("completedAt").GetDateTimeOffset());

        var reopened = await OkAsync(agent, "brisa_set_task_completed", new { taskId = id, completed = false });
        Assert.False(reopened.GetProperty("task").GetProperty("completed").GetBoolean());
        Assert.False(reopened.GetProperty("task").TryGetProperty("completedAt", out _));
        var reopenUndo = reopened.GetProperty("undoId").GetString();

        // Deshacer restaura el estado exacto, incluido el instante de cierre, y se usa una sola vez.
        var restored = await OkAsync(agent, "brisa_undo_change", new { undoId = reopenUndo });
        Assert.True(restored.GetProperty("completed").GetBoolean());
        Assert.Equal(completedAt, restored.GetProperty("completedAt").GetDateTimeOffset());
        Assert.Equal("brisa.undo.used", await ErrorCodeAsync(agent, "brisa_undo_change", new { undoId = reopenUndo }));

        // Eliminar se deshace; si la tarea cambió después, deshacer se rechaza y no pisa la edición.
        var deleted = await OkAsync(agent, "brisa_delete_task", new { taskId = id });
        Assert.Equal(id, deleted.GetProperty("taskId").GetString());
        Assert.DoesNotContain(await ListIdsAsync(agent), listed => listed == id);
        Assert.Equal("brisa.task.not_found", await ErrorCodeAsync(agent, "brisa_set_task_completed", new { taskId = id, completed = false }));
        await OkAsync(agent, "brisa_undo_change", new { undoId = deleted.GetProperty("undoId").GetString() });
        Assert.Contains(await ListIdsAsync(agent), listed => listed == id);

        var again = await OkAsync(agent, "brisa_set_task_completed", new { taskId = id, completed = false });
        var current = (await ListAsync(agent)).Single(t => t.GetProperty("id").GetString() == id);
        await OkAsync(agent, "brisa_update_task", new
        {
            taskId = id,
            title = "Editada después",
            scheduledDate = "2026-10-18",
            version = current.GetProperty("version").GetString(),
        });
        Assert.Equal("brisa.undo.stale", await ErrorCodeAsync(agent, "brisa_undo_change", new { undoId = again.GetProperty("undoId").GetString() }));
        var final = (await ListAsync(agent)).Single(t => t.GetProperty("id").GetString() == id);
        Assert.Equal("Editada después", final.GetProperty("title").GetString());
        Assert.False(final.GetProperty("completed").GetBoolean());

        // Lo mismo se ve desde la web de la misma persona.
        Assert.Equal("Editada después", (await WebListAsync(web)).Single(t => t.GetProperty("id").GetString() == id).GetProperty("title").GetString());
    }

    // ---------------------------------------------------------------- Áreas funcionales: ajustes

    [RequiresPostgresFact]
    public async Task Settings_are_read_only_for_agents_and_the_web_so_the_zone_is_only_changed_in_my_account()
    {
        var person = await NewAccountAsync("zona", Access, Manage);
        var web = await _kit.SessionAsync(person.Email, person.Password);
        var agent = (await _kit.ConnectAsync(web, "read", "write", "delete")).Token;
        var task = await OkAsync(agent, "brisa_create_task", new { title = "Fecha intacta", scheduledDate = "2026-10-18", dueDate = "2026-10-30" });

        // La zona vigente se lee (la predeterminada mientras «Mi cuenta» no tenga una); no existe herramienta ni endpoint para cambiarla.
        var before = await OkAsync(agent, "brisa_get_settings");
        Assert.Equal("America/Costa_Rica", before.GetProperty("timeZoneId").GetString());
        Assert.DoesNotContain("brisa_update_settings", await _kit.ToolNamesAsync(agent));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await QaSupport.StatusOfAsync(web, HttpMethod.Put, "/api/brisa/settings", new { timeZoneId = "America/New_York" }));
        Assert.Equal("America/Costa_Rica", (await OkAsync(agent, "brisa_get_settings")).GetProperty("timeZoneId").GetString());

        // Las fechas de las tareas no se tocan.
        var after = (await ListAsync(agent)).Single(t => t.GetProperty("id").GetString() == task.GetProperty("id").GetString());
        Assert.Equal("2026-10-18", after.GetProperty("scheduledDate").GetString());
        Assert.Equal("2026-10-30", after.GetProperty("dueDate").GetString());
    }

    [RequiresPostgresFact]
    public async Task The_agent_reads_the_zone_of_its_own_person_live_and_an_invalid_or_missing_one_falls_back_without_failing()
    {
        var ana = await NewAccountAsync("zonaAna", Access, Manage);
        var beto = await NewAccountAsync("zonaBeto", Access, Manage);
        await SetAccountZoneAsync(ana.Id, "Asia/Tokyo");
        var agentAna = (await _kit.ConnectAsync(await _kit.SessionAsync(ana.Email, ana.Password), "read", "write")).Token;
        var agentBeto = (await _kit.ConnectAsync(await _kit.SessionAsync(beto.Email, beto.Password), "read", "write")).Token;

        // Cada agente ve la zona de su propia persona; la de Ana no llega al agente de Beto (que no eligió y usa la predeterminada).
        var settings = await OkAsync(agentAna, "brisa_get_settings");
        Assert.Equal("Asia/Tokyo", settings.GetProperty("timeZoneId").GetString());
        Assert.Equal("America/Costa_Rica", (await OkAsync(agentBeto, "brisa_get_settings")).GetProperty("timeZoneId").GetString());

        // El «hoy» de una tarea nueva sale de esa zona, igual que en la web.
        var created = await OkAsync(agentAna, "brisa_create_task", new { title = "Con la zona de Mi cuenta" });
        Assert.Equal(settings.GetProperty("today").GetString(), created.GetProperty("scheduledDate").GetString());
        var web = await _kit.SessionAsync(ana.Email, ana.Password);
        using var viaWeb = await QaSupport.SendAsync(web, HttpMethod.Get, "/api/brisa/settings");
        Assert.Equal("Asia/Tokyo", JsonDocument.Parse(await viaWeb.Content.ReadAsStringAsync()).RootElement.GetProperty("timeZoneId").GetString());

        // Se lee en cada llamada: cambiar la zona en Mi cuenta se ve de inmediato con el mismo token.
        await SetAccountZoneAsync(ana.Id, "Europe/Madrid");
        Assert.Equal("Europe/Madrid", (await OkAsync(agentAna, "brisa_get_settings")).GetProperty("timeZoneId").GetString());

        // Una zona que no pasa la regla de Identity (o ya no existe) o la ausencia de zona caen al respaldo sin romper al agente.
        foreach (var invalid in new string?[] { "Marte/Fobos", "../../etc/passwd", "America/Costa Rica", new string('a', 64), null })
        {
            await SetAccountZoneAsync(ana.Id, invalid);
            var fallback = await OkAsync(agentAna, "brisa_get_settings");
            Assert.Equal("America/Costa_Rica", fallback.GetProperty("timeZoneId").GetString());
            Assert.Contains(await ListIdsAsync(agentAna), id => id == created.GetProperty("id").GetString());
        }

        // La zona no concede nada: el agente de solo lectura sigue sin poder escribir aunque su persona tenga zona.
        await SetAccountZoneAsync(ana.Id, "Asia/Tokyo");
        var readOnly = (await _kit.ConnectAsync(await _kit.SessionAsync(ana.Email, ana.Password), "read")).Token;
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(readOnly, "tools/call", new { name = "brisa_create_task", arguments = new { title = "No debería" } })));
    }

    // ---------------------------------------------------------------- Áreas funcionales: importación

    [RequiresPostgresFact]
    public async Task Import_previews_validates_all_or_nothing_never_overwrites_and_reverts_like_the_web()
    {
        var person = await NewAccountAsync("importa", Access, Manage);
        var web = await _kit.SessionAsync(person.Email, person.Password);
        var agent = (await _kit.ConnectAsync(web, "read", "write", "delete")).Token;
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        // Archivo inválido (día posterior a la fecha límite): se rechaza todo el lote, con el mismo informe que la web.
        var invalid = Archive(first, second, "2026-10-25");
        var rejected = await OkAsync(agent, "brisa_import_tasks", new { content = invalid });
        Assert.False(rejected.GetProperty("accepted").GetBoolean());
        Assert.Equal(0, rejected.GetProperty("toCreate").GetInt32());
        using (var viaWeb = await QaSupport.SendAsync(web, HttpMethod.Post, "/api/brisa/import", new { content = invalid, dryRun = false }))
        {
            var webReport = JsonDocument.Parse(await viaWeb.Content.ReadAsStringAsync()).RootElement;
            Assert.False(webReport.GetProperty("accepted").GetBoolean());
            Assert.Equal(
                webReport.GetProperty("errors")[0].GetProperty("message").GetString(),
                rejected.GetProperty("errors")[0].GetProperty("message").GetString());
        }

        Assert.DoesNotContain(await ListIdsAsync(agent), id => id == first.ToString());
        var notJson = await OkAsync(agent, "brisa_preview_import", new { content = "esto no es JSON" });
        Assert.False(notJson.GetProperty("accepted").GetBoolean());

        // Vista previa: totales, avisos (prioridad desconocida → Media) y nada escrito.
        var valid = Archive(first, second, "2026-10-15");
        var preview = await OkAsync(agent, "brisa_preview_import", new { content = valid });
        Assert.True(preview.GetProperty("accepted").GetBoolean());
        Assert.True(preview.GetProperty("dryRun").GetBoolean());
        Assert.Equal(2, preview.GetProperty("totals").GetProperty("records").GetInt32());
        Assert.Equal(2, preview.GetProperty("toCreate").GetInt32());
        Assert.Single(preview.GetProperty("warnings").EnumerateArray());
        Assert.DoesNotContain(await ListIdsAsync(agent), id => id == first.ToString());
        Assert.False(preview.TryGetProperty("batchId", out _));

        // Importación definitiva, con su lote; reimportar no duplica y un id igual con otro contenido se omite sin sobrescribir.
        var imported = await OkAsync(agent, "brisa_import_tasks", new { content = valid });
        Assert.Equal(2, imported.GetProperty("toCreate").GetInt32());
        var batchId = imported.GetProperty("batchId").GetString();
        Assert.Contains(await ListIdsAsync(agent), id => id == first.ToString());
        Assert.Contains(await WebListAsync(web), t => t.GetProperty("id").GetString() == first.ToString());
        var again = await OkAsync(agent, "brisa_import_tasks", new { content = valid });
        Assert.Equal(0, again.GetProperty("toCreate").GetInt32());
        Assert.Equal(2, again.GetProperty("alreadyExisting").GetInt32());
        var different = await OkAsync(agent, "brisa_import_tasks", new { content = Archive(first, second, "2026-10-16") });
        Assert.Equal(1, different.GetProperty("withDifferences").GetInt32());
        Assert.Contains(
            (await OkAsync(agent, "brisa_list_import_batches")).EnumerateArray(),
            batch => batch.GetProperty("id").GetString() == batchId && batch.GetProperty("taskCount").GetInt32() == 2);

        // Revertir quita lo que el lote creó, una sola vez; un lote inexistente es «no encontrado».
        Assert.Equal("brisa.import.not_found", await ErrorCodeAsync(agent, "brisa_revert_import", new { batchId = Guid.NewGuid() }));
        var reverted = await OkAsync(agent, "brisa_revert_import", new { batchId });
        Assert.Equal(2, reverted.GetProperty("reverted").GetInt32());
        Assert.Equal(0, reverted.GetProperty("kept").GetInt32());
        Assert.DoesNotContain(await ListIdsAsync(agent), id => id == first.ToString());
        Assert.Equal("brisa.import.already_reverted", await ErrorCodeAsync(agent, "brisa_revert_import", new { batchId }));
        Assert.True((await OkAsync(agent, "brisa_list_import_batches")).EnumerateArray()
            .Single(batch => batch.GetProperty("id").GetString() == batchId).TryGetProperty("revertedAt", out _));
    }

    // ---------------------------------------------------------------- Revocación

    [RequiresPostgresFact]
    public async Task Lowering_or_revoking_a_grant_takes_effect_immediately_and_the_token_is_useless_on_the_web_api()
    {
        var person = await NewAccountAsync("revoca", Access, Manage);
        var session = await _kit.SessionAsync(person.Email, person.Password);
        var grant = await _kit.ConnectAsync(session, "read", "write", "delete");
        var created = await OkAsync(grant.Token, "brisa_create_task", new { title = "Antes de bajar el nivel", scheduledDate = "2026-10-18" });
        var taskId = created.GetProperty("id").GetString();

        // Bajar el nivel desde la pantalla de Agentes: la lista se reduce y las escrituras dejan de funcionar.
        using (var down = await _kit.SetScopesAsync(session, grant.GrantId, "read"))
        {
            Assert.Equal(HttpStatusCode.OK, down.StatusCode);
        }

        Assert.Equal(Sorted(ReadTools), Sorted(await _kit.ToolNamesAsync(grant.Token)));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(grant.Token, "tools/call", new { name = "brisa_delete_task", arguments = new { taskId } })));
        Assert.True(AgentsKit.IsFailure(await _kit.McpAsync(grant.Token, "tools/call", new { name = "brisa_set_task_completed", arguments = new { taskId, completed = true } })));
        var untouched = (await ListAsync(grant.Token)).Single(t => t.GetProperty("id").GetString() == taskId);
        Assert.False(untouched.GetProperty("completed").GetBoolean());

        // Subirlo de nuevo también surte efecto al instante.
        using (var up = await _kit.SetScopesAsync(session, grant.GrantId, "read", "write"))
        {
            Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        }

        await OkAsync(grant.Token, "brisa_set_task_completed", new { taskId, completed = true });

        // El token de agente no sirve en la API web de Brisa.
        using var bearer = new HttpRequestMessage(HttpMethod.Get, TasksPath);
        bearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", grant.Token);
        using var onWeb = await _kit.Anonymous().SendAsync(bearer);
        Assert.Equal(HttpStatusCode.Unauthorized, onWeb.StatusCode);

        // Revocar corta todo: ni listar herramientas ni llamarlas.
        using (var revoke = await _kit.RevokeGrantAsync(session, grant.GrantId))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        }

        using var list = await _kit.PostMcpAsync(grant.Token, "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        using var call = await _kit.PostMcpAsync(grant.Token, "tools/call", new { name = "brisa_list_tasks", arguments = new { } });
        Assert.Equal(HttpStatusCode.Unauthorized, call.StatusCode);
    }

    // ---------------------------------------------------------------- Apoyo

    private sealed record Account(Guid Id, Guid RoleId, string Email, string Password);

    /// <summary>Un archivo de importación con dos tareas; <paramref name="secondDay"/> permite volverlo inválido o distinto.</summary>
    private static string Archive(Guid first, Guid second, string secondDay) =>
        $$"""
        [
         {"id":"{{first}}","title":"Importada uno","details":"","scheduledDate":"2026-10-18","priority":"HIGH","colorHex":"#F6DDCE","dueDate":"","completed":false,"createdAt":1792278000000},
         {"id":"{{second}}","title":"Importada dos","details":"","scheduledDate":"{{secondDay}}","priority":"URGENT","colorHex":"#DCEAF4","dueDate":"2026-10-20","completed":true,"createdAt":1792022400000}
        ]
        """;

    private async Task<JsonElement> OkAsync(string token, string tool, object? arguments = null)
    {
        var outcome = await _kit.CallAsync(token, tool, arguments);
        Assert.False(outcome.IsError, $"{tool}: {outcome.Text}");
        return JsonDocument.Parse(outcome.Text).RootElement.Clone();
    }

    private async Task<string> ErrorCodeAsync(string token, string tool, object? arguments = null)
    {
        var outcome = await _kit.CallAsync(token, tool, arguments);
        Assert.True(outcome.IsError, $"{tool} debía fallar y respondió: {outcome.Text}");
        return JsonDocument.Parse(outcome.Text).RootElement.GetProperty("error").GetProperty("code").GetString()!;
    }

    /// <summary>La web y el agente rechazan el mismo cuerpo con el mismo código de error.</summary>
    private async Task AssertSameCodeAsAsync(HttpClient web, string agent, string expected, object body)
    {
        using var response = await QaSupport.SendAsync(web, HttpMethod.Post, TasksPath, body);
        var webCode = (await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest)).GetProperty("code").GetString();
        Assert.Equal(expected, webCode);
        Assert.Equal(expected, await ErrorCodeAsync(agent, "brisa_create_task", body));
    }

    private async Task<List<JsonElement>> ListAsync(string token, object? arguments = null) =>
        (await OkAsync(token, "brisa_list_tasks", arguments)).GetProperty("items").EnumerateArray().Select(t => t.Clone()).ToList();

    private async Task<List<string>> ListIdsAsync(string token, object? arguments = null) =>
        (await ListAsync(token, arguments)).Select(t => t.GetProperty("id").GetString()!).ToList();

    private async Task<List<string>> ListTitlesAsync(string token) =>
        (await ListAsync(token, new { pageSize = 100 })).Select(t => t.GetProperty("title").GetString()!).ToList();

    private static async Task<List<JsonElement>> WebListAsync(HttpClient web)
    {
        using var response = await QaSupport.SendAsync(web, HttpMethod.Get, TasksPath + "?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("items").EnumerateArray().Select(t => t.Clone()).ToList();
    }

    /// <summary>Crea una cuenta con un rol propio que tiene exactamente estos permisos (se pueden cambiar después).</summary>
    private async Task<Account> NewAccountAsync(string label, params string[] permissionCodes)
    {
        _ = _kit.Factory.Server;
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();

        var roleName = $"QA BrisaAg {Guid.NewGuid():N}"[..24];
        var role = new AppRole
        {
            Name = roleName,
            NormalizedName = roleName.ToUpperInvariant(),
            Description = "Rol de prueba de agentes de Brisa",
            IsSystemRole = false,
        };
        db.Roles.Add(role);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"qa.brisaagent.{label}.{suffix}@pastel.test";
        var password = $"Qa-BrisaAgent-{suffix}-Passphrase-2026!";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = $"QA Brisa agentes {label}",
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { User = user, RoleId = role.Id });
        await db.SaveChangesAsync();

        await SetPermissionsAsync(role.Id, permissionCodes);
        return new Account(user.Id, role.Id, email, password);
    }

    /// <summary>Guarda la zona de «Mi cuenta» directamente en la base (también valores que la API rechazaría).</summary>
    private async Task SetAccountZoneAsync(Guid userId, string? timeZoneId)
    {
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.TimeZoneId, timeZoneId));
    }

    /// <summary>Deja al rol con exactamente estos permisos (los efectivos de la cuenta cambian en la siguiente petición).</summary>
    private async Task SetPermissionsAsync(Guid roleId, params string[] codes)
    {
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.RolePermissions.RemoveRange(await db.RolePermissions.Where(rp => rp.RoleId == roleId).ToListAsync());
        var permissionIds = await db.Permissions.Where(p => codes.Contains(p.Code)).Select(p => p.Id).ToListAsync();
        Assert.Equal(codes.Length, permissionIds.Count);
        foreach (var permissionId in permissionIds)
        {
            db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionId = permissionId });
        }

        await db.SaveChangesAsync();
    }
}
