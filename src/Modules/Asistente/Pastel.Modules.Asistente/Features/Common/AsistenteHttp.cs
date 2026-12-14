using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Common;

/// <summary>Traducción de resultados a respuestas HTTP: valor con su estado o <c>problem+json</c> (con <c>code</c> y <c>traceId</c>).</summary>
internal static class AsistenteHttp
{
    public static IResult ToResponse<T>(this Result<T> result, HttpContext http, int statusCode = StatusCodes.Status200OK) =>
        result.IsFailure ? Problem(result.Error, http) : Results.Json(result.Value, statusCode: statusCode);

    public static IResult ToNoContent(this Result result, HttpContext http) =>
        result.IsFailure ? Problem(result.Error, http) : Results.NoContent();

    /// <summary>Un error de proveedor sale como 502 (504 si se agotó el tiempo); el resto, como en toda la plataforma.</summary>
    public static IResult Problem(Error error, HttpContext http)
    {
        if (!error.Code.StartsWith(AsistenteErrors.ProviderCodePrefix, StringComparison.Ordinal))
        {
            return PastelProblem.From(error, http);
        }

        var status = error.Code.EndsWith(".timeout", StringComparison.Ordinal) ? StatusCodes.Status504GatewayTimeout : StatusCodes.Status502BadGateway;
        http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Pastel.Asistente")
            .LogWarning("El proveedor de IA respondió con el error {ErrorCode} en {Path}", error.Code, http.Request.Path.Value);
        if (error.RetryAfterSeconds is { } retry)
        {
            http.Response.Headers.RetryAfter = retry.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return Results.Problem(
            detail: error.Message,
            statusCode: status,
            title: "El proveedor de IA no respondió como se esperaba",
            type: "urn:pastel:error:provider",
            extensions: new Dictionary<string, object?> { ["code"] = error.Code, ["traceId"] = PastelProblem.TraceId(http) });
    }

    public static Result<Guid> OwnerOf(ICurrentUser user) =>
        user.UserId is { } id ? id : PlatformErrors.Unauthorized;
}
