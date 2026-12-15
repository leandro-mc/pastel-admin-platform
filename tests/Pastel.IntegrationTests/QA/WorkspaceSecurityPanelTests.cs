using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Xunit;
using static Pastel.IntegrationTests.QA.QaSupport;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Panel y Seguridad de Workspace: autorización por endpoint (401/403), secciones del panel por permiso, sesiones y agentes sin secretos, acciones
/// de escritura sin escalada ni autobloqueo, auditoría de cada acción, postura sin valores sensibles y exportación acotada de la auditoría.
/// Las sesiones, cuentas y eventos de prueba se insertan en la base aislada (un inicio de sesión real por actor: el límite es de 12 por minuto).
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class WorkspaceSecurityPanelTests : IClassFixture<IdentityApiFactory>
{
    private const string AdminEmail = "test.admin@pastel.local";
    private const string AdminPassword = "Local-Only-Test-Admin-2026!";
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private static readonly string[] OverviewOnly = ["settings.overview.read"];
    private static readonly string[] Reader = ["settings.overview.read", "settings.security.read", "settings.audit.read"];
    private static readonly string[] Manager = ["settings.overview.read", "settings.security.read", "settings.security.manage", "settings.audit.read"];

    private readonly IdentityApiFactory _factory;

    public WorkspaceSecurityPanelTests(IdentityApiFactory factory) => _factory = factory;

    // ---------------------------------------------------------------- Autorización

    [RequiresPostgresFact]
    public async Task New_permissions_are_seeded_to_administrator_and_owner_but_not_to_member()
    {
        _ = _factory.Server;
        string[] codes = ["settings.overview.read", "settings.security.read", "settings.security.manage"];
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        foreach (var role in new[] { "ADMINISTRATOR", "OWNER/SUPERUSER" })
        {
            var held = await db.RolePermissions.Where(l => l.Role.NormalizedName == role).Select(l => l.Permission.Code).ToListAsync();
            Assert.All(codes, code => Assert.Contains(code, held));
        }

        var member = await db.RolePermissions.Where(l => l.Role.NormalizedName == "MEMBER").Select(l => l.Permission.Code).ToListAsync();
        Assert.All(codes, code => Assert.DoesNotContain(code, member));
    }

    [RequiresPostgresFact]
    public async Task Every_new_endpoint_rejects_anonymous_with_401_and_a_plain_member_with_403()
    {
        var anonymous = NewClient(_factory);
        var member = await SignedInAsync("member", MemberEmail, MemberPassword);
        var id = Guid.NewGuid();
        (HttpMethod Method, string Path)[] endpoints =
        [
            (HttpMethod.Get, "/api/admin/overview"),
            (HttpMethod.Get, "/api/admin/security/posture"),
            (HttpMethod.Get, "/api/admin/security/sessions"),
            (HttpMethod.Get, "/api/admin/security/agents"),
            (HttpMethod.Get, "/api/admin/security/accounts"),
            (HttpMethod.Delete, $"/api/admin/security/sessions/{id}"),
            (HttpMethod.Post, $"/api/admin/security/users/{id}/revoke-sessions"),
            (HttpMethod.Delete, $"/api/admin/security/agents/{id}"),
            (HttpMethod.Post, $"/api/admin/security/users/{id}/require-password-change"),
            (HttpMethod.Get, "/api/admin/audit/export"),
            (HttpMethod.Get, "/api/admin/audit/stats"),
        ];

        foreach (var (method, path) in endpoints)
        {
            using var denied = await SendAsync(anonymous, method, path);
            Assert.True(denied.StatusCode == HttpStatusCode.Unauthorized, $"Anónimo en {method} {path}: {(int)denied.StatusCode}");

            using var forbidden = await SendAsync(member, method, path);
            await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden);
        }
    }

    [RequiresPostgresFact]
    public async Task A_reader_can_read_security_but_every_write_is_forbidden()
    {
        var reader = await SignedInAsync("reader", Reader);
        var id = Guid.NewGuid();

        foreach (var path in new[] { "/api/admin/security/posture", "/api/admin/security/sessions", "/api/admin/security/agents", "/api/admin/security/accounts", "/api/admin/audit/stats" })
        {
            using var ok = await SendAsync(reader, HttpMethod.Get, path);
            Assert.True(ok.StatusCode == HttpStatusCode.OK, $"{path}: {(int)ok.StatusCode}");
        }

        (HttpMethod Method, string Path)[] writes =
        [
            (HttpMethod.Delete, $"/api/admin/security/sessions/{id}"),
            (HttpMethod.Post, $"/api/admin/security/users/{id}/revoke-sessions"),
            (HttpMethod.Delete, $"/api/admin/security/agents/{id}"),
            (HttpMethod.Post, $"/api/admin/security/users/{id}/require-password-change"),
        ];
        foreach (var (method, path) in writes)
        {
            using var response = await SendAsync(reader, method, path);
            await AssertProblemAsync(response, HttpStatusCode.Forbidden);
        }
    }

    // ---------------------------------------------------------------- Panel

    [RequiresPostgresFact]
    public async Task Overview_only_returns_the_sections_the_caller_may_see()
    {
        var overview = await SignedInAsync("overview", OverviewOnly);
        using (var json = await GetJsonAsync(overview, "/api/admin/overview"))
        {
            var root = json.RootElement;
            Assert.Equal(JsonValueKind.Null, root.GetProperty("people").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("security").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("agents").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("posture").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("events").ValueKind);
            Assert.Equal(JsonValueKind.Object, root.GetProperty("health").ValueKind);
        }

        // Seguridad y auditoría, pero sin «ver usuarios»: no recibe la sección de personas.
        var reader = await SignedInAsync("reader", Reader);
        using (var json = await GetJsonAsync(reader, "/api/admin/overview"))
        {
            var root = json.RootElement;
            Assert.Equal(JsonValueKind.Null, root.GetProperty("people").ValueKind);
            Assert.Equal(JsonValueKind.Object, root.GetProperty("security").ValueKind);
            Assert.Equal(JsonValueKind.Object, root.GetProperty("posture").ValueKind);
            Assert.Equal(JsonValueKind.Array, root.GetProperty("events").ValueKind);
        }
    }

    [RequiresPostgresFact]
    public async Task Overview_for_an_administrator_has_real_aggregates_and_system_health()
    {
        InvalidateCache();
        var admin = await SignedInAsync("admin", AdminEmail, AdminPassword);

        using var json = await GetJsonAsync(admin, "/api/admin/overview");
        var root = json.RootElement;

        var people = root.GetProperty("people");
        Assert.True(people.GetProperty("total").GetInt32() >= 3);
        Assert.Equal(people.GetProperty("total").GetInt32(), people.GetProperty("active").GetInt32() + people.GetProperty("blocked").GetInt32());
        Assert.True(people.GetProperty("administrators").GetInt32() >= 1);
        Assert.True(people.GetProperty("owners").GetInt32() >= 1);

        var security = root.GetProperty("security");
        Assert.True(security.GetProperty("activeSessions").GetInt32() >= 1);
        Assert.Equal(7, security.GetProperty("failedLoginsByDay").GetArrayLength());

        var posture = root.GetProperty("posture");
        var total = posture.EnumerateObject().Sum(p => p.Value.GetInt32());
        Assert.True(total >= 20, "La postura calcula todas sus verificaciones.");

        var health = root.GetProperty("health");
        Assert.Equal("ok", health.GetProperty("status").GetString());
        Assert.Equal("Testing", health.GetProperty("environment").GetString());
        var identity = health.GetProperty("modules").EnumerateArray().Single(m => m.GetProperty("code").GetString() == "identity");
        Assert.Equal(0, identity.GetProperty("pendingMigrations").GetInt32());
        Assert.True(identity.GetProperty("appliedMigrations").GetInt32() > 0);
    }

    [RequiresPostgresFact]
    public async Task Overview_is_cached_for_a_short_time_and_a_security_write_invalidates_it()
    {
        var manager = await SignedInAsync("manager", Manager);
        var victim = await CreateUserAsync("cache");
        InvalidateCache();
        var before = await ActiveSessionsAsync(manager);

        var sessionId = await AddSessionAsync(victim.Id);
        Assert.Equal(before, await ActiveSessionsAsync(manager));

        InvalidateCache();
        Assert.Equal(before + 1, await ActiveSessionsAsync(manager));

        using var revoke = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(before, await ActiveSessionsAsync(manager));
    }

    // ---------------------------------------------------------------- Sesiones

    [RequiresPostgresFact]
    public async Task Sessions_list_flags_the_current_session_filters_by_person_and_exposes_no_secrets()
    {
        var reader = await SignedInAsync("reader", Reader);
        var victim = await CreateUserAsync("lista");
        await AddSessionAsync(victim.Id, "203.0.113.5");
        await AddSessionAsync(victim.Id, "203.0.113.6");

        using (var mine = await GetJsonAsync(reader, "/api/admin/security/sessions?pageSize=100"))
        {
            var items = mine.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Single(items, s => s.GetProperty("isCurrent").GetBoolean());
        }

        var response = await SendAsync(reader, HttpMethod.Get, $"/api/admin/security/sessions?search={Uri.EscapeDataString(victim.Email)}");
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);
        var found = json.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, found.Length);
        Assert.All(found, s =>
        {
            Assert.Equal(victim.Email, s.GetProperty("email").GetString());
            Assert.Equal(2, s.GetProperty("personSessions").GetInt32());
            Assert.False(s.GetProperty("isCurrent").GetBoolean());
        });
        Assert.DoesNotContain("tokenHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refresh", text, StringComparison.OrdinalIgnoreCase);
    }

    [RequiresPostgresFact]
    public async Task Revoking_another_persons_session_closes_it_invalidates_access_and_is_audited()
    {
        var manager = await SignedInAsync("manager", Manager);
        var victim = await CreateUserAsync("revoca");
        var sessionId = await AddSessionAsync(victim.Id);
        var versionBefore = await TokenVersionAsync(victim.Id);

        using var revoke = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        using (var scope = Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            Assert.NotNull((await db.RefreshTokens.SingleAsync(t => t.Id == sessionId)).RevokedAt);
        }

        Assert.Equal(versionBefore + 1, await TokenVersionAsync(victim.Id));
        var entry = await LastAuditAsync(AuditActions.SessionRevoked, victim.Id);
        Assert.NotNull(entry.ActorUserId);
        Assert.Contains(sessionId.ToString(), entry.DetailsJson);

        using var again = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/sessions/{sessionId}");
        var problem = await AssertProblemAsync(again, HttpStatusCode.NotFound);
        Assert.Equal("identity.security.session_not_found", problem.GetProperty("code").GetString());
    }

    [RequiresPostgresFact]
    public async Task The_current_session_cannot_be_revoked_by_its_own_holder()
    {
        var manager = await SignedInAsync("manager", Manager);
        using var list = await GetJsonAsync(manager, "/api/admin/security/sessions?pageSize=100");
        var current = list.RootElement.GetProperty("items").EnumerateArray().Single(s => s.GetProperty("isCurrent").GetBoolean());
        var currentId = current.GetProperty("id").GetGuid();

        using var response = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/sessions/{currentId}");

        var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("identity.security.current_session", problem.GetProperty("code").GetString());
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        Assert.Null((await db.RefreshTokens.SingleAsync(t => t.Id == currentId)).RevokedAt);
    }

    [RequiresPostgresFact]
    public async Task Closing_all_of_a_persons_sessions_also_revokes_their_agent_connections_and_is_audited()
    {
        var manager = await SignedInAsync("manager", Manager);
        var victim = await CreateUserAsync("todas");
        var first = await AddSessionAsync(victim.Id);
        var second = await AddSessionAsync(victim.Id);
        var grantId = await AddAgentGrantAsync(victim.Id, ["read"]);

        using var response = await SendAsync(manager, HttpMethod.Post, $"/api/admin/security/users/{victim.Id}/revoke-sessions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2, json.RootElement.GetProperty("sessionsClosed").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("agentConnectionsRevoked").GetInt32());
        using (var scope = Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            Assert.All(await db.RefreshTokens.Where(t => t.Id == first || t.Id == second).ToListAsync(), t => Assert.NotNull(t.RevokedAt));
            Assert.NotNull((await db.AgentGrants.SingleAsync(g => g.Id == grantId)).RevokedAt);
        }

        Assert.NotNull(await LastAuditAsync(AuditActions.SessionsRevokedAll, victim.Id));
    }

    [RequiresPostgresFact]
    public async Task Closing_all_of_my_own_sessions_keeps_the_current_one_alive()
    {
        var self = await CreateUserAsync("propia", roleName: null, permissions: Manager);
        var client = NewClient(_factory);
        await LoginAsync(client, self.Email, self.Password);
        var other = await AddSessionAsync(self.Id);

        using var response = await SendAsync(client, HttpMethod.Post, $"/api/admin/security/users/{self.Id}/revoke-sessions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, json.RootElement.GetProperty("sessionsClosed").GetInt32());
        using (var scope = Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            Assert.NotNull((await db.RefreshTokens.SingleAsync(t => t.Id == other)).RevokedAt);
        }

        // La sesión actual sigue viva: renueva sin volver a ingresar (el acceso anterior se invalidó, la renovación no).
        using var refresh = await SendAsync(client, HttpMethod.Post, "/api/auth/refresh");
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    // ---------------------------------------------------------------- Sin escalada

    [RequiresPostgresFact]
    public async Task Nobody_but_the_owner_can_touch_the_owners_sessions_agents_or_password_flag()
    {
        var admin = await SignedInAsync("admin", AdminEmail, AdminPassword);
        var manager = await SignedInAsync("manager", Manager);
        var owner = await UserByEmailAsync(OwnerEmail);
        var sessionId = await AddSessionAsync(owner.Id);
        try
        {
            foreach (var client in new[] { admin, manager })
            {
                using var revoke = await SendAsync(client, HttpMethod.Delete, $"/api/admin/security/sessions/{sessionId}");
                Assert.Equal("identity.privilege.owner_account_protected", (await AssertProblemAsync(revoke, HttpStatusCode.Forbidden)).GetProperty("code").GetString());

                using var all = await SendAsync(client, HttpMethod.Post, $"/api/admin/security/users/{owner.Id}/revoke-sessions");
                await AssertProblemAsync(all, HttpStatusCode.Forbidden);

                using var password = await SendAsync(client, HttpMethod.Post, $"/api/admin/security/users/{owner.Id}/require-password-change");
                await AssertProblemAsync(password, HttpStatusCode.Forbidden);
            }

            using var scope = Scope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            Assert.Null((await db.RefreshTokens.SingleAsync(t => t.Id == sessionId)).RevokedAt);
            Assert.False((await db.Users.SingleAsync(u => u.Id == owner.Id)).MustChangePassword);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == AuditActions.PrivilegeDenied && a.TargetUserId == owner.Id));
        }
        finally
        {
            await DeleteSessionAsync(sessionId);
        }
    }

    [RequiresPostgresFact]
    public async Task A_manager_without_an_administrator_role_cannot_act_on_an_administrator()
    {
        var manager = await SignedInAsync("manager", Manager);
        var admin = await UserByEmailAsync(AdminEmail);
        var sessionId = await AddSessionAsync(admin.Id);
        try
        {
            using var revoke = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/sessions/{sessionId}");
            Assert.Equal(
                "identity.privilege.administrator_account_protected",
                (await AssertProblemAsync(revoke, HttpStatusCode.Forbidden)).GetProperty("code").GetString());

            var grantId = await AddAgentGrantAsync(admin.Id, ["read"]);
            using var agent = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/agents/{grantId}");
            await AssertProblemAsync(agent, HttpStatusCode.Forbidden);
            using var scope = Scope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            Assert.Null((await db.AgentGrants.SingleAsync(g => g.Id == grantId)).RevokedAt);
        }
        finally
        {
            await DeleteSessionAsync(sessionId);
            await DeleteAgentGrantsAsync(admin.Id);
        }
    }

    [RequiresPostgresFact]
    public async Task Requiring_a_password_change_refuses_yourself_google_only_accounts_and_blocked_accounts()
    {
        var manager = await SignedInAsync("manager", Manager);
        var me = await UserByEmailAsync(ManagerEmailOf(manager));
        var target = await CreateUserAsync("clave");
        var googleOnly = await CreateUserAsync("google", withPassword: false);
        var blocked = await CreateUserAsync("bloqueada", active: false);

        using var self = await SendAsync(manager, HttpMethod.Post, $"/api/admin/security/users/{me.Id}/require-password-change");
        Assert.Equal("identity.security.self_password_change", (await AssertProblemAsync(self, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        using var google = await SendAsync(manager, HttpMethod.Post, $"/api/admin/security/users/{googleOnly.Id}/require-password-change");
        Assert.Equal("identity.security.no_password", (await AssertProblemAsync(google, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        using var inactive = await SendAsync(manager, HttpMethod.Post, $"/api/admin/security/users/{blocked.Id}/require-password-change");
        Assert.Equal("identity.security.user_inactive", (await AssertProblemAsync(inactive, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        using var missing = await SendAsync(manager, HttpMethod.Post, $"/api/admin/security/users/{Guid.NewGuid()}/require-password-change");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound);

        using var ok = await SendAsync(manager, HttpMethod.Post, $"/api/admin/security/users/{target.Id}/require-password-change");
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.True((await UserByEmailAsync(target.Email)).MustChangePassword);
        Assert.NotNull(await LastAuditAsync(AuditActions.PasswordChangeRequired, target.Id));
    }

    // ---------------------------------------------------------------- Agentes y cuentas

    [RequiresPostgresFact]
    public async Task Agent_connections_are_listed_without_tokens_and_can_be_revoked_once()
    {
        var manager = await SignedInAsync("manager", Manager);
        var victim = await CreateUserAsync("agente");
        var grantId = await AddAgentGrantAsync(victim.Id, ["read", "delete"]);
        InvalidateCache();

        var list = await SendAsync(manager, HttpMethod.Get, $"/api/admin/security/agents?search={Uri.EscapeDataString(victim.Email)}");
        var text = await list.Content.ReadAsStringAsync();
        using (var json = JsonDocument.Parse(text))
        {
            var item = json.RootElement.GetProperty("items").EnumerateArray().Single();
            Assert.Equal(grantId, item.GetProperty("id").GetGuid());
            Assert.Equal("active", item.GetProperty("status").GetString());
            Assert.Contains("delete", item.GetProperty("scopes").EnumerateArray().Select(x => x.GetString()));
        }

        Assert.DoesNotContain("hash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);

        // Un permiso de eliminación vigente se refleja en la postura (consulta agregada contra la base).
        using (var posture = await GetJsonAsync(manager, "/api/admin/security/posture"))
        {
            var check = posture.RootElement.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "agents-delete");
            Assert.Equal("attention", check.GetProperty("outcome").GetString());
        }

        using var revoke = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/agents/{grantId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using (var scope = Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var grant = await db.AgentGrants.SingleAsync(g => g.Id == grantId);
            Assert.NotNull(grant.RevokedAt);
            Assert.Equal("admin", grant.RevokedReason);
        }

        Assert.NotNull(await LastAuditAsync(AuditActions.AgentRevokedByAdmin, victim.Id));
        using var again = await SendAsync(manager, HttpMethod.Delete, $"/api/admin/security/agents/{grantId}");
        await AssertProblemAsync(again, HttpStatusCode.NotFound);

        using var all = await GetJsonAsync(manager, $"/api/admin/security/agents?status=all&search={Uri.EscapeDataString(victim.Email)}");
        Assert.Equal("revoked", all.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("status").GetString());
    }

    [RequiresPostgresFact]
    public async Task Accounts_listing_separates_privileged_locked_and_temporary_and_rejects_unknown_kinds()
    {
        var reader = await SignedInAsync("reader", Reader);
        var locked = await CreateUserAsync("bloqueo", lockedUntil: DateTimeOffset.UtcNow.AddMinutes(30));
        var temporary = await CreateUserAsync("temporal", mustChange: true);

        using (var privileged = await GetJsonAsync(reader, "/api/admin/security/accounts?pageSize=100"))
        {
            var emails = privileged.RootElement.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("email").GetString()).ToArray();
            Assert.Contains(AdminEmail, emails);
            Assert.Contains(OwnerEmail, emails);
            Assert.DoesNotContain(MemberEmail, emails);
        }

        using (var json = await GetJsonAsync(reader, "/api/admin/security/accounts?kind=locked&pageSize=100"))
        {
            var emails = json.RootElement.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("email").GetString()).ToArray();
            Assert.Contains(locked.Email, emails);
            Assert.DoesNotContain(temporary.Email, emails);
        }

        using (var json = await GetJsonAsync(reader, "/api/admin/security/accounts?kind=temporary&pageSize=100"))
        {
            Assert.Contains(temporary.Email, json.RootElement.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("email").GetString()));
        }

        using var invalid = await SendAsync(reader, HttpMethod.Get, "/api/admin/security/accounts?kind=otra");
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest);
    }

    // ---------------------------------------------------------------- Postura

    [RequiresPostgresFact]
    public async Task Posture_reports_checks_with_actions_and_never_leaks_configuration_values()
    {
        var reader = await SignedInAsync("reader", Reader);
        var response = await SendAsync(reader, HttpMethod.Get, "/api/admin/security/posture");
        var text = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(text);
        var checks = json.RootElement.GetProperty("checks").EnumerateArray().ToArray();
        Assert.True(checks.Length >= 20);
        Assert.All(checks.Where(c => c.GetProperty("outcome").GetString() == "attention"),
            c => Assert.False(string.IsNullOrWhiteSpace(c.GetProperty("action").GetString())));
        Assert.Contains("jwt-key", checks.Select(c => c.GetProperty("id").GetString()));

        // Ni claves, ni contraseñas, ni cadenas de conexión: solo conclusiones.
        Assert.DoesNotContain("integration-test-signing-key", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Integration-Test-Passphrase", text, StringComparison.Ordinal);
        Assert.DoesNotContain("pastel_test", text, StringComparison.Ordinal);
        Assert.DoesNotContain("admin.integration@pastel.test", text, StringComparison.Ordinal);

        var summary = json.RootElement.GetProperty("summary");
        Assert.Equal(checks.Length, summary.EnumerateObject().Sum(p => p.Value.GetInt32()));
    }

    // ---------------------------------------------------------------- Auditoría

    [RequiresPostgresFact]
    public async Task Audit_filters_by_category_and_severity_hide_routine_and_include_platform_denials()
    {
        var reader = await SignedInAsync("reader", Reader);
        var target = Guid.NewGuid();
        await AddAuditAsync(target, "auth.refresh.succeeded", "identity");
        await AddAuditAsync(target, AuditActions.PrivilegeDenied, "identity");
        await AddAuditAsync(target, AuditActions.AccessDenied, "platform");
        await AddAuditAsync(target, AuditActions.LoginFailed, "identity");
        var baseUrl = $"/api/admin/audit?targetUserId={target}&pageSize=100";

        using (var all = await GetJsonAsync(reader, baseUrl))
        {
            Assert.Equal(4, all.RootElement.GetProperty("totalCount").GetInt32());
            var denied = all.RootElement.GetProperty("items").EnumerateArray().Single(e => e.GetProperty("action").GetString() == AuditActions.PrivilegeDenied);
            Assert.Equal("high", denied.GetProperty("severity").GetString());
        }

        using (var hidden = await GetJsonAsync(reader, baseUrl + "&hideRoutine=true"))
        {
            var actions = Actions(hidden);
            Assert.DoesNotContain("auth.refresh.succeeded", actions);
            Assert.Contains(AuditActions.AccessDenied, actions);
        }

        using (var privilege = await GetJsonAsync(reader, baseUrl + "&category=privilege"))
        {
            Assert.Equal([AuditActions.AccessDenied, AuditActions.PrivilegeDenied], Actions(privilege).Order(StringComparer.Ordinal).ToArray());
        }

        using (var high = await GetJsonAsync(reader, baseUrl + "&severity=high"))
        {
            Assert.Equal([AuditActions.PrivilegeDenied], Actions(high));
        }

        foreach (var bad in new[] { "&category=nope", "&severity=banana" })
        {
            using var invalid = await SendAsync(reader, HttpMethod.Get, baseUrl + bad);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest);
        }
    }

    [RequiresPostgresFact]
    public async Task Audit_export_is_csv_without_ip_or_details_neutralizes_formulas_is_throttled_and_audited()
    {
        var admin = await SignedInAsync("admin", AdminEmail, AdminPassword);
        var target = Guid.NewGuid();
        await AddAuditAsync(target, AuditActions.LoginFailed, "identity", targetText: "=HYPERLINK(\"http://x\")", ip: "203.0.113.99", details: "{\"after\":{\"secreto\":\"detalle-privado\"}}");
        var path = $"/api/admin/audit/export?targetUserId={target}";

        using var response = await SendAsync(admin, HttpMethod.Get, path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("attachment", response.Content.Headers.ContentDisposition?.ToString());
        Assert.Equal("false", response.Headers.GetValues("X-Pastel-Export-Truncated").Single());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3).ToArray());
        var csv = Encoding.UTF8.GetString(bytes);
        Assert.StartsWith("﻿fecha_utc,gravedad,accion,modulo,actor,objetivo,traza", csv, StringComparison.Ordinal);
        Assert.Equal(2, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("'=HYPERLINK", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.99", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("detalle-privado", csv, StringComparison.Ordinal);

        var exported = await LastAuditAsync(AuditActions.AuditExported, null);
        using var details = JsonDocument.Parse(exported.DetailsJson!);
        Assert.Equal(1, details.RootElement.GetProperty("after").GetProperty("rows").GetInt32());
        Assert.DoesNotContain("203.0.113.99", exported.DetailsJson, StringComparison.Ordinal);

        // Una exportación cada 15 s por persona.
        using var second = await SendAsync(admin, HttpMethod.Get, path);
        var problem = await AssertProblemAsync(second, HttpStatusCode.TooManyRequests);
        Assert.Equal("identity.audit.export_rate_limited", problem.GetProperty("code").GetString());
    }

    [RequiresPostgresFact]
    public async Task Audit_export_is_bounded_to_5000_rows_and_reports_truncation()
    {
        var reader = await SignedInAsync("reader", Reader);
        var target = Guid.NewGuid();
        _ = _factory.Server;
        try
        {
            using (var scope = Scope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var now = DateTimeOffset.UtcNow;
                db.AuditLogs.AddRange(Enumerable.Range(0, 5001).Select(i => new AuditLog
                {
                    Action = AuditActions.LoginFailed,
                    Module = "identity",
                    TargetUserId = target,
                    CreatedAt = now.AddSeconds(-i),
                }));
                await db.SaveChangesAsync();
            }

            using var response = await SendAsync(reader, HttpMethod.Get, $"/api/admin/audit/export?targetUserId={target}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("true", response.Headers.GetValues("X-Pastel-Export-Truncated").Single());
            var lines = (await response.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(5001, lines.Length);
        }
        finally
        {
            using var scope = Scope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await db.AuditLogs.Where(a => a.TargetUserId == target).ExecuteDeleteAsync();
        }
    }

    [RequiresPostgresFact]
    public async Task Audit_stats_report_retention_oldest_event_and_the_export_limit()
    {
        var reader = await SignedInAsync("reader", Reader);

        using var json = await GetJsonAsync(reader, "/api/admin/audit/stats");

        Assert.Equal(365, json.RootElement.GetProperty("retentionDays").GetInt32());
        Assert.Equal(5000, json.RootElement.GetProperty("exportLimit").GetInt32());
        Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("oldestEventAt").ValueKind);
    }

    // ---------------------------------------------------------------- Infraestructura de prueba

    private sealed record Account(Guid Id, string Email, string Password, bool MustChangePassword = false);

    private sealed class State
    {
        public Dictionary<string, HttpClient> Clients { get; } = [];

        public Dictionary<string, string> ManagerEmails { get; } = [];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IdentityApiFactory, State> Shared = new();

    private State Cache => Shared.GetOrCreateValue(_factory);

    private IServiceScope Scope()
    {
        _ = _factory.Server;
        return _factory.Services.CreateScope();
    }

    private void InvalidateCache()
    {
        _ = _factory.Server;
        _factory.Services.GetRequiredService<SecuritySnapshotCache>().Invalidate();
    }

    private async Task<HttpClient> SignedInAsync(string label, string email, string password)
    {
        if (Cache.Clients.TryGetValue(label, out var existing))
        {
            return existing;
        }

        _ = _factory.Server;
        var client = NewClient(_factory);
        await LoginAsync(client, email, password);
        Cache.Clients[label] = client;
        return client;
    }

    /// <summary>Cuenta con un rol propio de prueba que tiene exactamente esos permisos (sin rol de sistema), con una sola sesión por etiqueta.</summary>
    private async Task<HttpClient> SignedInAsync(string label, string[] permissionCodes)
    {
        if (Cache.Clients.TryGetValue(label, out var existing))
        {
            return existing;
        }

        var account = await CreateUserAsync(label, roleName: null, permissions: permissionCodes);
        Cache.ManagerEmails[label] = account.Email;
        var client = await SignedInAsync(label, account.Email, account.Password);
        Cache.ManagerEmails[$"client:{label}"] = account.Email;
        return client;
    }

    private string ManagerEmailOf(HttpClient client) =>
        Cache.Clients.Single(x => ReferenceEquals(x.Value, client)).Key is var label && Cache.ManagerEmails.TryGetValue(label, out var email)
            ? email
            : throw new InvalidOperationException("El cliente no es una cuenta de prueba con rol propio.");

    private async Task<Account> CreateUserAsync(
        string label,
        bool withPassword = true,
        bool active = true,
        bool mustChange = false,
        DateTimeOffset? lockedUntil = null,
        string? roleName = "MEMBER",
        string[]? permissions = null)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"qa.secpanel.{label}.{suffix}@pastel.test";
        var password = $"Qa-Sec-{suffix}-Passphrase-2026!";
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = $"QA panel {label}",
            IsActive = active,
            MustChangePassword = mustChange,
            LockoutEnd = lockedUntil,
        };
        if (withPassword)
        {
            user.PasswordHash = hasher.HashPassword(user, password);
        }

        db.Users.Add(user);
        if (permissions is not null)
        {
            var name = $"QA panel {label} {suffix}";
            var role = new AppRole { Name = name, NormalizedName = name.ToUpperInvariant(), Description = "Rol de prueba", IsSystemRole = false };
            db.Roles.Add(role);
            var ids = await db.Permissions.Where(p => permissions.Contains(p.Code)).Select(p => p.Id).ToListAsync();
            Assert.Equal(permissions.Length, ids.Count);
            db.RolePermissions.AddRange(ids.Select(id => new RolePermission { RoleId = role.Id, PermissionId = id }));
            db.UserRoles.Add(new UserRole { User = user, Role = role });
        }
        else if (roleName is not null)
        {
            var roleId = await db.Roles.Where(r => r.NormalizedName == roleName).Select(r => r.Id).SingleAsync();
            db.UserRoles.Add(new UserRole { User = user, RoleId = roleId });
        }

        await db.SaveChangesAsync();
        return new Account(user.Id, email, password, mustChange);
    }

    private async Task<Account> UserByEmailAsync(string email)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var normalized = email.ToUpperInvariant();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.NormalizedEmail == normalized);
        return new Account(user.Id, user.Email, string.Empty, user.MustChangePassword);
    }

    private async Task<Guid> AddSessionAsync(Guid userId, string? ip = "203.0.113.7")
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var token = new RefreshToken
        {
            UserId = userId,
            TokenHash = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
            CreatedByIp = ip,
        };
        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync();
        return token.Id;
    }

    private async Task DeleteSessionAsync(Guid sessionId)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.RefreshTokens.Where(t => t.Id == sessionId).ExecuteDeleteAsync();
    }

    private async Task<Guid> AddAgentGrantAsync(Guid userId, string[] scopes)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var client = new AgentClient
        {
            ClientId = $"qa-{Guid.NewGuid():N}",
            Name = "Cliente de prueba",
            RedirectUris = ["https://agente.ejemplo.test/callback"],
        };
        var grant = new AgentGrant
        {
            UserId = userId,
            Client = client,
            Module = "identity",
            Scopes = scopes,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
        };
        db.AgentGrants.Add(grant);
        await db.SaveChangesAsync();
        return grant.Id;
    }

    private async Task DeleteAgentGrantsAsync(Guid userId)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.AgentGrants.Where(g => g.UserId == userId).ExecuteDeleteAsync();
    }

    private async Task AddAuditAsync(Guid targetUserId, string action, string module, string? targetText = null, string? ip = null, string? details = null)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            Module = module,
            TargetUserId = targetUserId,
            Target = targetText,
            IpAddress = ip,
            DetailsJson = details,
        });
        await db.SaveChangesAsync();
    }

    private async Task<AuditLog> LastAuditAsync(string action, Guid? targetUserId)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == action && (targetUserId == null || a.TargetUserId == targetUserId))
            .OrderByDescending(a => a.Id)
            .FirstAsync();
    }

    private async Task<int> TokenVersionAsync(Guid userId)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.TokenVersion).SingleAsync();
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await SendAsync(client, HttpMethod.Get, path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body);
    }

    private static async Task<int> ActiveSessionsAsync(HttpClient client)
    {
        using var json = await GetJsonAsync(client, "/api/admin/overview");
        return json.RootElement.GetProperty("security").GetProperty("activeSessions").GetInt32();
    }

    private static string[] Actions(JsonDocument page) =>
        page.RootElement.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("action").GetString()!).ToArray();
}
