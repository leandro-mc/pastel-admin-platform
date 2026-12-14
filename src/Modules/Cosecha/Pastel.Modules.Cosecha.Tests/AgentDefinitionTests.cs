using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Cosecha.Agents;
using Pastel.Modules.Cosecha.Features;
using Pastel.Modules.Cosecha.Features.Market;
using Pastel.Platform.Security;
using Xunit;

namespace Pastel.Modules.Cosecha.Tests;

/// <summary>
/// Coherencia de la superficie MCP de Cosecha con la API web: una herramienta por endpoint autenticado, con el mismo permiso,
/// en el nivel correcto y con nombres estables. Si alguien agrega un endpoint sin herramienta (o sin documentar que no se expone),
/// o declara un permiso que su endpoint no exige, esta prueba falla.
/// </summary>
public sealed partial class AgentDefinitionTests
{
    /// <summary>Lo único autenticado que NO se expone, y por qué: nada. Las únicas rutas sin herramienta son las anónimas del kit público.</summary>
    private static readonly string[] AnonymousRoutes = ["GET /public/kit", "POST /public/kit/requests", "POST /public/unsubscribe"];

    /// <summary>Endpoints que la web protege con dos permisos: la herramienta declara el primero y comprueba el segundo en vivo.</summary>
    private static readonly Dictionary<string, string> SecondPermission = new()
    {
        ["POST /market/leads/{}/convert"] = CosechaPermissions.BuyersManage,
        ["POST /market/quotes/{}/status"] = CosechaPermissions.OrdersManage,
    };

    /// <summary>Consumen una cuota externa (DNS, PDF): límite de frecuencia más estricto.</summary>
    private static readonly string[] HeavyTools =
    [
        "cosecha_check_sender_domain", "cosecha_get_kit_pdf", "cosecha_get_quote_pdf", "cosecha_import_leads",
    ];

    /// <summary>Lecturas «puras» (sin efectos) que la web protege con el permiso de gestionar: por eso van en «crear y editar».</summary>
    private static readonly string[] ReadsBehindManage =
    [
        "cosecha_get_allocation_candidates", "cosecha_suggest_allocation",
    ];

    private static readonly IReadOnlyList<(McpServerToolAttribute Tool, CosechaToolAttribute Cosecha, MethodInfo Method)> Tools = typeof(CosechaTools)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Select(m => (Tool: m.GetCustomAttribute<McpServerToolAttribute>(), Cosecha: m.GetCustomAttribute<CosechaToolAttribute>(), Method: m))
        .Where(x => x.Tool is not null)
        .Select(x => (x.Tool!, x.Cosecha!, x.Method))
        .ToList();

    private static AgentModuleDefinition Definition => CosechaAgent.Definition;

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex RouteParameter();

    private static string Normalize(string route) => RouteParameter().Replace(route, "{}");

    private sealed record Route(string Key, IReadOnlyList<string> Permissions, bool Anonymous);

