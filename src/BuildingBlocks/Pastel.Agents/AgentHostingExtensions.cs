using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Platform.Security;

namespace Pastel.Agents;

/// <summary>
/// Base compartida para exponer aplicaciones de Pastel a agentes de IA por MCP (Streamable HTTP, sin estado) con OAuth 2.1.
/// El módulo registra sus herramientas con <see cref="AddAgentTools{TTools}"/>; el host encadena <c>AddPastelAgents</c>,
/// <c>UsePastelAgents</c> y <c>MapPastelAgents</c>. Ver <c>docs/SECURITY.md</c> («Agentes de IA»).
/// </summary>
public static class AgentHostingExtensions
{
    private const string PolicyName = "pastel-agent";

    /// <summary>
    /// Declara la superficie de agentes de una aplicación y registra su clase de herramientas (<c>[McpServerToolType]</c>, cada
    /// método con <c>[McpServerTool]</c> con nombre propio y una marca <see cref="AgentToolAttribute"/>). Una herramienta sin la
    /// marca no se sirve. La misma clase alimenta el catálogo del asistente integrado (<see cref="IAssistantToolCatalog"/>).
    /// </summary>
    public static IServiceCollection AddAgentTools<TTools>(this IServiceCollection services, AgentModuleDefinition module)
        where TTools : class
    {
        var declared = AgentToolDiscovery.Declared(typeof(TTools), module);
        var registered = services.Where(d => !d.IsKeyedService && d.ServiceType == typeof(AgentToolSource));
        foreach (var other in registered.Select(d => d.ImplementationInstance).OfType<AgentToolSource>().Where(s => s.ToolType != typeof(TTools)))
        {
            var names = AgentToolDiscovery.Declared(other.ToolType, other.Module).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
            if (declared.FirstOrDefault(t => names.Contains(t.Name)) is { } repeated)
            {
                throw new InvalidOperationException($"El nombre de herramienta «{repeated.Name}» de {typeof(TTools).Name} ya lo usa {other.ToolType.Name}.");
            }
        }

        services.AddSingleton(module);
        services.AddSingleton(new AgentToolSource(typeof(TTools), module));
        services.AddMcpServer().WithTools<TTools>();
        return services;
    }

    public static WebApplicationBuilder AddPastelAgents(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        services.AddOptions<AgentOptions>()
            .Bind(builder.Configuration.GetSection(AgentOptions.SectionName))
            .Validate(x => x.AccessTokenMinutes is >= 5 and <= 60, "Agents:AccessTokenMinutes debe estar entre 5 y 60.")
            .Validate(x => x.RefreshTokenDays is >= 1 and <= 90, "Agents:RefreshTokenDays debe estar entre 1 y 90.")
            .Validate(x => x.GrantMaxDays is >= 1 and <= 365, "Agents:GrantMaxDays debe estar entre 1 y 365.")
            .Validate(x => x.CodeSeconds is >= 10 and <= 300, "Agents:CodeSeconds debe estar entre 10 y 300.")
            .Validate(x => x.RequestsPerMinute is >= 10 and <= 1000, "Agents:RequestsPerMinute debe estar entre 10 y 1000.")
            .Validate(x => x.HeavyCallsPerMinute is >= 1 and <= 100, "Agents:HeavyCallsPerMinute debe estar entre 1 y 100.")
            .ValidateOnStart();

        services.AddAssistantToolCatalog();
        services.AddSingleton<AgentModuleCatalog>();
        services.AddSingleton<AgentUrls>();
        services.AddSingleton<GrantCallLimiter>();
        services.AddScoped<AgentGateway>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, AgentBearerHandler>(AgentDefaults.Scheme, null);
        services.AddAuthorizationBuilder().AddPolicy(PolicyName, policy => policy
            .AddAuthenticationSchemes(AgentDefaults.Scheme)
            .RequireAuthenticatedUser()
            .RequireClaim(AgentClaims.Grant));
        services.Configure<RateLimiterOptions>(AgentRateLimits.AddPolicies);

        services.AddMcpServer()
            .WithHttpTransport(options =>
            {
                // Sin estado: cada petición es independiente. Sirve con una sola instancia que se reinicia (Render) y sin afinidad.
                options.Stateless = true;
                options.ConfigureSessionOptions = (http, server, _) =>
                {
                    var catalog = http.RequestServices.GetRequiredService<AgentModuleCatalog>();
                    var gateway = http.RequestServices.GetRequiredService<AgentGateway>();
                    var module = catalog.FromPath(http.Request.Path);
                    server.ToolCollection = gateway.Visible(server.ToolCollection ?? [], http);
                    server.ServerInfo = new Implementation { Name = "pastel-" + (module?.Code ?? "agents"), Title = "Pastel · " + module?.Name, Version = "1.0.0" };
                    server.ServerInstructions = module?.Instructions;
                    return Task.CompletedTask;
                };
            })
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => (context, cancellationToken) =>
                context.Services!.GetRequiredService<AgentGateway>().CallAsync(context, next, cancellationToken)));
        return builder;
    }

    /// <summary>Va <b>antes</b> de <c>UsePastelPipeline</c>: responde la verificación previa de CORS y valida <c>Origin</c> sin autenticar.</summary>
    public static WebApplication UsePastelAgents(this WebApplication app)
    {
        app.UseMiddleware<AgentEdgeMiddleware>();
        return app;
    }

    public static WebApplication MapPastelAgents(this WebApplication app)
    {
        AgentOAuthEndpoints.Map(app);
        AgentConsentEndpoints.Map(app.MapGroup("/api"));
        foreach (var module in app.Services.GetRequiredService<AgentModuleCatalog>().Modules)
        {
            app.MapMcp(module.ResourcePath)
                .RequireAuthorization(PolicyName)
                .RequireRateLimiting(AgentRateLimits.Mcp);
        }

        return app;
    }
}
