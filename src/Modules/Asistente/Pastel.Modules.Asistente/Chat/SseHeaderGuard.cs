using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// El middleware de seguridad de la plataforma fija <c>Cache-Control: no-store</c> al empezar toda respuesta de la API y, al correr sus
/// callbacks en orden inverso, pisa lo que ponga un endpoint. Para el flujo SSE hace falta <c>no-store, no-transform</c> (el proxy no debe
/// reescribir el flujo). Este guardián se registra ANTES de ese middleware, así su callback corre el último y restituye el valor del flujo.
/// Si la plataforma deja de pisar una cabecera ya puesta, se puede quitar sin más cambios.
/// </summary>
internal sealed class SseHeaderGuardStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(static (context, nextRequest) =>
        {
            if (HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/api/asistente"))
            {
                context.Response.OnStarting(static state =>
                {
                    var response = ((HttpContext)state).Response;
                    if (response.ContentType?.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        response.Headers[HeaderNames.CacheControl] = SseWriter.CacheControlValue;
                    }

                    return Task.CompletedTask;
                }, context);
            }

            return nextRequest(context);
        });
        next(app);
    };
}
