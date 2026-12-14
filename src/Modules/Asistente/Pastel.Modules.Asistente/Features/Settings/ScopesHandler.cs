using Microsoft.Extensions.DependencyInjection;
using Pastel.Agents;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Settings;

/// <summary>Apps a las que la persona puede limitar una conversación ahora: acceso vigente y herramientas registradas en este despliegue.</summary>
internal sealed class ScopesHandler(ICurrentUser currentUser, IServiceProvider services)
{
    public async Task<Result<ScopesDto>> GetAsync(CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        if (services.GetService<IAssistantToolCatalog>() is not { } catalog)
        {
            return PlatformErrors.Unavailable();
        }

        var modules = await catalog.AccessibleModulesAsync(owner.Value, cancellationToken);
        return new ScopesDto(modules.Select(m => new ScopeAppDto(m.Code, m.Name)).ToList());
    }
}
