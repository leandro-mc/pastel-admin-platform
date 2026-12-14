using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Security;

namespace Pastel.Modules.Asistente;

/// <summary>Registro de los servicios propios del módulo (opciones validadas, cifrado de claves, límites y auditoría).</summary>
internal static class AsistenteServices
{
    public static IServiceCollection AddAsistenteCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AsistenteOptions>()
            .Bind(configuration.GetSection(AsistenteOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AsistenteOptions>, AsistenteOptionsValidator>();

        services.AddSingleton<AiKeyProtector>();
        services.AddSingleton<AssistantLimiter>();
        services.AddScoped<AssistantAudit>();
        services.AddTransient<IStartupFilter, SseHeaderGuardStartupFilter>();
        return services;
    }
}
