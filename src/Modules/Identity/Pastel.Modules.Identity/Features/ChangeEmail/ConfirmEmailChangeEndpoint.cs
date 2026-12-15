using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Errors;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ChangeEmail;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ConfirmEmailChangeRequest(string? Token);

/// <summary>
/// <c>POST /api/auth/account/email/confirm</c>: confirma el cambio con el enlace recibido en la dirección nueva. Exige además la sesión
/// de la propia cuenta (el enlace por sí solo no basta). Cambia el correo, cierra todas las sesiones, borra las cookies y responde 204.
/// </summary>
internal static class ConfirmEmailChangeEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) =>
        auth.MapPost("/account/email/confirm", HandleAsync)
            .RequireSession()
            .RequireRateLimiting(PastelHostingExtensions.AuthRateLimit);

    private static async Task<IResult> HandleAsync(
        ConfirmEmailChangeRequest request, ConfirmEmailChangeHandler handler, SessionCookies cookies, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            return PastelProblem.From(result.Error, http);
        }

        cookies.Clear(http.Response);
        return Results.NoContent();
    }
}
