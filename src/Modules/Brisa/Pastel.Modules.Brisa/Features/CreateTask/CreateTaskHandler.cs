using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Domain;
using Pastel.Modules.Brisa.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Brisa.Features.CreateTask;

/// <summary>Tarea creada (<see cref="Created"/>) o ya existente con ese id (reintento idempotente, sin cambios).</summary>
internal sealed record CreateTaskOutcome(TaskDto Task, bool Created);

/// <summary>
/// Crea una tarea. Con <c>id</c> propuesto por el cliente la creación es idempotente: el mismo <c>(dueño, id)</c> devuelve la tarea
/// que ya existe sin duplicarla ni sobrescribirla (aunque el cuerpo difiera: editar es <c>PUT</c>); un id eliminado se rechaza
/// (<c>brisa.task.id_deleted</c>: es una lápida). El id es de la persona: el mismo UUID de otra no existe para ella, así que no
/// se filtra nada ni choca. Sin <c>id</c> se genera uno en el servidor, como siempre.
/// </summary>
internal sealed class CreateTaskHandler(BrisaDbContext db, PersonContext people, IClock clock)
{
    /// <summary>La forma de siempre (web y agentes): solo la tarea.</summary>
    public async Task<Result<TaskDto>> HandleAsync(TaskWriteRequest request, CancellationToken cancellationToken) =>
        (await CreateAsync(request, cancellationToken)).Map(outcome => outcome.Task);

    public async Task<Result<CreateTaskOutcome>> CreateAsync(TaskWriteRequest request, CancellationToken cancellationToken)
    {
        var person = await people.GetAsync(cancellationToken);
        if (person.IsFailure)
        {
            return person.Error;
        }

        var me = person.Value;

        Guid? clientId = null;
        if (request.Id is not null)
        {
            if (!Guid.TryParseExact(request.Id.Trim(), "D", out var parsed) || parsed == Guid.Empty)
            {
                return BrisaErrors.IdInvalid;
            }

            clientId = parsed;
        }

        // Alta rápida: solo el título basta. Sin día, es hoy (en la zona de la persona).
        var day = string.IsNullOrWhiteSpace(request.ScheduledDate) ? TaskRules.FormatDate(me.Today) : request.ScheduledDate;
        var draft = TaskRules.Validate(request.Title, request.Notes, day, request.DueDate, request.ColorHex);
        if (draft.IsFailure)
        {
            return draft.Error;
        }

        if (!TaskPriorities.TryParse(request.Priority, out var priority))
        {
            return BrisaErrors.PriorityInvalid;
        }

        var now = clock.UtcNow;
        var instants = ResolveInstants(request, now);
        if (instants.IsFailure)
        {
            return instants.Error;
        }

        if (clientId is { } id && await FindAsync(me.UserId, id, cancellationToken) is { } existing)
        {
            return Existing(existing, me);
        }

        var (completedAt, createdAt) = instants.Value;
        var data = draft.Value;
        var task = new BrisaTask
        {
            Id = clientId ?? Guid.CreateVersion7(),
            OwnerId = me.UserId,
            Title = data.Title,
            Notes = data.Notes,
            ScheduledDate = data.ScheduledDate,
            DueDate = data.DueDate,
            Priority = priority,
            ColorHex = data.ColorHex ?? TaskPalette.Pick(),
            IsCompleted = completedAt is not null,
            CompletedAt = completedAt,
            // Sin createdAt, una tarea que ya llega hecha nace al cerrarse (nunca «hecha antes de crearse»).
            CreatedAt = createdAt ?? completedAt ?? now,
            UpdatedAt = now,
        };

        db.Tasks.Add(task);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (clientId is not null && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Dos altas simultáneas con el mismo id: gana una y la otra recibe lo que ya existe.
            db.ChangeTracker.Clear();
            if (await FindAsync(me.UserId, clientId.Value, cancellationToken) is { } winner)
            {
                return Existing(winner, me);
            }

            throw;
        }

        return new CreateTaskOutcome(task.ToDto(me.Today, me.Zone), true);
    }

    private Task<BrisaTask?> FindAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.OwnerId == ownerId && t.Id == id, cancellationToken);

    private static Result<CreateTaskOutcome> Existing(BrisaTask existing, Person me) =>
        existing.DeletedAt is null
            ? new CreateTaskOutcome(existing.ToDto(me.Today, me.Zone), false)
            : BrisaErrors.IdDeleted;

    /// <summary><c>completedAt</c> y <c>createdAt</c> del cliente, ya acotados. Cada uno inválido se informa con su campo.</summary>
    private static Result<(DateTimeOffset? CompletedAt, DateTimeOffset? CreatedAt)> ResolveInstants(TaskWriteRequest request, DateTimeOffset now)
    {
        var details = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? firstCode = null;
        string? firstMessage = null;

        DateTimeOffset? Read(string? text, string field, string code, string message)
        {
            if (text is null)
            {
                return null;
            }

            if (ClientInstants.TryParse(text, out var parsed) && ClientInstants.TryBound(parsed, now, out var bounded))
            {
                return bounded;
            }

            details[field] = [message];
            firstCode ??= code;
            firstMessage ??= message;
            return null;
        }

        var completedAt = Read(
            request.CompletedAt, "completedAt", BrisaErrors.CompletedAtInvalidCode,
            "La fecha de cierre debe ser un instante ISO 8601 con zona (p. ej. 2026-12-01T15:04:05Z), posterior al año 2000 y no futuro.");
        var createdAt = Read(
            request.CreatedAt, "createdAt", BrisaErrors.CreatedAtInvalidCode,
            "La fecha de creación debe ser un instante ISO 8601 con zona (p. ej. 2026-12-01T15:04:05Z), posterior al año 2000 y no futuro.");

        return firstCode is null
            ? (completedAt, createdAt)
            : Error.Validation(firstCode, firstMessage!, details);
    }
}
