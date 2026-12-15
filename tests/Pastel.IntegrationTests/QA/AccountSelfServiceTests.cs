using System.Net;
using System.Text.Json;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// «Mi cuenta»: cada persona edita solo su propia cuenta y solo lo que le corresponde (nombre y zona horaria). Cada prueba usa su
/// host y sus personas, así que no tocan las cuentas sembradas ni comparten el límite por IP.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class AccountSelfServiceTests : IClassFixture<IdentityApiFactory>
{
    private readonly IdentityApiFactory _factory;

    public AccountSelfServiceTests(IdentityApiFactory factory) => _factory = factory;

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task Anonymous_requests_to_the_account_endpoints_get_401()
    {
        using var host = AccountQa.CreateHost(_factory);
        using var client = QaSupport.NewClient(host);

        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(client, HttpMethod.Get, "/api/auth/account"));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            await QaSupport.StatusOfAsync(client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "Intruso", timeZoneId = "UTC" }));
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task A_person_reads_and_edits_only_their_own_account_and_never_another()
    {
        using var host = AccountQa.CreateHost(_factory);
        var ana = await AccountQa.CreateUserAsync(host, "Ana Original");
        var beto = await AccountQa.CreateUserAsync(host, "Beto Original", timeZoneId: "America/Bogota");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        using var read = await QaSupport.SendAsync(client, HttpMethod.Get, "/api/auth/account");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var account = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.Equal("Ana Original", account.RootElement.GetProperty("displayName").GetString());
        Assert.Equal(ana.Email, account.RootElement.GetProperty("email").GetString());
        Assert.Equal(JsonValueKind.Null, account.RootElement.GetProperty("timeZoneId").ValueKind);
        Assert.Equal("America/Costa_Rica", account.RootElement.GetProperty("defaultTimeZoneId").GetString());
        Assert.True(account.RootElement.GetProperty("hasPassword").GetBoolean());

        using var update = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "  Ana   Nueva ", timeZoneId = "America/Mexico_City" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        using var saved = JsonDocument.Parse(await update.Content.ReadAsStringAsync());
        Assert.Equal("Ana Nueva", saved.RootElement.GetProperty("displayName").GetString());
        Assert.Equal("America/Mexico_City", saved.RootElement.GetProperty("timeZoneId").GetString());

        var anaRow = await AccountQa.ReadUserAsync(host, ana.Id);
        Assert.Equal("Ana Nueva", anaRow.DisplayName);
        Assert.Equal("America/Mexico_City", anaRow.TimeZoneId);
        // La otra persona no se toca: ni nombre, ni zona, ni fecha de actualización.
        var betoRow = await AccountQa.ReadUserAsync(host, beto.Id);
        Assert.Equal("Beto Original", betoRow.DisplayName);
        Assert.Equal("America/Bogota", betoRow.TimeZoneId);

        // El nombre vigente se ve de inmediato en /me (sale de la base, no del token que aún trae el nombre viejo) y la sesión sigue abierta.
        using var me = await QaSupport.SendAsync(client, HttpMethod.Get, "/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var meDocument = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        Assert.Equal("Ana Nueva", meDocument.RootElement.GetProperty("user").GetProperty("displayName").GetString());
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task The_target_account_can_never_come_from_the_request()
    {
        using var host = AccountQa.CreateHost(_factory);
        var ana = await AccountQa.CreateUserAsync(host, "Ana Original");
        var beto = await AccountQa.CreateUserAsync(host, "Beto Original");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        // Un identificador en el cuerpo se rechaza (campo desconocido) y en la ruta no existe: no hay forma de apuntar a otra cuenta.
        using var withId = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { userId = beto.Id, displayName = "Hackeado", timeZoneId = (string?)null });
        await QaSupport.AssertProblemAsync(withId, HttpStatusCode.BadRequest);
        Assert.Equal(
            HttpStatusCode.NotFound,
            await QaSupport.StatusOfAsync(client, HttpMethod.Put, $"/api/auth/account/{beto.Id}/profile", new { displayName = "Hackeado" }));

        Assert.Equal("Beto Original", (await AccountQa.ReadUserAsync(host, beto.Id)).DisplayName);
        Assert.Equal("Ana Original", (await AccountQa.ReadUserAsync(host, ana.Id)).DisplayName);
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task Administrative_fields_are_rejected_and_nothing_changes()
    {
        using var host = AccountQa.CreateHost(_factory);
        var ana = await AccountQa.CreateUserAsync(host, "Ana Original", roleName: "Member");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);
        var before = await AccountQa.ReadUserAsync(host, ana.Id);

        object[] attempts =
        [
            new { displayName = "Ana Nueva", roles = new[] { "Administrator" } },
            new { displayName = "Ana Nueva", roleIds = new[] { Guid.NewGuid() } },
            new { displayName = "Ana Nueva", permissions = new[] { "settings.users.update" } },
            new { displayName = "Ana Nueva", isActive = false },
            new { displayName = "Ana Nueva", mustChangePassword = true },
            new { displayName = "Ana Nueva", email = "otra@pastel.test" },
            new { displayName = "Ana Nueva", passwordHash = "x" },
            new { displayName = "Ana Nueva", tokenVersion = 99 },
            new { displayName = "Ana Nueva", lockoutEnd = DateTimeOffset.UtcNow.AddYears(1) },
        ];
        foreach (var attempt in attempts)
        {
            using var response = await QaSupport.SendAsync(client, HttpMethod.Put, "/api/auth/account/profile", attempt);
            await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
        }

        var after = await AccountQa.ReadUserAsync(host, ana.Id);
        Assert.Equal("Ana Original", after.DisplayName);
        Assert.Equal(before.Email, after.Email);
        Assert.Equal(before.IsActive, after.IsActive);
        Assert.Equal(before.MustChangePassword, after.MustChangePassword);
        Assert.Equal(before.TokenVersion, after.TokenVersion);
        Assert.Equal(before.PasswordHash, after.PasswordHash);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(
            before.UserRoles.Select(x => x.Role.Name).Order(),
            after.UserRoles.Select(x => x.Role.Name).Order());
        Assert.Empty(await AccountQa.AuditAsync(host, ana.Id, "user.profile.updated"));
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task Invalid_names_and_zones_return_field_errors_and_save_nothing()
    {
        using var host = AccountQa.CreateHost(_factory);
        var ana = await AccountQa.CreateUserAsync(host, "Ana Original", timeZoneId: "America/Bogota");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        (object Body, string Field)[] cases =
        [
            (new { displayName = "A", timeZoneId = "UTC" }, "displayName"),
            (new { displayName = new string('x', 101), timeZoneId = "UTC" }, "displayName"),
            (new { displayName = "Ana\nPérez", timeZoneId = "UTC" }, "displayName"),
            (new { displayName = (string?)null, timeZoneId = "UTC" }, "displayName"),
            (new { displayName = "Ana Nueva", timeZoneId = "Mars/Olympus_Mons" }, "timeZoneId"),
            (new { displayName = "Ana Nueva", timeZoneId = "../../etc/passwd" }, "timeZoneId"),
            (new { displayName = "Ana Nueva", timeZoneId = new string('A', 80) }, "timeZoneId"),
        ];
        foreach (var (body, field) in cases)
        {
            using var response = await QaSupport.SendAsync(client, HttpMethod.Put, "/api/auth/account/profile", body);
            var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.Equal("identity.account.invalid", problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"Falta el error del campo {field}.");
        }

        var row = await AccountQa.ReadUserAsync(host, ana.Id);
        Assert.Equal("Ana Original", row.DisplayName);
        Assert.Equal("America/Bogota", row.TimeZoneId);
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task Each_real_change_is_audited_with_the_changed_fields_and_a_no_op_is_not()
    {
        using var host = AccountQa.CreateHost(_factory);
        var ana = await AccountQa.CreateUserAsync(host, "Ana Original");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        using var first = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "Ana Nueva", timeZoneId = "America/Panama" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var same = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "Ana Nueva", timeZoneId = "America/Panama" });
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        using var onlyZone = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "Ana Nueva", timeZoneId = (string?)null });
        Assert.Equal(HttpStatusCode.OK, onlyZone.StatusCode);

        var entries = await AccountQa.AuditAsync(host, ana.Id, "user.profile.updated");
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => Assert.Equal(ana.Id, entry.ActorUserId));

        using var firstDetails = JsonDocument.Parse(entries[0].DetailsJson!);
        Assert.Equal("Ana Original", firstDetails.RootElement.GetProperty("before").GetProperty("displayName").GetString());
        Assert.Equal("Ana Nueva", firstDetails.RootElement.GetProperty("after").GetProperty("displayName").GetString());
        Assert.Equal("America/Panama", firstDetails.RootElement.GetProperty("after").GetProperty("timeZoneId").GetString());

        // El segundo cambio solo tocó la zona: el nombre no figura en el detalle.
        using var secondDetails = JsonDocument.Parse(entries[1].DetailsJson!);
        Assert.False(secondDetails.RootElement.GetProperty("after").TryGetProperty("displayName", out _));
        Assert.Equal("America/Panama", secondDetails.RootElement.GetProperty("before").GetProperty("timeZoneId").GetString());
        Assert.Null((await AccountQa.ReadUserAsync(host, ana.Id)).TimeZoneId);
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task A_session_with_a_temporary_password_cannot_use_the_account_endpoints()
    {
        using var host = AccountQa.CreateHost(_factory);
        var temp = await AccountQa.CreateUserAsync(host, "Con temporal", mustChangePassword: true);
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, temp.Email, AccountQa.Password);

        // La ruta no está en la lista de permitidas con contraseña temporal: se niega antes de llegar al endpoint.
        using var read = await QaSupport.SendAsync(client, HttpMethod.Get, "/api/auth/account");
        var problem = await QaSupport.AssertProblemAsync(read, HttpStatusCode.Forbidden);
        Assert.Equal("platform.password_change_required", problem.GetProperty("code").GetString());
        Assert.Equal("Con temporal", (await AccountQa.ReadUserAsync(host, temp.Id)).DisplayName);
    }

    [Trait("RequirementId", "F0-S401")]
    [RequiresPostgresFact]
    public async Task A_google_only_account_can_edit_its_profile_and_is_reported_without_password()
    {
        using var host = AccountQa.CreateHost(_factory);
        var google = await AccountQa.CreateUserAsync(host, "Con Google");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, google.Email, AccountQa.Password);
        // La sesión ya abierta sigue valiendo: se deja la cuenta como la dejaría vincular Google (sin contraseña).
        await AccountQa.MakeGoogleOnlyAsync(host, google.Id);

        using var read = await QaSupport.SendAsync(client, HttpMethod.Get, "/api/auth/account");
        using var account = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.False(account.RootElement.GetProperty("hasPassword").GetBoolean());
        Assert.True(account.RootElement.GetProperty("googleLinked").GetBoolean());

        using var update = await QaSupport.SendAsync(
            client, HttpMethod.Put, "/api/auth/account/profile", new { displayName = "Con Google Nuevo", timeZoneId = "UTC" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
    }
}
