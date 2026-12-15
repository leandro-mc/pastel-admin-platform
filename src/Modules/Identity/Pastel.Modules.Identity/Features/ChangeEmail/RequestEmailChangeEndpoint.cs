using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Platform.Errors;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ChangeEmail;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record RequestEmailChangeRequest(string? NewEmail, string? CurrentPassword);

/// <summary>
/// <c>POST /api/auth/account/email</c>: pide cambiar el correo de la cuenta de la sesión. Exige la contraseña actual y responde
/// <b>202 vacío siempre que la solicitud sea válida</b>, esté o no libre la dirección nueva (no sirve para descubrir correos registrados).
/// El correo no cambia hasta que se confirme el enlace enviado a la dirección nueva.
/// </summary>
internal static class RequestEmailChangeEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) =>
        auth.MapPost("/account/email", HandleAsync)
            .RequireSession()
            .RequireRateLimiting(PastelHostingExtensions.AuthRateLimit);

    private static async Task<IResult> HandleAsync(
        RequestEmailChangeRequest request, RequestEmailChangeHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? PastelProblem.From(result.Error, http) : Results.Accepted();
    }
}
