using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Features.ExportAudit;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.GetAuditStats;

internal sealed class GetAuditStatsHandler(IdentityDbContext db, IOptions<IdentityRetentionOptions> retention)
{
    public async Task<Result<AuditStatsResponse>> HandleAsync(CancellationToken cancellationToken)
    {
        var oldest = await db.AuditLogs.AsNoTracking().MinAsync(x => (DateTimeOffset?)x.CreatedAt, cancellationToken);
        return new AuditStatsResponse(retention.Value.AuditLogRetentionDays, oldest, ExportAuditHandler.Limit);
    }
}
