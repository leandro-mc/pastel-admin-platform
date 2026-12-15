using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Features.GetOverview;
using Pastel.Modules.Identity.Security;
using Pastel.Modules.Identity.Security.Posture;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.GetSecurityPosture;

internal sealed class GetSecurityPostureHandler(PostureService posture, IClock clock)
{
    private static readonly Dictionary<PostureSeverity, string> SeverityNames = new()
    {
        [PostureSeverity.Critical] = "critical",
        [PostureSeverity.High] = "high",
        [PostureSeverity.Medium] = "medium",
        [PostureSeverity.Low] = "low",
    };

    public async Task<Result<PostureResponse>> HandleAsync(CancellationToken cancellationToken)
    {
        var checks = await posture.EvaluateAsync(cancellationToken);
        // Primero lo que requiere acción, de la más grave a la menos; después lo informativo y lo que cumple.
        var ordered = checks
            .OrderBy(c => c.Outcome switch { PostureOutcome.Attention => 0, PostureOutcome.Info => 1, _ => 2 })
            .ThenByDescending(c => c.Severity)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .Select(c => new PostureCheckView(
                c.Id, c.Area, c.Outcome.ToString().ToLowerInvariant(), SeverityNames[c.Severity], c.Title, c.Detail, c.Action, c.Link))
            .ToArray();
        return new PostureResponse(clock.UtcNow, GetOverviewHandler.Summarize(checks), ordered);
    }
}
