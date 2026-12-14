using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using ModelContextProtocol.Protocol;
using Pastel.Agents;
using Pastel.SharedKernel;

namespace Pastel.Modules.Agora.Agents;

/// <summary>
/// Traduce lo que devuelve un manejador de la API web de Ágora (<see cref="IResult"/>) al resultado de una herramienta MCP, sin
/// ejecutarlo: el valor de un éxito pasa tal cual y un <c>problem+json</c> vuelve como error de herramienta con el mismo
/// <c>code</c>, mensaje y campos que ve la web. Así la herramienta y el endpoint comparten la lógica y las respuestas.
/// </summary>
internal static class AgoraAgentResults
{
    public static CallToolResult From(IResult result, string okMessage = "Listo.") => result switch
    {
        ProblemHttpResult problem => Fail(problem),
        IValueHttpResult { Value: { } value } => AgentResults.Ok(value),
        IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } => AgentResults.Ok(new { ok = true, message = okMessage }),
        _ => throw new NotSupportedException($"El manejador devolvió un resultado que no se traduce a una herramienta: {result.GetType().Name}."),
    };

    private static CallToolResult Fail(ProblemHttpResult problem)
    {
        var details = problem.ProblemDetails;
        var status = problem.StatusCode;
        var code = details.Extensions.TryGetValue("code", out var raw) && raw?.ToString() is { Length: > 0 } text ? text : "agora.agent.failed";
        IReadOnlyDictionary<string, string[]>? fields = details is Microsoft.AspNetCore.Http.HttpValidationProblemDetails { Errors.Count: > 0 } validation
            ? validation.Errors.ToDictionary(x => x.Key, x => x.Value)
            : null;
        return AgentResults.Fail(new Error(code, TypeOf(status), details.Detail ?? details.Title ?? "No se pudo completar la operación.", fields));
    }

    private static ErrorType TypeOf(int status) => status switch
    {
        StatusCodes.Status400BadRequest => ErrorType.Validation,
        StatusCodes.Status401Unauthorized => ErrorType.Unauthorized,
        StatusCodes.Status403Forbidden => ErrorType.Forbidden,
        StatusCodes.Status404NotFound => ErrorType.NotFound,
        StatusCodes.Status409Conflict => ErrorType.Conflict,
        StatusCodes.Status429TooManyRequests => ErrorType.TooManyRequests,
        StatusCodes.Status503ServiceUnavailable => ErrorType.Unavailable,
        _ => ErrorType.Unexpected,
    };
}
