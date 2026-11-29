using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Accesos por aplicación (docs/SECURITY.md, «Permisos y jerarquía administrativa»): lo que toda cuenta tiene, lo que se
/// activa por cuenta propia y lo que solo asigna quien posee los permisos. Necesitan la base aislada.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AppAccessTests : IClassFixture<IdentityApiFactory>
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string AdminEmail = "test.admin@pastel.local";
    private const string AdminPassword = "Local-Only-Test-Admin-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private readonly IdentityApiFactory _factory;

    public AppAccessTests(IdentityApiFactory factory) => _factory = factory;

    [RequiresPostgresFact]
    public async Task Every_account_gets_only_the_agora_interaction_without_a_role()
    {
        using var member = await ClientAsync(MemberEmail, MemberPassword);

        var permissions = await PermissionsAsync(member);

        Assert.Contains("agora.saved.manage", permissions);
        Assert.DoesNotContain("agora.content.manage", permissions);
        Assert.DoesNotContain(permissions, code => code.StartsWith("cosecha.", StringComparison.Ordinal));
        Assert.DoesNotContain(permissions, code => code.StartsWith("huella.", StringComparison.Ordinal));
    }

    [RequiresPostgresFact]
    public async Task A_member_activates_and_removes_only_self_service_apps()
    {
        using var anonymous = QaSupport.NewClient(_factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(anonymous, HttpMethod.Put, "/api/auth/apps/balance"));

        using var member = await ClientAsync(MemberEmail, MemberPassword);
        foreach (var reserved in new[] { "agora", "cosecha", "huella", "identity" })
        {
            Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(member, HttpMethod.Put, $"/api/auth/apps/{reserved}"));
        }

        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(member, HttpMethod.Put, "/api/auth/apps/balance"));
        Assert.Contains("balance.access", await PermissionsAsync(member));
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(member, HttpMethod.Delete, "/api/auth/apps/balance"));
        Assert.DoesNotContain("balance.access", await PermissionsAsync(member));
    }

    [RequiresPostgresFact]
    public async Task App_roles_are_managed_only_by_who_holds_their_permissions()
    {
        using var owner = await ClientAsync(OwnerEmail, OwnerPassword);
        using var admin = await ClientAsync(AdminEmail, AdminPassword);
        using var member = await ClientAsync(MemberEmail, MemberPassword);
        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Get, "/api/admin/apps/agora/access"));
        Assert.Equal(HttpStatusCode.NotFound, await QaSupport.StatusOfAsync(owner, HttpMethod.Get, "/api/admin/apps/huella/access"));

        var agora = await GetAsync(owner, "/api/admin/apps/agora/access?search=test.member");
        var memberId = agora.GetProperty("users")[0].GetProperty("id").GetGuid();
        var author = RoleId(agora, "Ágora — Autor");
        var balance = RoleId(await GetAsync(owner, "/api/admin/apps/balance/access"), "Balance — Usuario");
        var path = $"/api/admin/apps/agora/access/{memberId}";

        Assert.Equal(HttpStatusCode.Forbidden, await QaSupport.StatusOfAsync(member, HttpMethod.Put, path, new { roleIds = new[] { author } }));
        using (var denied = await QaSupport.SendAsync(admin, HttpMethod.Put, path, new { roleIds = new[] { author } }))
        {
            var problem = await QaSupport.AssertProblemAsync(denied, HttpStatusCode.Forbidden);
            Assert.Equal("identity.privilege.permission_not_held", problem.GetProperty("code").GetString());
        }

        using (var foreignRole = await QaSupport.SendAsync(owner, HttpMethod.Put, path, new { roleIds = new[] { balance } }))
        {
            var problem = await QaSupport.AssertProblemAsync(foreignRole, HttpStatusCode.BadRequest);
            Assert.Equal("identity.app.role_not_in_app", problem.GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Put, path, new { roleIds = new[] { author } }));
        Assert.Contains("agora.content.manage", await PermissionsAsync(member));
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(owner, HttpMethod.Put, path, new { roleIds = Array.Empty<Guid>() }));
        Assert.DoesNotContain("agora.content.manage", await PermissionsAsync(member));
    }

    [RequiresPostgresFact]
    public async Task Registration_activates_only_the_chosen_self_service_apps()
    {
        // El entorno de pruebas trae el registro cerrado: se abre solo para este caso.
        using var open = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:Local:SelfRegistrationEnabled"] = "true" })));
        using var client = QaSupport.NewClient(open);
        var email = $"registro-{Guid.NewGuid():N}@pastel.local";
        const string password = "Local-Only-Test-Register-2026!";

        using (var reserved = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/register", new { email, displayName = "Registro QA", password, apps = new[] { "cosecha" } }))
        {
            var problem = await QaSupport.AssertProblemAsync(reserved, HttpStatusCode.BadRequest);
            Assert.Equal("identity.register.invalid", problem.GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.Created, await QaSupport.StatusOfAsync(
            client, HttpMethod.Post, "/api/auth/register", new { email, displayName = "Registro QA", password, apps = new[] { "balance" } }));

        var permissions = await PermissionsAsync(client);
        Assert.Contains("balance.access", permissions);
        Assert.DoesNotContain("brisa.access", permissions);
        Assert.DoesNotContain(permissions, code => code.StartsWith("cosecha.", StringComparison.Ordinal));
    }

    private async Task<HttpClient> ClientAsync(string email, string password)
    {
        var client = QaSupport.NewClient(_factory);
        await QaSupport.LoginAsync(client, email, password);
        return client;
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<string[]> PermissionsAsync(HttpClient client) =>
        (await GetAsync(client, "/api/auth/me")).GetProperty("permissions").EnumerateArray().Select(x => x.GetString()!).ToArray();

    private static Guid RoleId(JsonElement access, string name) =>
        access.GetProperty("roles").EnumerateArray().Single(role => role.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
}