    private static List<Route> WebRoutes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddCosechaFeatures().AddCosechaMarket(builder.Configuration);
        var app = builder.Build();
        CosechaEndpoints.Map(app.MapGroup("/api/cosecha"));
        var routes = new List<Route>();
        foreach (var endpoint in ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>())
        {
            var path = endpoint.RoutePattern.RawText!["/api/cosecha".Length..].TrimEnd('/');
            path = Normalize(path.Length == 0 ? "/" : path);
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).OfType<string>()
                .Where(p => p.StartsWith(PermissionPolicy.Prefix, StringComparison.Ordinal)).Select(p => p[PermissionPolicy.Prefix.Length..]).ToList();
            var anonymous = endpoint.Metadata.GetMetadata<ExplicitAnonymousMetadata>() is not null;
            foreach (var verb in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods)
            {
                routes.Add(new Route($"{verb} {path}", policies, anonymous));
            }
        }

        return routes;
    }

    [Fact]
    public void Every_authenticated_endpoint_has_exactly_one_tool_and_every_tool_has_its_endpoint()
    {
        var routes = WebRoutes();
        var authenticated = routes.Where(r => !r.Anonymous).Select(r => r.Key).Order().ToList();
        var covered = Tools.Select(t => Normalize(t.Cosecha.Endpoint)).Order().ToList();

        Assert.Equal(AnonymousRoutes.Order(), routes.Where(r => r.Anonymous).Select(r => r.Key).Order());
        Assert.Empty(authenticated.Except(covered));
        Assert.Empty(covered.Except(authenticated));
        Assert.Equal(covered.Count, covered.Distinct().Count());
        Assert.Equal(authenticated.Count, Tools.Count);
    }

    [Fact]
    public void Each_tool_declares_a_permission_its_web_endpoint_requires_and_that_belongs_to_its_level()
    {
        var routes = WebRoutes().Where(r => !r.Anonymous).ToDictionary(r => r.Key);

        foreach (var (tool, cosecha, _) in Tools)
        {
            var route = routes[Normalize(cosecha.Endpoint)];
            var name = tool.Name!;

            Assert.NotNull(cosecha.Permission);
            Assert.True(route.Permissions.Contains(cosecha.Permission), $"{name}: el endpoint no exige {cosecha.Permission}.");
            Assert.True(Definition.CanRequire(cosecha.Scope, cosecha.Permission), $"{name}: {cosecha.Permission} no pertenece al nivel {cosecha.Scope}.");
            Assert.Equal(CosechaPermissions.Code, cosecha.Module);

            // Con dos permisos en la web, la herramienta declara uno y comprueba el otro en vivo: solo los conocidos.
            var expectedExtra = SecondPermission.GetValueOrDefault(Normalize(cosecha.Endpoint));
            Assert.Equal(expectedExtra is null ? 1 : 2, route.Permissions.Count);
            if (expectedExtra is not null)
            {
                Assert.Contains(expectedExtra, route.Permissions);
            }
        }
    }

    [Fact]
    public void Levels_follow_the_effect_of_each_tool()
    {
        foreach (var (tool, cosecha, _) in Tools)
        {
            var name = tool.Name!;
            var verb = cosecha.Endpoint.Split(' ')[0];
            var readsOnly = verb == "GET";

            if (cosecha.Scope == AgentScope.Read)
            {
                Assert.True(readsOnly, $"{name}: una lectura debe envolver un GET.");
                Assert.True(tool.ReadOnly, $"{name}: marque ReadOnly.");
                Assert.Contains(cosecha.Permission!, Definition.ReadPermissions);
            }
            else
            {
                // Una herramienta de «crear y editar» o «eliminar» cambia datos; las dos lecturas que la web protege con «gestionar» son la excepción.
                Assert.True(!readsOnly || ReadsBehindManage.Contains(name), $"{name}: un GET solo puede ir en escritura si la web lo protege con «gestionar».");
                Assert.Equal(ReadsBehindManage.Contains(name), tool.ReadOnly);
                Assert.True(cosecha.Permission!.EndsWith(".manage", StringComparison.Ordinal), $"{name}: escribir exige un permiso «gestionar».");
                Assert.True(ReadsBehindManage.Contains(name) || tool.Destructive == (cosecha.Scope == AgentScope.Delete), $"{name}: «Destructive» debe ser true solo en el nivel «eliminar».");
            }
        }
    }

    [Fact]
    public void Names_are_stable_unique_snake_case_and_documented_in_spanish()
    {
        var names = Tools.Select(t => t.Tool.Name!).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(names, name =>
        {
            Assert.Matches("^cosecha_[a-z]+(_[a-z]+)+$", name);
            Assert.DoesNotContain("secret", name);
            Assert.DoesNotContain("password", name);
            Assert.DoesNotContain("ai_key", name);
        });
        Assert.All(Tools, t =>
        {
            var description = t.Method.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description;
            Assert.False(string.IsNullOrWhiteSpace(description), $"{t.Tool.Name}: falta la descripción.");
            Assert.True(description!.Length >= 40, $"{t.Tool.Name}: la descripción es demasiado corta.");
        });
        Assert.All(Tools.Where(t => t.Tool.Name!.Split('_')[1] is "delete" or "forget" or "void" or "cancel" or "remove"), t =>
            Assert.True(t.Cosecha.Scope == AgentScope.Delete, $"{t.Tool.Name}: borrar o anular es del nivel «eliminar»."));
    }

    [Fact]
    public void No_tool_takes_a_user_or_account_identity_as_an_argument()
    {
        var forbidden = new[] { "userId", "accountId", "sub", "email" };

        foreach (var (tool, _, method) in Tools)
        {
            Assert.DoesNotContain(method.GetParameters(), p => forbidden.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
            foreach (var parameter in method.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)))
            {
                var properties = parameter.ParameterType.GetProperties().Select(p => p.Name);
                Assert.DoesNotContain(properties, p => p.Equals("UserId", StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(parameter.ParameterType.GetConstructors().SelectMany(c => c.GetParameters()), p => p.Name!.Equals("userId", StringComparison.OrdinalIgnoreCase));
            }

            Assert.NotNull(tool.Name);
        }
    }

    [Fact]
    public void Only_the_known_tools_are_heavy()
    {
        var heavy = Tools.Where(t => t.Cosecha.Heavy).Select(t => t.Tool.Name!).Order();

        Assert.Equal(HeavyTools.Order(), heavy);
    }

    [Fact]
    public void The_definition_uses_real_permissions_and_deletes_are_a_subset_of_writes()
    {
        var real = CosechaPermissions.Groups.SelectMany(g => g.Permissions).Select(p => p.Code).ToHashSet();

        Assert.Equal(CosechaPermissions.Access, Definition.AccessPermission);
        Assert.Equal("cosecha", Definition.Code);
        Assert.Equal("/mcp/cosecha", Definition.ResourcePath);
        Assert.All(Definition.ReadPermissions.Concat(Definition.WritePermissions).Concat(Definition.DeletePermissions), p => Assert.Contains(p, real));
        Assert.All(Definition.WritePermissions, p => Assert.EndsWith(".manage", p));
        Assert.All(Definition.DeletePermissions, p => Assert.Contains(p, Definition.WritePermissions));
        Assert.DoesNotContain(CosechaPermissions.Access, Definition.WritePermissions);
        Assert.Contains(CosechaPermissions.OrdersReadOwn, Definition.ReadPermissions);
        Assert.False(string.IsNullOrWhiteSpace(Definition.Instructions));
        Assert.All([AgentScope.Read, AgentScope.Write, AgentScope.Delete], scope => Assert.True(Definition.ScopeDescriptions.ContainsKey(scope)));
    }

    [Fact]
    public void Every_manage_permission_the_web_uses_for_deleting_has_a_delete_tool_or_is_documented()
    {
        // Cada permiso de «gestionar» que habilita el nivel «eliminar» tiene al menos una herramienta de ese nivel que lo exige.
        foreach (var permission in Definition.DeletePermissions)
        {
            Assert.Contains(Tools, t => t.Cosecha.Scope == AgentScope.Delete && t.Cosecha.Permission == permission);
        }

        // Y a la inversa: ninguna herramienta de «eliminar» exige un permiso fuera de la lista del nivel.
        Assert.All(Tools.Where(t => t.Cosecha.Scope == AgentScope.Delete), t => Assert.Contains(t.Cosecha.Permission!, Definition.DeletePermissions));
    }
}
