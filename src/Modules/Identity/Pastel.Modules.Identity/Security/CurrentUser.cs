using Microsoft.AspNetCore.Http;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Security;

/// <summary>Persona de la petición actual, leída de la identidad ya validada (sin consultas propias).</summary>
internal sealed class CurrentUser(IHttpContextAccessor accessor, IPermissionEvaluator evaluator) : ICurrentUser
{
    private HttpContext? Context => accessor.HttpContext;

    public bool IsAuthenticated => Context?.User.Identity?.IsAuthenticated == true;

    public Guid? UserId => Guid.TryParse(Context?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    /// <summary>El nombre vigente de la base (ya cargado al validar la sesión); el del token solo si no hay otro, pues puede quedar atrasado tras renombrar.</summary>
    public string? DisplayName => Context?.GetSessionUser()?.DisplayName ?? Context?.User.FindFirst("name")?.Value;

    public string? TimeZoneId => Context?.Items.TryGetValue(JwtBearerSetup.SessionTimeZoneItemKey, out var zone) == true ? zone as string : null;

    public string? ClientIp => Context?.Connection.RemoteIpAddress?.ToString();

    public async Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        UserId is { } id && await evaluator.HasPermissionAsync(id, permissionCode, cancellationToken);
}
