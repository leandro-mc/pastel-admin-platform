using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Platform.Errors;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ResetPassword;

internal sealed record ResetPasswordRequest(string? Token, string? NewPassword);

/// <summary><c>POST /api/auth/reset-password</c>: fija la contraseña nueva con el enlace del correo (204). No abre sesión.</summary>
internal static class ResetPasswordEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) =>
        auth.MapPost("/reset-password", HandleAsync)
            .AllowAnonymousExplicit()
            .RequireRateLimiting(PastelHostingExtensions.AuthRateLimit);

    private static async Task<IResult> HandleAsync(
        ResetPasswordRequest request, ResetPasswordHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? PastelProblem.From(result.Error, http) : Results.NoContent();
    }
}
