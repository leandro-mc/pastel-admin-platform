using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Brisa.Common;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;

namespace Pastel.Modules.Brisa.Features.CreateTask;

/// <summary>
/// <c>POST /api/brisa/tasks</c>: crea una tarea (201). Alta rápida: basta el título. Con <c>id</c> es idempotente: si ya existía
/// devuelve esa tarea con 200 (sin tocarla); 409 <c>brisa.task.id_deleted</c> si el id corresponde a una eliminada.
/// </summary>
internal static class CreateTaskEndpoint
{
    public static void Map(IEndpointRouteBuilder tasks) =>
        tasks.MapPost("/", HandleAsync)
            .RequirePermission(BrisaPermissions.Access)
            .RequirePermission(BrisaPermissions.ItemsManage);

    private static async Task<IResult> HandleAsync(
        TaskWriteRequest request, CreateTaskHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? PastelProblem.From(result.Error, http)
            : Results.Json(result.Value.Task, statusCode: result.Value.Created ? StatusCodes.Status201Created : StatusCodes.Status200OK);
    }
}
