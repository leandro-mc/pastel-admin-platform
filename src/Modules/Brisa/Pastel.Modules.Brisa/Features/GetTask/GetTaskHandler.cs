using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Brisa.Features.GetTask;

internal sealed class GetTaskHandler(BrisaDbContext db, PersonContext people)
{
    public async Task<Result<TaskDto>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var person = await people.GetAsync(cancellationToken);
        if (person.IsFailure)
        {
            return person.Error;
        }

        var me = person.Value;
        var task = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.OwnerId == me.UserId && t.Id == id, cancellationToken);
        return task is null ? BrisaErrors.TaskNotFound : task.ToDto(me.Today, me.Zone);
    }
}
