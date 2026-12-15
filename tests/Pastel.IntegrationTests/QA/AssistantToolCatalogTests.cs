using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;
using Pastel.Agents;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;
using Xunit;
using Xunit.Abstractions;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Catálogo de herramientas del asistente integrado contra la composición real de la plataforma. Las pruebas «de composición» arman el
/// contenedor del host (sin base de datos ni red) y comprueban que las herramientas de las cinco apps se construyen, que sus esquemas
/// son los que sirve MCP y cuánto pesan. Las de extremo a extremo (PostgreSQL) entran por la sesión de una persona real: un punto de
/// prueba de la petición llama al catálogo con el <c>HttpContext</c> autenticado, y <c>ICurrentUser</c> sale de la cookie como en producción.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AssistantToolCatalogTests(IdentityApiFactory factory, ITestOutputHelper output) : IClassFixture<IdentityApiFactory>, IDisposable
{
    private const string ProbePath = "/__assistant_probe";
    private const string Access = "brisa.access";
    private const string Manage = "brisa.items.manage";
    private static readonly Regex ValidName = new(@"^[a-zA-Z0-9_-]{1,64}\z", RegexOptions.CultureInvariant);

    private readonly AgentsKit _kit = new(
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddTransient<IStartupFilter, ProbeFilter>())),
        "brisa");

    public void Dispose() => _kit.Dispose();

    // ---------------------------------------------------------------- Composición (sin base de datos)

    /// <summary>El contenedor del host tal como lo arma <c>Program.cs</c>, sin ejecutarlo: no abre conexiones ni migra.</summary>
    private static WebApplication Compose(Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Database=pastel_composition_only;Username=x;Password=x",
            ["Jwt:Issuer"] = "PastelAdmin.CompositionTests",
            ["Jwt:Audience"] = "PastelAdmin.CompositionTests",
            ["Jwt:SigningKey"] = "composition-test-signing-key-should-never-be-used-outside-tests-2026",
            ["Jwt:SigningKeyId"] = "composition-test-key",
            ["App:PublicBaseUrl"] = "http://localhost",
        });
        builder.AddPastelObservability();
        builder.AddPastelSecurity();
        builder.AddPastelModules();
        builder.AddPastelAgents();
        configure?.Invoke(builder);
        return builder.Build();
    }

    [Fact]
    public async Task The_probe_endpoint_sits_behind_the_real_pipeline_and_refuses_anonymous_requests()
    {
        await using var app = Compose(builder =>
        {
            builder.WebHost.UseTestServer();
            builder.Services.AddTransient<IStartupFilter, ProbeFilter>();
        });
        app.UsePastelAgents();
        app.UsePastelPipeline();
        app.MapPastelEndpoints();
        app.MapPastelAgents();
        await app.StartAsync();

        using var response = await app.GetTestClient().GetAsync(ProbePath);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void Every_tool_of_the_five_apps_builds_with_a_unique_valid_name_and_the_schema_mcp_serves()
    {
        using var app = Compose();
        var set = app.Services.GetRequiredService<AssistantToolSet>();
        var mcp = app.Services.GetServices<McpServerTool>().ToDictionary(t => t.ProtocolTool.Name, StringComparer.Ordinal);
        var hidden = mcp.Values.Count(t => t.Metadata.OfType<AgentToolAttribute>().Single().AssistantHidden);

        Assert.Empty(set.Unsupported);
        Assert.Equal(["agora", "balance", "brisa", "cosecha", "huella"], set.Modules.Select(m => m.Code));
        Assert.Equal(mcp.Count, set.Tools.Count + hidden);
        Assert.True(mcp.Count >= 250, $"Se esperaban cerca de 258 herramientas MCP y hay {mcp.Count}.");
        Assert.True(hidden > 0 && set.Tools.Count >= 230, $"El catálogo debe ocultar las herramientas marcadas y conservar el resto: {set.Tools.Count} visibles, {hidden} ocultas.");
        Assert.Equal(set.Tools.Count, set.Tools.Select(t => t.Info.Name).Distinct(StringComparer.Ordinal).Count());

        foreach (var tool in set.Tools)
        {
            var info = tool.Info;
            Assert.Matches(ValidName, info.Name);
            Assert.True(AgentScope.IsKnown(info.Scope), info.Name);
            Assert.Equal("object", info.InputSchema.GetProperty("type").GetString());
            using var reparsed = JsonDocument.Parse(info.InputSchema.GetRawText());
            Assert.Equal(JsonValueKind.Object, reparsed.RootElement.ValueKind);

            var served = mcp[info.Name].ProtocolTool;
            Assert.Equal(served.Description ?? string.Empty, info.Description);
            Assert.Equal(served.InputSchema.GetRawText(), info.InputSchema.GetRawText());
        }
    }

    [Fact]
    public void Every_delete_level_tool_demands_confirmation_and_only_delete_or_high_impact_ones_do()
    {
        using var app = Compose();
        var tools = app.Services.GetRequiredService<AssistantToolSet>().Tools;

        Assert.Contains(tools, t => t.Info.Scope == AgentScope.Delete);
        Assert.All(tools.Where(t => t.Info.Scope == AgentScope.Delete), t => Assert.True(t.Info.RequiresConfirmation, t.Info.Name));
        Assert.All(tools, t => Assert.Equal(t.Info.Scope == AgentScope.Delete || t.Declaration.HighImpact, t.Info.RequiresConfirmation));
    }

    [Fact]
    public void Deleting_an_agora_piece_reaches_the_assistant_only_as_a_confirmed_delete_with_no_undo_and_the_guide_says_when_to_archive()
    {
        using var app = Compose();
        var set = app.Services.GetRequiredService<AssistantToolSet>();
        var tool = set.Tools.Single(t => t.Info.Name == "agora_delete_article");

        Assert.Equal(AgentScope.Delete, tool.Info.Scope);
        Assert.True(tool.Info.RequiresConfirmation);
        Assert.Null(tool.Info.UndoTool);
        Assert.Equal("agora.content.delete", tool.Info.Permission);

        // El asistente sabe cuándo archivar y cuándo eliminar: la guía de Ágora lo dice.
        var guide = set.Modules.Single(m => m.Code == "agora").AssistantGuide;
        Assert.Contains("archivar", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("definitivo", guide, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_tool_class_can_be_built_from_a_request_scope_and_no_tool_needs_the_mcp_server_context()
    {
        using var app = Compose();
        var sources = app.Services.GetServices<AgentToolSource>().ToList();
        Assert.Equal(5, sources.Count);

        using var scope = app.Services.CreateScope();
        foreach (var source in sources)
        {
            var instance = ActivatorUtilities.CreateInstance(scope.ServiceProvider, source.ToolType);
            Assert.NotNull(instance);
        }
    }

    /// <summary>
    /// Peso de lo que el modelo recibe en cada paso (nombre + descripción + esquema JSON), a 3,5 caracteres por token (la estimación
    /// del contrato del asistente): decide si hace falta cargar herramientas por sub-áreas. Se imprime; no es un tope.
    /// </summary>
    [Fact]
    public void Tool_weight_per_app_is_measured_for_the_prompt_budget()
    {
        using var app = Compose();
        var tools = app.Services.GetRequiredService<AssistantToolSet>().Tools;
        var lines = tools.GroupBy(t => t.Info.Module).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (App: g.Key, Count: g.Count(), Chars: g.Sum(Weight), Max: g.Max(Weight)))
            .ToList();

        output.WriteLine("app | herramientas | caracteres | tokens (÷3,5) | la más pesada (tokens)");
        foreach (var (appCode, count, chars, max) in lines)
        {
            output.WriteLine($"{appCode} | {count} | {chars} | {chars / 3.5:F0} | {max / 3.5:F0}");
        }

        var total = lines.Sum(l => l.Chars);
        output.WriteLine($"total | {tools.Count} | {total} | {total / 3.5:F0} |");
        Assert.True(total > 0);
    }

    private static int Weight(AssistantTool tool) =>
        tool.Info.Name.Length + tool.Info.Description.Length + tool.Info.InputSchema.GetRawText().Length;

    // ---------------------------------------------------------------- Extremo a extremo (PostgreSQL)

    [RequiresPostgresFact]
    public async Task A_person_writes_and_reads_through_the_catalog_with_her_own_session_and_nobody_else_sees_it()
    {
        var ana = await NewAccountAsync("ana", Access, Manage);
        var beto = await NewAccountAsync("beto", Access, Manage);
        var anaSession = await _kit.SessionAsync(ana.Email, ana.Password);
        var betoSession = await _kit.SessionAsync(beto.Email, beto.Password);

        var modules = await ProbeAsync(anaSession, new { op = "modules" });
        Assert.Contains("brisa", modules.Modules);
        var visible = await ProbeAsync(anaSession, new { op = "tools", modules = new[] { "brisa" } });
        Assert.Contains("brisa_create_task", visible.Tools);
        Assert.Contains("brisa_delete_task", visible.Tools);

        var created = await ProbeAsync(anaSession, Invoke("brisa_create_task", new { title = "Desde el asistente" }));
        Assert.Equal("ok", created.Outcome);
        var taskId = JsonDocument.Parse(created.Text).RootElement.GetProperty("id").GetString();

        var listed = await ProbeAsync(anaSession, Invoke("brisa_list_tasks", new { }));
        Assert.Equal("ok", listed.Outcome);
        Assert.Contains("Desde el asistente", listed.Text, StringComparison.Ordinal);

        // La web ve la misma tarea: es el mismo manejador y la misma persona.
        using (var web = await QaSupport.SendAsync(anaSession, HttpMethod.Get, "/api/brisa/tasks"))
        {
            Assert.Contains(taskId!, await web.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var asBeto = await ProbeAsync(betoSession, Invoke("brisa_list_tasks", new { }));
        Assert.DoesNotContain("Desde el asistente", asBeto.Text, StringComparison.Ordinal);
        var tamper = await ProbeAsync(betoSession, Invoke("brisa_delete_task", new { taskId }, confirmed: true));
        Assert.Equal("error", tamper.Outcome); // Un id ajeno no existe para Beto.

        // Eliminar exige la confirmación; con ella se ejecuta y el «undoId» lo revierte.
        var refused = await ProbeAsync(anaSession, Invoke("brisa_delete_task", new { taskId }));
        Assert.Equal(("denied", "assistant.confirmation_required"), (refused.Outcome, refused.ErrorCode));
        var deleted = await ProbeAsync(anaSession, Invoke("brisa_delete_task", new { taskId }, confirmed: true));
        Assert.Equal("ok", deleted.Outcome);
        Assert.DoesNotContain("Desde el asistente", (await ProbeAsync(anaSession, Invoke("brisa_list_tasks", new { }))).Text, StringComparison.Ordinal);
        var undoId = JsonDocument.Parse(deleted.Text).RootElement.GetProperty("undoId").GetString();
        Assert.Equal("ok", (await ProbeAsync(anaSession, Invoke("brisa_undo_change", new { undoId }))).Outcome);
        Assert.Contains("Desde el asistente", (await ProbeAsync(anaSession, Invoke("brisa_list_tasks", new { }))).Text, StringComparison.Ordinal);
    }

    [RequiresPostgresFact]
    public async Task Without_the_permission_the_catalog_denies_and_a_revoked_permission_takes_effect_on_the_next_request()
    {
        var reader = await NewAccountAsync("lectora", Access);
        var nobody = await NewAccountAsync("nadie");
        var readerSession = await _kit.SessionAsync(reader.Email, reader.Password);
        var nobodySession = await _kit.SessionAsync(nobody.Email, nobody.Password);

        var tools = await ProbeAsync(readerSession, new { op = "tools", modules = new[] { "brisa" } });
        Assert.Contains("brisa_list_tasks", tools.Tools);
        Assert.DoesNotContain("brisa_create_task", tools.Tools);
        var write = await ProbeAsync(readerSession, Invoke("brisa_create_task", new { title = "No debería crearse" }));
        Assert.Equal(("denied", "agents.permission.missing"), (write.Outcome, write.ErrorCode));

        Assert.Empty((await ProbeAsync(nobodySession, new { op = "modules" })).Modules);
        Assert.Empty((await ProbeAsync(nobodySession, new { op = "tools", modules = new[] { "brisa" } })).Tools);
        Assert.Equal("denied", (await ProbeAsync(nobodySession, Invoke("brisa_list_tasks", new { }))).Outcome);

        // Quitar el permiso a la persona lo niega desde la siguiente petición, sin cerrar su sesión.
        Assert.Equal("ok", (await ProbeAsync(readerSession, Invoke("brisa_get_settings", new { }))).Outcome);
        await SetPermissionsAsync(reader.RoleId);
        var revoked = await ProbeAsync(readerSession, Invoke("brisa_get_settings", new { }));
        Assert.Equal(("denied", "agents.permission.missing"), (revoked.Outcome, revoked.ErrorCode));
    }

    [RequiresPostgresFact]
    public async Task A_call_for_another_identity_is_denied_and_an_anonymous_request_never_reaches_the_catalog()
    {
        var ana = await NewAccountAsync("identidad", Access, Manage);
        var other = Guid.NewGuid();
        var session = await _kit.SessionAsync(ana.Email, ana.Password);

        var asOther = await ProbeAsync(session, Invoke("brisa_create_task", new { title = "Suplantada" }, asUser: other));
        Assert.Equal(("denied", "assistant.identity_mismatch"), (asOther.Outcome, asOther.ErrorCode));
        Assert.DoesNotContain("Suplantada", (await ProbeAsync(session, Invoke("brisa_list_tasks", new { }))).Text, StringComparison.Ordinal);
        Assert.Empty((await ProbeAsync(session, new { op = "modules", asUser = other })).Modules);

        using var anonymous = _kit.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Post, ProbePath, Invoke("brisa_list_tasks", new { })));
    }

    // ---------------------------------------------------------------- Apoyo

    private static object Invoke(string tool, object arguments, bool confirmed = false, Guid? asUser = null) =>
        new { op = "invoke", tool, arguments, confirmed, asUser };

    private sealed record ProbeAnswer(string Outcome, string Text, string? ErrorCode, string[] Modules, string[] Tools);

    private static async Task<ProbeAnswer> ProbeAsync(HttpClient session, object body)
    {
        using var response = await QaSupport.SendAsync(session, HttpMethod.Post, ProbePath, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {text}");
        return JsonSerializer.Deserialize<ProbeAnswer>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private sealed record Account(Guid Id, Guid RoleId, string Email, string Password);

    /// <summary>Crea una cuenta con un rol propio que tiene exactamente estos permisos (se pueden cambiar después).</summary>
    private async Task<Account> NewAccountAsync(string label, params string[] permissionCodes)
    {
        _ = _kit.Factory.Server;
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<AppUser>>();

        var roleName = $"QA AsistTool {Guid.NewGuid():N}"[..24];
        var role = new AppRole
        {
            Name = roleName,
            NormalizedName = roleName.ToUpperInvariant(),
            Description = "Rol de prueba del catálogo del asistente",
            IsSystemRole = false,
        };
        db.Roles.Add(role);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"qa.asisttool.{label}.{suffix}@pastel.test";
        var password = $"Qa-AsistTool-{suffix}-Passphrase-2026!";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = $"QA catálogo {label}",
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { User = user, RoleId = role.Id });
        await db.SaveChangesAsync();

        await SetPermissionsAsync(role.Id, permissionCodes);
        return new Account(user.Id, role.Id, email, password);
    }

    private async Task SetPermissionsAsync(Guid roleId, params string[] codes)
    {
        using var scope = _kit.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.RolePermissions.RemoveRange(await db.RolePermissions.Where(rp => rp.RoleId == roleId).ToListAsync());
        var permissionIds = await db.Permissions.Where(p => codes.Contains(p.Code)).Select(p => p.Id).ToListAsync();
        Assert.Equal(codes.Length, permissionIds.Count);
        foreach (var permissionId in permissionIds)
        {
            db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionId = permissionId });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Punto de prueba que hace lo que hará el módulo Asistente: llama al catálogo con el <c>HttpContext</c> de la petición. Va detrás de
    /// todo el canal real (CSRF, autenticación por cookie), así que la persona sale de la sesión; <c>asUser</c> simula un id ajeno.
    /// </summary>
    private sealed class ProbeFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map(ProbePath, probe => probe.Run(HandleAsync));
        };

        private static async Task HandleAsync(HttpContext context)
        {
            var current = context.RequestServices.GetRequiredService<ICurrentUser>();
            if (current.UserId is not { } sessionUser)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            var root = body.RootElement;
            var userId = root.TryGetProperty("asUser", out var asUser) && asUser.ValueKind == JsonValueKind.String ? asUser.GetGuid() : sessionUser;
            var catalog = context.RequestServices.GetRequiredService<IAssistantToolCatalog>();
            var cancel = context.RequestAborted;
            ProbeAnswer answer;
            switch (root.GetProperty("op").GetString())
            {
                case "modules":
                    var accessible = await catalog.AccessibleModulesAsync(userId, cancel);
                    answer = new ProbeAnswer("ok", string.Empty, null, [.. accessible.Select(m => m.Code)], []);
                    break;
                case "tools":
                    var requested = root.GetProperty("modules").EnumerateArray().Select(m => m.GetString()!).ToArray();
                    var visible = await catalog.VisibleToolsAsync(userId, requested, cancel);
                    answer = new ProbeAnswer("ok", string.Empty, null, [], [.. visible.Select(t => t.Name)]);
                    break;
                default:
                    var result = await catalog.InvokeAsync(
                        userId, root.GetProperty("tool").GetString()!, root.GetProperty("arguments"), root.GetProperty("confirmed").GetBoolean(),
                        context.RequestServices, cancel);
                    answer = new ProbeAnswer(result.Outcome.ToString().ToLowerInvariant(), result.Text, result.ErrorCode, [], []);
                    break;
            }

            await context.Response.WriteAsJsonAsync(answer, cancel);
        }
    }
}
