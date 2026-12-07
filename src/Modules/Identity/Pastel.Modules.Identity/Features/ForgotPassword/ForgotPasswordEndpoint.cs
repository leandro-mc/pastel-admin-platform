using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Platform.Errors;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ForgotPassword;

internal sealed record ForgotPasswordRequest(string? Email);

/// <summary><c>POST /api/auth/forgot-password</c>: pide el enlace de recuperación. Siempre 202 con el mismo cuerpo vacío si la función está disponible.</summary>
internal static class ForgotPasswordEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) =>
        auth.MapPost("/forgot-password", HandleAsync)
            .AllowAnonymousExplicit()
            .RequireRateLimiting(PastelHostingExtensions.AuthRateLimit);

    private static async Task<IResult> HandleAsync(
        ForgotPasswordRequest request, ForgotPasswordHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? PastelProblem.From(result.Error, http) : Results.Accepted();
    }
}
