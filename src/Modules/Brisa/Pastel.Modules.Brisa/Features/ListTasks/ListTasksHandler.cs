using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Brisa.Features.ListTasks;

/// <summary>
/// Lista las tareas de la persona en un orden total y estable: <c>(UpdatedAt, Id)</c> ascendente. Dos formas de paginar: por posición
/// (<c>page</c>, la de siempre) y por <b>cursor</b> (<c>cursor</c>, recomendada para sincronizar: una tarea que cambia durante la lectura
/// pasa al final de la lista sin desplazar a las demás, así que no se salta ninguna).
/// </summary>
internal sealed class ListTasksHandler(BrisaDbContext db, PersonContext people)
{
    public async Task<Result<TaskListPage>> HandleAsync(ListTasksQuery query, CancellationToken cancellationToken)
    {
        var person = await people.GetAsync(cancellationToken);
        if (person.IsFailure)
        {
            return person.Error;
        }

        var me = person.Value;
        var page = PageRequest.Normalize(query.Page, query.PageSize);

        TaskCursor? after = null;
        if (query.Cursor is not null)
        {
            // El cursor ya fija la posición: combinarlo con «page» es un error del cliente, no se adivina.
            if (page.Page != 1 || !TaskCursor.TryDecode(query.Cursor, out var decoded))
            {
                return BrisaErrors.CursorInvalid;
            }

            after = decoded;
        }

        // Solo tareas de la persona. Sin updatedSince: las no eliminadas. Con él: lo que cambió desde entonces, incluidas las eliminadas.
        var tasks = db.Tasks.AsNoTracking().Where(t => t.OwnerId == me.UserId);
        tasks = query.UpdatedSince is { } since
            ? tasks.Where(t => t.UpdatedAt > since)
            : tasks.Where(t => t.DeletedAt == null);

        if (after is { } cursor)
        {
            var (updatedAt, id) = (cursor.UpdatedAt, cursor.Id);
            tasks = tasks.Where(t => t.UpdatedAt > updatedAt || (t.UpdatedAt == updatedAt && t.Id.CompareTo(id) > 0));
        }

        var total = await tasks.CountAsync(cancellationToken);
        var rows = await tasks
            .OrderBy(t => t.UpdatedAt).ThenBy(t => t.Id)
            .Skip(page.Skip).Take(page.PageSize + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > page.PageSize;
        var items = rows.Take(page.PageSize).ToList();
        var next = hasMore ? new TaskCursor(items[^1].UpdatedAt, items[^1].Id).Encode() : null;
        return new TaskListPage(items.Select(t => t.ToDto(me.Today, me.Zone)).ToList(), page.Page, page.PageSize, total, next);
    }
}
