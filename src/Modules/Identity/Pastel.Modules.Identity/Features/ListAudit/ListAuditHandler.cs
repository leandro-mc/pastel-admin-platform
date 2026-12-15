using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ListAudit;

internal sealed class ListAuditHandler(IdentityDbContext db)
{
    public async Task<Result<PagedResult<AuditEntry>>> HandleAsync(ListAuditQuery query, CancellationToken cancellationToken)
    {
        var filtered = AuditFilters.Apply(db, query);
        if (filtered.IsFailure)
        {
            return filtered.Error;
        }

        var page = PageRequest.Normalize(query.Page, query.PageSize);
        var logs = filtered.Value;

        var total = await logs.CountAsync(cancellationToken);
        var rows = await logs
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(x => new
            {
                Log = x,
                ActorEmail = db.Users.Where(u => u.Id == x.ActorUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(x => new AuditEntry(
            x.Log.Id, x.Log.ActorUserId, x.ActorEmail, x.Log.TargetUserId, x.Log.Action, x.Log.Module,
            x.Log.Target, x.Log.DetailsJson, x.Log.IpAddress, x.Log.TraceId, x.Log.CreatedAt,
            AuditActions.SeverityName(AuditActions.SeverityOf(x.Log.Action)))).ToArray();
        return new PagedResult<AuditEntry>(items, page.Page, page.PageSize, total);
    }
}
