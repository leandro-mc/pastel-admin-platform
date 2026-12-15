using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Domain;
using Pastel.Modules.Brisa.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Brisa.Features.SetCompleted;

/// <summary>
/// Marca o reabre una tarea. <c>CompletedAt</c> lo asigna el servidor (la hora de la petición) y vuelve a nulo al reabrir (ficha §3);
/// un cliente que cerró la tarea sin conexión puede proponer el instante real (<c>completedAt</c>, acotado por
/// <see cref="ClientInstants"/>), que solo se usa al pasar de abierta a hecha. Pedir el estado en que ya está es un reintento válido:
/// no cambia nada y no deja «Deshacer».
/// </summary>
internal sealed class SetCompletedHandler(BrisaDbContext db, PersonContext people, IClock clock)
{
    public Task<Result<TaskChangeResponse>> HandleAsync(Guid id, bool completed, CancellationToken cancellationToken) =>
        HandleAsync(id, completed, null, cancellationToken);

    public async Task<Result<TaskChangeResponse>> HandleAsync(Guid id, bool completed, string? completedAt, CancellationToken cancellationToken)
    {
        var person = await people.GetAsync(cancellationToken);
        if (person.IsFailure)
        {
            return person.Error;
        }

        var me = person.Value;
        var now = clock.UtcNow;

        DateTimeOffset? closedAt = null;
        if (completedAt is not null)
        {
            if (!completed
                || !ClientInstants.TryParse(completedAt, out var parsed)
                || !ClientInstants.TryBound(parsed, now, out var bounded))
            {
                return Error.Validation(
                    BrisaErrors.CompletedAtInvalidCode,
                    "La fecha de cierre solo aplica al marcar como hecha y debe ser un instante ISO 8601 con zona, posterior al año 2000 y no futuro.",
                    new Dictionary<string, string[]> { ["completedAt"] = ["Usa un instante ISO 8601 con zona, no futuro y solo con completed = true."] });
            }

            closedAt = bounded;
        }

        var task = await db.Tasks.FirstOrDefaultAsync(t => t.OwnerId == me.UserId && t.Id == id && t.DeletedAt == null, cancellationToken);
        if (task is null)
        {
            return BrisaErrors.TaskNotFound;
        }

        // Pedir el estado en que ya está no cambia nada (un doble toque no deja un «Deshacer» sin efecto).
        if (task.IsCompleted == completed)
        {
            return new TaskChangeResponse(task.ToDto(me.Today, me.Zone), null);
        }

        var undo = new TaskUndo
        {
            OwnerId = me.UserId,
            TaskId = task.Id,
            Kind = TaskUndo.KindToggle,
            BeforeCompleted = task.IsCompleted,
            BeforeCompletedAt = task.CompletedAt,
            BeforeDeletedAt = task.DeletedAt,
            AfterUpdatedAt = now,
            CreatedAt = now,
        };

        task.IsCompleted = completed;
        task.CompletedAt = completed ? closedAt ?? now : null;
        task.UpdatedAt = now;

        db.TaskUndos.Add(undo);
        await UndoPruning.PruneAsync(db, me.UserId, now, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BrisaErrors.TaskChanged;
        }

        return new TaskChangeResponse(task.ToDto(me.Today, me.Zone), undo.Id);
    }
}
