using Microsoft.Extensions.DependencyInjection;
using Pastel.Agents;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Un catálogo de herramientas con el ámbito de DI que lo sostiene; al liberarlo se cierra el ámbito.</summary>
internal sealed class CatalogLease(IAssistantToolCatalog catalog, IServiceProvider services, IAsyncDisposable? scope) : IAsyncDisposable
{
    public IAssistantToolCatalog Catalog { get; } = catalog;

    /// <summary>Servicios de ESE ámbito: es lo que se entrega a la herramienta como <c>requestServices</c>.</summary>
    public IServiceProvider Services { get; } = services;

    public ValueTask DisposeAsync() => scope?.DisposeAsync() ?? ValueTask.CompletedTask;
}

/// <summary>
/// De dónde sale el catálogo en cada paso del turno. Cada <see cref="Begin"/> abre un ámbito de DI NUEVO: <c>IPermissionEvaluator</c> guarda
/// los permisos por ámbito, así que un permiso retirado entre pasos (o entre llamadas) se nota en el siguiente en vez de quedar en caché.
/// </summary>
internal interface ICatalogSource
{
    CatalogLease Begin();
}

internal sealed class ScopedCatalogSource(IServiceScopeFactory scopes) : ICatalogSource
{
    public CatalogLease Begin()
    {
        var scope = scopes.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IAssistantToolCatalog>() is not { } catalog)
        {
            scope.Dispose();
            throw new InvalidOperationException("El catálogo de herramientas del asistente no está registrado.");
        }

        return new CatalogLease(catalog, scope.ServiceProvider, scope);
    }
}
