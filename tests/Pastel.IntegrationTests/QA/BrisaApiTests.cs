using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Brisa.Domain;
using Pastel.Modules.Brisa.Persistence;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Pruebas esenciales de Etapa 1 de Brisa (ficha §8, pruebas 2, 3, 4, 6 y 7) contra la API real y la base aislada
/// <c>pastel_integration_tests</c>. Las cuentas se crean una sola vez por fixture: el limitador de autenticación admite
/// 12 inicios de sesión por minuto y TestServer comparte IP.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class BrisaApiTests : IClassFixture<IdentityApiFactory>
{
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";
    private const string TasksPath = "/api/brisa/tasks";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Actors? _actors;

    private readonly IdentityApiFactory _factory;

    public BrisaApiTests(IdentityApiFactory factory) => _factory = factory;

    private sealed record Actors(HttpClient A, HttpClient B, HttpClient Member, HttpClient Reader);

    // ---------------------------------------------------------------- Prueba 7: permisos

    [RequiresPostgresFact]
    public async Task Anonymous_gets_401_and_a_person_without_brisa_access_gets_403()
    {
        var actors = await ActorsAsync();
        using var anonymous = QaSupport.NewClient(_factory);

        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, TasksPath));
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Get, $"{TasksPath}/{Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(actors.Member, HttpMethod.Get, TasksPath));
        Assert.Equal(
            HttpStatusCode.Forbidden,
            await QaSupport.StatusOfAsync(actors.Member, HttpMethod.Post, TasksPath, new { title = "No debería crearse" }));

        // Sin brisa.access el 403 lleva un código propio («Brisa no activada»); un lector sin gestión recibe el genérico.
        using var notActivated = await QaSupport.SendAsync(actors.Member, HttpMethod.Get, TasksPath);
        Assert.Equal("brisa.access.not_activated", (await QaSupport.AssertProblemAsync(notActivated, HttpStatusCode.Forbidden)).GetProperty("code").GetString());
        using var notActivatedWrite = await QaSupport.SendAsync(actors.Member, HttpMethod.Post, TasksPath, new { title = "No debería crearse" });
        Assert.Equal("brisa.access.not_activated", (await QaSupport.AssertProblemAsync(notActivatedWrite, HttpStatusCode.Forbidden)).GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(actors.Reader, HttpMethod.Get, TasksPath));
        using var readOnly = await QaSupport.SendAsync(actors.Reader, HttpMethod.Post, TasksPath, new { title = "Solo lectura" });
        Assert.Equal("platform.forbidden", (await QaSupport.AssertProblemAsync(readOnly, HttpStatusCode.Forbidden)).GetProperty("code").GetString());
    }

    // ---------------------------------------------------------------- Prueba 2: aislamiento

    [RequiresPostgresFact]
    public async Task Person_a_never_sees_edits_or_deletes_tasks_of_person_b()
    {
        var actors = await ActorsAsync();
        var created = await CreateTaskAsync(actors.A, "Pendiente solo de A");
        var id = created.GetProperty("id").GetString()!;
        var version = created.GetProperty("version").GetString()!;

        Assert.DoesNotContain(await ListIdsAsync(actors.B), listed => listed == id);

        var edit = new { title = "Editada por B", scheduledDate = "2026-10-18", version };
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.B, HttpMethod.Put, $"{TasksPath}/{id}", edit));
        Assert.Equal(
            HttpStatusCode.NotFound,
            await QaSupport.StatusOfAsync(actors.B, HttpMethod.Put, $"{TasksPath}/{id}/completed", new { completed = true }));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.B, HttpMethod.Post, $"{TasksPath}/{id}/delete"));

        // La tarea de A quedó intacta.
        Assert.Contains(await ListIdsAsync(actors.A), listed => listed == id);
    }

    // ---------------------------------------------------------------- Prueba 3: «Deshacer» seguro

    [RequiresPostgresFact]
    public async Task Undo_restores_the_exact_previous_state_once_only_for_its_owner_and_never_over_later_changes()
    {
        var actors = await ActorsAsync();
        var created = await CreateTaskAsync(actors.A, "Para deshacer");
        var id = created.GetProperty("id").GetString()!;
        var completedPath = $"{TasksPath}/{id}/completed";

        await ActAsync(actors.A, HttpMethod.Put, completedPath, new { completed = true });
        var completedAt = (await FindAsync(actors.A, id)).GetProperty("completedAt").GetDateTimeOffset();
        var reopened = await ActAsync(actors.A, HttpMethod.Put, completedPath, new { completed = false });
        var reopenUndo = $"/api/brisa/undo/{reopened.GetProperty("undoId").GetString()}";

        // La reversión es solo de su dueño.
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.B, HttpMethod.Post, reopenUndo));

        // Restaura el estado exacto, incluido el instante de cierre, y se usa una sola vez.
        var restored = await ActAsync(actors.A, HttpMethod.Post, reopenUndo);
        Assert.True(restored.GetProperty("completed").GetBoolean());
        Assert.Equal(completedAt, restored.GetProperty("completedAt").GetDateTimeOffset());
        await AssertConflictAsync(actors.A, reopenUndo, "brisa.undo.used");

        // Deshacer una eliminación devuelve la tarea.
        var deleted = await ActAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{id}/delete");
        await ActAsync(actors.A, HttpMethod.Post, $"/api/brisa/undo/{deleted.GetProperty("undoId").GetString()}");

        // Si la tarea cambió después de la acción, se rechaza y no se pisa la edición.
        var again = await ActAsync(actors.A, HttpMethod.Put, completedPath, new { completed = false });
        var current = await FindAsync(actors.A, id);
        var edit = new { title = "Editada después", scheduledDate = "2026-10-18", version = current.GetProperty("version").GetString() };
        await ActAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}", edit);
        await AssertConflictAsync(actors.A, $"/api/brisa/undo/{again.GetProperty("undoId").GetString()}", "brisa.undo.stale");
        var final = await FindAsync(actors.A, id);
        Assert.Equal("Editada después", final.GetProperty("title").GetString());
        Assert.False(final.GetProperty("completed").GetBoolean());
    }

    // ---------------------------------------------------------------- Prueba 4: borrado lógico, updatedSince y concurrencia

    [RequiresPostgresFact]
    public async Task Soft_delete_incremental_read_and_concurrency_conflict()
    {
        var actors = await ActorsAsync();
        var created = await CreateTaskAsync(actors.A, "Para borrar y editar");
        var id = created.GetProperty("id").GetString()!;
        var version = created.GetProperty("version").GetString()!;
        var createdAt = created.GetProperty("updatedAt").GetDateTimeOffset();

        // Concurrencia: la primera edición con la versión vigente pasa; repetir con la versión vieja devuelve 409 claro.
        var body = new { title = "Editada", scheduledDate = "2026-10-18", version };
        using var first = await QaSupport.SendAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}", body);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var stale = await QaSupport.SendAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}", body);
        var problem = await QaSupport.AssertProblemAsync(stale, HttpStatusCode.Conflict);
        Assert.Equal("brisa.task.changed", problem.GetProperty("code").GetString());

        // Borrado lógico: deja de listarse, pero la lectura incremental lo informa con su fecha de borrado.
        using var deleted = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{id}/delete");
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.DoesNotContain(await ListIdsAsync(actors.A), listed => listed == id);

        var since = Uri.EscapeDataString(createdAt.AddSeconds(-1).ToString("O"));
        var changes = await ListAsync(actors.A, $"?updatedSince={since}");
        var change = changes.Single(item => item.GetProperty("id").GetString() == id);
        Assert.NotEqual(JsonValueKind.Null, change.GetProperty("deletedAt").ValueKind);

        // Solo cambios: con un instante posterior al borrado ya no aparece.
        var after = Uri.EscapeDataString(change.GetProperty("updatedAt").GetDateTimeOffset().AddSeconds(1).ToString("O"));
        Assert.DoesNotContain(await ListAsync(actors.A, $"?updatedSince={after}"), item => item.GetProperty("id").GetString() == id);
    }

    // ---------------------------------------------------------------- Prueba 6: importación

    [RequiresPostgresFact]
    public async Task Import_is_all_or_nothing_previewable_idempotent_and_reversible()
    {
        var actors = await ActorsAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        string Archive(string secondDay) =>
            $$"""
            [
             {"id":"{{first}}","title":"Importada uno","details":"","scheduledDate":"2026-10-18","priority":"HIGH","colorHex":"#F6DDCE","dueDate":"","completed":false,"createdAt":1792278000000},
             {"id":"{{second}}","title":"Importada dos","details":"","scheduledDate":"{{secondDay}}","priority":"URGENT","colorHex":"#DCEAF4","dueDate":"2026-10-20","completed":true,"createdAt":1792022400000}
            ]
            """;

        // Archivo inválido (día posterior a la fecha límite): se rechaza todo el lote y no se crea nada.
        var rejected = await PostImportAsync(actors.A, Archive("2026-10-25"), dryRun: false);
        Assert.False(rejected.GetProperty("accepted").GetBoolean());
        Assert.Equal(0, rejected.GetProperty("toCreate").GetInt32());
        Assert.DoesNotContain(await ListIdsAsync(actors.A), listed => listed == first.ToString());

        // Vista previa: con totales y sin escribir nada.
        var preview = await PostImportAsync(actors.A, Archive("2026-10-15"), dryRun: true);
        Assert.True(preview.GetProperty("accepted").GetBoolean());
        Assert.Equal(2, preview.GetProperty("totals").GetProperty("records").GetInt32());
        Assert.Equal(2, preview.GetProperty("toCreate").GetInt32());
        Assert.Single(preview.GetProperty("warnings").EnumerateArray()); // prioridad URGENT → Media con aviso
        Assert.DoesNotContain(await ListIdsAsync(actors.A), listed => listed == first.ToString());

        // Importación definitiva y reimportación idempotente.
        var imported = await PostImportAsync(actors.A, Archive("2026-10-15"), dryRun: false);
        Assert.Equal(2, imported.GetProperty("toCreate").GetInt32());
        var batchId = imported.GetProperty("batchId").GetString()!;
        Assert.Contains(await ListIdsAsync(actors.A), listed => listed == first.ToString());

        var again = await PostImportAsync(actors.A, Archive("2026-10-15"), dryRun: false);
        Assert.Equal(0, again.GetProperty("toCreate").GetInt32());
        Assert.Equal(2, again.GetProperty("alreadyExisting").GetInt32());

        // El mismo id con contenido distinto se omite y no se sobrescribe.
        var changed = await PostImportAsync(actors.A, Archive("2026-10-16"), dryRun: false);
        Assert.Equal(1, changed.GetProperty("withDifferences").GetInt32());

        // Otra persona puede importar el mismo archivo: los ids se resuelven por dueño.
        var other = await PostImportAsync(actors.B, Archive("2026-10-15"), dryRun: false);
        Assert.Equal(2, other.GetProperty("toCreate").GetInt32());

        // Reversión: quita lo creado por el lote (borrado lógico) y no se puede repetir.
        using var revert = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"/api/brisa/import/{batchId}/revert");
        Assert.Equal(HttpStatusCode.OK, revert.StatusCode);
        Assert.DoesNotContain(await ListIdsAsync(actors.A), listed => listed == first.ToString());
        using var repeated = await QaSupport.SendAsync(actors.A, HttpMethod.Post, $"/api/brisa/import/{batchId}/revert");
        await QaSupport.AssertProblemAsync(repeated, HttpStatusCode.Conflict);
    }

    // ---------------------------------------------------------------- Sincronización móvil (ficha §7)

    [RequiresPostgresFact]
    public async Task Create_with_a_client_id_is_idempotent_and_never_leaks_or_collides_across_people()
    {
        var actors = await ActorsAsync();
        var id = Guid.NewGuid().ToString();

        // Ids inválidos: error de validación con código estable.
        foreach (var bad in new[] { "no-es-un-uuid", Guid.Empty.ToString() })
        {
            using var invalid = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { id = bad, title = "Id inválido" });
            var problem = await QaSupport.AssertProblemAsync(invalid, HttpStatusCode.BadRequest);
            Assert.Equal("brisa.task.id_invalid", problem.GetProperty("code").GetString());
        }

        // Antes de existir, el id de A no es distinguible de uno cualquiera para B.
        using var unknownToB = await QaSupport.SendAsync(actors.B, HttpMethod.Get, $"{TasksPath}/{id}");
        Assert.Equal("brisa.task.not_found", (await QaSupport.AssertProblemAsync(unknownToB, HttpStatusCode.NotFound)).GetProperty("code").GetString());

        // Primera creación: 201 con el id del cliente. Reintentos (aun con otro cuerpo): 200, misma tarea, sin sobrescribir.
        using var first = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { id, title = "Creada sin conexión", scheduledDate = "2026-10-18" });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var created = ParseBody(await first.Content.ReadAsStringAsync());
        Assert.Equal(id, created.GetProperty("id").GetString());

        using var retry = await QaSupport.SendAsync(
            actors.A, HttpMethod.Post, TasksPath, new { id = id.ToUpperInvariant(), title = "Otro título", scheduledDate = "2026-10-19" });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var replay = ParseBody(await retry.Content.ReadAsStringAsync());
        Assert.Equal("Creada sin conexión", replay.GetProperty("title").GetString());
        Assert.Equal(created.GetProperty("version").GetString(), replay.GetProperty("version").GetString());
        Assert.Equal(created.GetProperty("updatedAt").GetDateTimeOffset(), replay.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.Single(await ListIdsAsync(actors.A), listed => listed == id);

        // El mismo UUID en la cuenta de B es otra tarea de B: no choca ni toca la de A.
        using var other = await QaSupport.SendAsync(actors.B, HttpMethod.Post, TasksPath, new { id, title = "Tarea de B", scheduledDate = "2026-10-18" });
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        Assert.Equal("Creada sin conexión", (await GetAsync(actors.A, id)).GetProperty("title").GetString());
        Assert.Equal("Tarea de B", (await GetAsync(actors.B, id)).GetProperty("title").GetString());

        // La validación de siempre sigue vigente aunque llegue un id.
        using var late = await QaSupport.SendAsync(
            actors.A, HttpMethod.Post, TasksPath, new { id = Guid.NewGuid(), title = "x", scheduledDate = "2026-10-25", dueDate = "2026-10-20" });
        Assert.Equal("brisa.task.day_after_deadline", (await QaSupport.AssertProblemAsync(late, HttpStatusCode.BadRequest)).GetProperty("code").GetString());

        // Al modificar, un id en el cuerpo debe ser el de la ruta.
        var version = created.GetProperty("version").GetString()!;
        Assert.Equal(
            HttpStatusCode.BadRequest,
            await QaSupport.StatusOfAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}", new { id = Guid.NewGuid(), title = "x", scheduledDate = "2026-10-18", version }));
        Assert.Equal(
            HttpStatusCode.OK,
            await QaSupport.StatusOfAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}", new { id, title = "Editada", scheduledDate = "2026-10-18", version }));
    }

    [RequiresPostgresFact]
    public async Task A_deleted_id_is_never_reused_for_creating_and_only_undo_brings_it_back()
    {
        var actors = await ActorsAsync();
        var id = Guid.NewGuid().ToString();
        using var created = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { id, title = "Para eliminar" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var deleted = await ActAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{id}/delete");

        // La lápida se conserva: crear con ese id es 409 con código estable; leerla (GET) la muestra eliminada y editarla es 404.
        using var recreate = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { id, title = "Resucitada" });
        Assert.Equal("brisa.task.id_deleted", (await QaSupport.AssertProblemAsync(recreate, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        Assert.NotEqual(JsonValueKind.Null, (await GetAsync(actors.A, id)).GetProperty("deletedAt").ValueKind);
        Assert.Equal(
            HttpStatusCode.NotFound,
            await QaSupport.StatusOfAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}", new { title = "x", scheduledDate = "2026-10-18", version = "1" }));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}/completed", new { completed = true }));

        // «Deshacer» sigue siendo la única vía de vuelta y no se rompe por el intento de recrear.
        var restored = await ActAsync(actors.A, HttpMethod.Post, $"/api/brisa/undo/{deleted.GetProperty("undoId").GetString()}");
        Assert.Equal(JsonValueKind.Null, restored.GetProperty("deletedAt").ValueKind);
        using var again = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { id, title = "Reintento" });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Client_completion_instants_are_bounded_preserved_and_only_apply_to_done_tasks()
    {
        var actors = await ActorsAsync();
        var baseline = DateTimeOffset.UtcNow.AddDays(-3);
        var closed = new DateTimeOffset(baseline.Year, baseline.Month, baseline.Day, baseline.Hour, baseline.Minute, baseline.Second, TimeSpan.Zero);
        var closedText = closed.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

        // Nunca futuro, nunca anterior al año 2000 ni sin zona.
        foreach (var bad in new[] { DateTimeOffset.UtcNow.AddDays(1).ToString("O"), "1999-12-31T23:59:59Z", "2026-10-18T10:00:00" })
        {
            using var response = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { title = "Fecha mala", completedAt = bad });
            var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.Equal("brisa.task.completed_at_invalid", problem.GetProperty("code").GetString());
        }

        using var badCreated = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { title = "Creación mala", createdAt = "1999-01-01T00:00:00Z" });
        Assert.Equal("brisa.task.created_at_invalid", (await QaSupport.AssertProblemAsync(badCreated, HttpStatusCode.BadRequest)).GetProperty("code").GetString());

        // Creada ya hecha: conserva el cierre real; sin createdAt nace al cerrarse; el servidor pone UpdatedAt.
        using var done = await QaSupport.SendAsync(actors.A, HttpMethod.Post, TasksPath, new { id = Guid.NewGuid(), title = "Hecha sin conexión", completedAt = closedText });
        Assert.Equal(HttpStatusCode.Created, done.StatusCode);
        var task = ParseBody(await done.Content.ReadAsStringAsync());
        Assert.True(task.GetProperty("completed").GetBoolean());
        Assert.Equal(closed, task.GetProperty("completedAt").GetDateTimeOffset());
        Assert.Equal(closed, task.GetProperty("createdAt").GetDateTimeOffset());
        Assert.True(task.GetProperty("updatedAt").GetDateTimeOffset() > closed.AddDays(2));

        // Abierta → hecha con su instante real; el reintento no cambia nada ni deja «Deshacer»; con completed=false no aplica.
        var open = await CreateTaskAsync(actors.A, "Se cierra después");
        var path = $"{TasksPath}/{open.GetProperty("id").GetString()}/completed";
        var marked = await ActAsync(actors.A, HttpMethod.Put, path, new { completed = true, completedAt = closedText });
        Assert.Equal(closed, marked.GetProperty("task").GetProperty("completedAt").GetDateTimeOffset());
        Assert.NotEqual(JsonValueKind.Null, marked.GetProperty("undoId").ValueKind);
        var retried = await ActAsync(actors.A, HttpMethod.Put, path, new { completed = true, completedAt = closedText });
        Assert.Equal(JsonValueKind.Null, retried.GetProperty("undoId").ValueKind);
        Assert.Equal(
            marked.GetProperty("task").GetProperty("updatedAt").GetDateTimeOffset(),
            retried.GetProperty("task").GetProperty("updatedAt").GetDateTimeOffset());
        using var reopenWithInstant = await QaSupport.SendAsync(actors.A, HttpMethod.Put, path, new { completed = false, completedAt = closedText });
        await QaSupport.AssertProblemAsync(reopenWithInstant, HttpStatusCode.BadRequest);
        using var future = await QaSupport.SendAsync(actors.A, HttpMethod.Put, path, new { completed = true, completedAt = DateTimeOffset.UtcNow.AddHours(1).ToString("O") });
        await QaSupport.AssertProblemAsync(future, HttpStatusCode.BadRequest);

        // Importación: el archivo con cierre real lo conserva; reimportarlo no duplica ni lo da por distinto.
        var importId = Guid.NewGuid();
        var archive = $$"""
            [{"id":"{{importId}}","title":"Importada hecha","details":"","scheduledDate":"2026-10-14","priority":"HIGH","colorHex":"#F5E9B9","dueDate":"","completed":true,"completedAt":{{closed.ToUnixTimeMilliseconds()}},"createdAt":1791936000000}]
            """;
        Assert.Equal(1, (await PostImportAsync(actors.A, archive, dryRun: false)).GetProperty("toCreate").GetInt32());
        Assert.Equal(closed, (await GetAsync(actors.A, importId.ToString())).GetProperty("completedAt").GetDateTimeOffset());
        var again = await PostImportAsync(actors.A, archive, dryRun: false);
        Assert.Equal(1, again.GetProperty("alreadyExisting").GetInt32());
        Assert.Equal(0, again.GetProperty("withDifferences").GetInt32());
    }

    [RequiresPostgresFact]
    public async Task Sync_reads_include_deleted_in_a_stable_order_and_the_cursor_skips_nothing_under_concurrent_changes()
    {
        var actors = await ActorsAsync();
        var ids = new List<string>();
        for (var i = 1; i <= 5; i++)
        {
            ids.Add((await CreateTaskAsync(actors.A, $"Sync {i}")).GetProperty("id").GetString()!);
        }

        // Las cuentas de la clase se comparten: se lee desde un microsegundo antes de la primera tarea de esta prueba
        // para no mezclar pendientes de otras (UpdatedAt de PostgreSQL tiene precisión de microsegundos).
        var since = Uri.EscapeDataString((await GetAsync(actors.A, ids[0])).GetProperty("updatedAt").GetDateTimeOffset().AddTicks(-10).ToString("O"));

        // Un borrado aparece en la lectura incremental, con orden total (updatedAt, id) y cursor de continuación.
        await ActAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{ids[1]}/delete");
        var all = await ListPageAsync(actors.A, $"?updatedSince={since}&pageSize=100");
        var listed = all.GetProperty("items").EnumerateArray().Where(item => ids.Contains(item.GetProperty("id").GetString()!)).ToList();
        Assert.Equal(5, listed.Count);
        Assert.NotEqual(JsonValueKind.Null, listed.Single(item => item.GetProperty("id").GetString() == ids[1]).GetProperty("deletedAt").ValueKind);
        var order = listed.Select(item => (item.GetProperty("updatedAt").GetDateTimeOffset(), item.GetProperty("id").GetString()!)).ToList();
        Assert.Equal(order.OrderBy(x => x.Item1).ThenBy(x => Guid.Parse(x.Item2)).ToList(), order);

        // Se lee de a dos con cursor; entre la primera y la segunda página cambia una tarea ya leída (pasa al final).
        var page = await ListPageAsync(actors.A, $"?updatedSince={since}&pageSize=2");
        var seen = page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString()!).ToList();
        var cursor = page.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        var firstRead = await GetAsync(actors.A, seen[0]);
        await ActAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{seen[0]}", new { title = "Cambió durante la lectura", scheduledDate = "2026-10-18", version = firstRead.GetProperty("version").GetString() });

        while (cursor is not null)
        {
            page = await ListPageAsync(actors.A, $"?updatedSince={since}&pageSize=2&cursor={Uri.EscapeDataString(cursor)}");
            seen.AddRange(page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString()!));
            cursor = page.GetProperty("nextCursor").GetString();
        }

        // Ninguna se salta (por posición se habría perdido la tercera); la editada reaparece al final, y solo ella se repite.
        Assert.Equal(ids.Order().ToList(), seen.Distinct().Where(ids.Contains).Order().ToList());
        Assert.Equal(seen[0], seen[^1]);
        Assert.Equal(1, seen.Count - seen.Distinct().Count());

        // El cursor es estricto y no se mezcla con la paginación por posición.
        foreach (var bad in new[] { "?cursor=basura", $"?cursor={Uri.EscapeDataString(page.GetProperty("nextCursor").GetString() ?? "AAAA")}x!", "?page=2&cursor=AAAA" })
        {
            using var response = await QaSupport.SendAsync(actors.A, HttpMethod.Get, TasksPath + bad);
            Assert.Equal("brisa.tasks.cursor_invalid", (await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        }
    }

    [RequiresPostgresFact]
    public async Task Retrying_delete_and_complete_succeeds_without_changing_the_task_or_leaving_an_undo()
    {
        var actors = await ActorsAsync();
        var created = await CreateTaskAsync(actors.A, "Reintentos");
        var id = created.GetProperty("id").GetString()!;

        var marked = await ActAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}/completed", new { completed = true });
        var markedAgain = await ActAsync(actors.A, HttpMethod.Put, $"{TasksPath}/{id}/completed", new { completed = true });
        Assert.NotEqual(JsonValueKind.Null, marked.GetProperty("undoId").ValueKind);
        Assert.Equal(JsonValueKind.Null, markedAgain.GetProperty("undoId").ValueKind);
        Assert.Equal(marked.GetProperty("task").GetProperty("version").GetString(), markedAgain.GetProperty("task").GetProperty("version").GetString());

        var deleted = await ActAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{id}/delete");
        var afterFirst = await GetAsync(actors.A, id);
        var deletedAgain = await ActAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{id}/delete");
        var afterSecond = await GetAsync(actors.A, id);
        Assert.NotEqual(JsonValueKind.Null, deleted.GetProperty("undoId").ValueKind);
        Assert.Equal(JsonValueKind.Null, deletedAgain.GetProperty("undoId").ValueKind);
        Assert.Equal(id, deletedAgain.GetProperty("taskId").GetString());
        Assert.Equal(afterFirst.GetProperty("version").GetString(), afterSecond.GetProperty("version").GetString());
        Assert.Equal(afterFirst.GetProperty("updatedAt").GetDateTimeOffset(), afterSecond.GetProperty("updatedAt").GetDateTimeOffset());

        // Un id que no es de la persona (o no existe) sigue siendo 404: el reintento no abre una vía para sondear ajenos.
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.B, HttpMethod.Post, $"{TasksPath}/{Guid.NewGuid()}/delete"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(actors.A, HttpMethod.Post, $"{TasksPath}/{Guid.NewGuid()}/delete"));
    }

    // ---------------------------------------------------------------- Zona horaria: la de «Mi cuenta»

    [RequiresPostgresFact]
    public async Task The_zone_is_the_one_of_my_account_then_the_one_stored_before_in_brisa_then_costa_rica_and_brisa_cannot_change_it()
    {
        await ActorsAsync();
        Account account;
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
            account = await CreateUserAsync(db, hasher, "zona", await CreateBrisaRoleAsync(db));
            userId = (await db.Users.SingleAsync(u => u.Email == account.Email)).Id;
        }

        using var client = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(client, account.Email, account.Password);

        // Sin zona en «Mi cuenta» ni guardada antes: Costa Rica.
        Assert.Equal("America/Costa_Rica", (await ActAsync(client, HttpMethod.Get, "/api/brisa/settings")).GetProperty("timeZoneId").GetString());

        // Con la que se guardó antes en Brisa (el valor que ya existía) y «Mi cuenta» sin zona: se respeta.
        using (var scope = _factory.Services.CreateScope())
        {
            var brisa = scope.ServiceProvider.GetRequiredService<BrisaDbContext>();
            brisa.Settings.Add(new BrisaSettings { UserId = userId, TimeZoneId = "America/New_York", UpdatedAt = DateTimeOffset.UtcNow });
            await brisa.SaveChangesAsync();
        }

        Assert.Equal("America/New_York", (await ActAsync(client, HttpMethod.Get, "/api/brisa/settings")).GetProperty("timeZoneId").GetString());

        // Al elegir una en «Mi cuenta» manda esa, y «hoy» sale de ella (Tokio va entre 14 y 19 horas por delante de Nueva York o Costa Rica).
        var tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
        var earliest = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tokyo).DateTime);
        await SaveAccountZoneAsync(client, "Asia/Tokyo");
        var settings = await ActAsync(client, HttpMethod.Get, "/api/brisa/settings");
        var latest = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tokyo).DateTime);
        Assert.Equal("Asia/Tokyo", settings.GetProperty("timeZoneId").GetString());
        Assert.Contains(settings.GetProperty("today").GetString(), new[] { earliest.ToString("yyyy-MM-dd"), latest.ToString("yyyy-MM-dd") });

        // Una tarea sin día nace en el «hoy» de esa zona.
        using (var created = await QaSupport.SendAsync(client, HttpMethod.Post, TasksPath, new { title = "Sin día, zona de Mi cuenta" }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            Assert.Equal(settings.GetProperty("today").GetString(), document.RootElement.GetProperty("scheduledDate").GetString());
        }

        // Brisa ya no escribe la zona: el PUT no existe y lo guardado antes no cambia.
        Assert.Equal(HttpStatusCode.MethodNotAllowed, await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/brisa/settings", new { timeZoneId = "Europe/Madrid" }));
        using (var scope = _factory.Services.CreateScope())
        {
            var brisa = scope.ServiceProvider.GetRequiredService<BrisaDbContext>();
            Assert.Equal("America/New_York", (await brisa.Settings.AsNoTracking().SingleAsync(x => x.UserId == userId)).TimeZoneId);
        }

        // Quitar la zona de «Mi cuenta» vuelve a la guardada antes, y otra persona nunca recibe la de esta.
        await SaveAccountZoneAsync(client, "");
        Assert.Equal("America/New_York", (await ActAsync(client, HttpMethod.Get, "/api/brisa/settings")).GetProperty("timeZoneId").GetString());
        var other = await ActAsync((await ActorsAsync()).B, HttpMethod.Get, "/api/brisa/settings");
        Assert.Equal("America/Costa_Rica", other.GetProperty("timeZoneId").GetString());
    }

    private static async Task SaveAccountZoneAsync(HttpClient client, string timeZoneId)
    {
        using var response = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "QA Brisa zona", timeZoneId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ---------------------------------------------------------------- Apoyo

    private static JsonElement ParseBody(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string id)
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Get, $"{TasksPath}/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ParseBody(await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonElement> ListPageAsync(HttpClient client, string query)
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Get, TasksPath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ParseBody(await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonElement> CreateTaskAsync(HttpClient client, string title)
    {
        using var response = await QaSupport.SendAsync(
            client, HttpMethod.Post, TasksPath, new { title, scheduledDate = "2026-10-18" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> ActAsync(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        using var response = await QaSupport.SendAsync(client, method, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task AssertConflictAsync(HttpClient client, string path, string code)
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, path);
        var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    private static async Task<JsonElement> FindAsync(HttpClient client, string id) =>
        (await ListAsync(client)).Single(item => item.GetProperty("id").GetString() == id);

    private static async Task<JsonElement> PostImportAsync(HttpClient client, string content, bool dryRun)
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/brisa/import", new { content, dryRun });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string query = "")
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Get, TasksPath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("items").EnumerateArray().Select(item => item.Clone()).ToList();
    }

    private static async Task<List<string>> ListIdsAsync(HttpClient client) =>
        (await ListAsync(client)).Select(item => item.GetProperty("id").GetString()!).ToList();

    private async Task<Actors> ActorsAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (_actors is not null)
            {
                return _actors;
            }

            // Acceder a Server arranca el host (migraciones y semillas) antes de tocar la base.
            _ = _factory.Server;
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();

            var roleId = await CreateBrisaRoleAsync(db);
            var a = await CreateUserAsync(db, hasher, "a", roleId);
            var b = await CreateUserAsync(db, hasher, "b", roleId);
            var reader = await CreateUserAsync(db, hasher, "reader", await CreateBrisaRoleAsync(db, "brisa.access"));

            var clientA = QaSupport.NewClient(_factory);
            await QaSupport.LoginAsync(clientA, a.Email, a.Password);
            var clientB = QaSupport.NewClient(_factory);
            await QaSupport.LoginAsync(clientB, b.Email, b.Password);
            var member = QaSupport.NewClient(_factory);
            await QaSupport.LoginAsync(member, MemberEmail, MemberPassword);

            var clientReader = QaSupport.NewClient(_factory);
            await QaSupport.LoginAsync(clientReader, reader.Email, reader.Password);

            _actors = new Actors(clientA, clientB, member, clientReader);
            return _actors;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<Guid> CreateBrisaRoleAsync(IdentityDbContext db, params string[] only)
    {
        string[] codes = only.Length > 0 ? only : ["brisa.access", "brisa.items.manage"];
        var name = $"QA Brisa {Guid.NewGuid():N}"[..20];
        var role = new AppRole
        {
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            Description = "Rol de prueba de QA",
            IsSystemRole = false,
        };
        db.Roles.Add(role);
        var permissionIds = await db.Permissions
            .Where(permission => codes.Contains(permission.Code))
            .Select(permission => permission.Id)
            .ToListAsync();
        Assert.Equal(codes.Length, permissionIds.Count);
        foreach (var permissionId in permissionIds)
        {
            db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
        }

        await db.SaveChangesAsync();
        return role.Id;
    }

    private sealed record Account(string Email, string Password);

    private static async Task<Account> CreateUserAsync(IdentityDbContext db, IPasswordHasher<AppUser> hasher, string label, Guid roleId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"qa.brisa.{label}.{suffix}@pastel.test";
        var password = $"Qa-Brisa-{suffix}-Passphrase-2026!";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = $"QA Brisa {label}",
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { User = user, RoleId = roleId });
        await db.SaveChangesAsync();
        return new Account(email, password);
    }
}
