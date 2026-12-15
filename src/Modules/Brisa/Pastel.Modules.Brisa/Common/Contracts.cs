using Pastel.Modules.Brisa.Domain;

namespace Pastel.Modules.Brisa.Common;

/// <summary>
/// Cuerpo de crear (<c>POST</c>) y modificar (<c>PUT</c>, reemplazo completo) una tarea. Las fechas son <c>aaaa-mm-dd</c> sin zona.
/// <see cref="Version"/> es obligatoria al modificar: es la versión que la persona estaba editando.
/// Solo al crear, y todos opcionales (un cliente sin conexión los usa; la web no): <see cref="Id"/> (UUID propuesto: la creación
/// es idempotente), <see cref="CompletedAt"/> (la tarea nace hecha, en ese instante) y <see cref="CreatedAt"/>; instantes ISO 8601
/// con zona, acotados por <c>ClientInstants</c>. Al modificar, <see cref="Id"/> debe coincidir con la ruta y los otros dos se ignoran.
/// </summary>
internal sealed record TaskWriteRequest(
    string? Title,
    string? Notes,
    string? ScheduledDate,
    string? DueDate,
    string? Priority,
    string? ColorHex,
    string? Version,
    string? Id = null,
    string? CompletedAt = null,
    string? CreatedAt = null);

/// <summary>
/// Tarea tal como la ve la persona. <see cref="EffectiveDate"/> es el día efectivo calculado en el servidor con la zona de la
/// persona (ficha §3); <see cref="ScheduledDate"/> es lo que ella eligió y nunca se reescribe.
/// </summary>
internal sealed record TaskDto(
    Guid Id,
    string Title,
    string Notes,
    string ScheduledDate,
    string? DueDate,
    string EffectiveDate,
    string Priority,
    string ColorHex,
    bool Completed,
    DateTimeOffset? CompletedAt,
    bool IsOverdue,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt,
    string Version);

/// <summary>Resultado de marcar/reabrir: la tarea y, si hubo cambio, el identificador para deshacerlo.</summary>
internal sealed record TaskChangeResponse(TaskDto Task, Guid? UndoId);

/// <summary>Resultado de eliminar: el identificador para deshacerlo, o nulo si la tarea ya estaba eliminada (reintento: no cambió nada).</summary>
internal sealed record TaskDeletedResponse(Guid TaskId, Guid? UndoId);

/// <summary><see cref="CompletedAt"/> (opcional) solo con <c>Completed = true</c>: el instante real del cierre de un cliente sin conexión.</summary>
internal sealed record SetCompletedRequest(bool Completed, string? CompletedAt = null);

/// <summary>
/// Página de tareas. <see cref="NextCursor"/> es opaco: si hay más tareas después de esta página es el punto de
/// continuación (<c>?cursor=</c>); si no, es nulo.
/// </summary>
internal sealed record TaskListPage(IReadOnlyList<TaskDto> Items, int Page, int PageSize, int TotalCount, string? NextCursor)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

internal static class TaskMapping
{
    /// <summary>
    /// PostgreSQL guarda microsegundos y .NET, décimas de microsegundo: se recorta aquí para que lo que devuelve una escritura sea
    /// idéntico a lo que leerá después la lista (un cliente usa <c>updatedAt</c> como cursor y lo compara con lo leído).
    /// </summary>
    private static DateTimeOffset Micro(DateTimeOffset value) => new(value.Ticks - (value.Ticks % 10), value.Offset);

    private static DateTimeOffset? Micro(DateTimeOffset? value) => value is { } instant ? Micro(instant) : null;

    public static TaskDto ToDto(this BrisaTask task, DateOnly today, TimeZoneInfo zone) => new(
        task.Id,
        task.Title,
        task.Notes,
        TaskRules.FormatDate(task.ScheduledDate),
        task.DueDate is { } due ? TaskRules.FormatDate(due) : null,
        TaskRules.FormatDate(TaskRules.EffectiveDate(task.Dates, today, zone)),
        TaskPriorities.ToWire(task.Priority),
        task.ColorHex,
        task.IsCompleted,
        Micro(task.CompletedAt),
        task.DeletedAt is null && TaskRules.IsOverdue(task.Dates, today, zone),
        Micro(task.CreatedAt),
        Micro(task.UpdatedAt),
        Micro(task.DeletedAt),
        task.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
