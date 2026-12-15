using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Pastel.Modules.Identity.Features.Storage;
using Pastel.Modules.Identity.Persistence;
using Xunit;
using static Pastel.IntegrationTests.QA.QaSupport;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Pantallas «Respaldos» y «Almacenamiento» de Workspace (API): solo la persona propietaria, validación estricta con listas cerradas,
/// auditoría de lecturas y cambios, límites de uso, respuestas sin secretos y degradación honesta del panel de almacenamiento.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class OperationsApiTests : IClassFixture<IdentityApiFactory>, IAsyncLifetime
{
    private const string OwnerEmail = "test.owner@pastel.local";
    private const string OwnerPassword = "Local-Only-Test-Owner-2026!";
    private const string AdminEmail = "test.admin@pastel.local";
    private const string AdminPassword = "Local-Only-Test-Admin-2026!";
    private const string MemberEmail = "test.member@pastel.local";
    private const string MemberPassword = "Local-Only-Test-Member-2026!";

    private const string BackupsRead = "platform.backups.read";
    private const string BackupsManage = "platform.backups.manage";
    private const string StorageRead = "platform.storage.read";

    private static readonly (HttpMethod Method, string Path, object? Body)[] Endpoints =
    [
        (HttpMethod.Get, "/api/admin/backups", null),
        (HttpMethod.Get, "/api/admin/backups/history", null),
        (HttpMethod.Put, "/api/admin/backups/settings", new { frequency = "daily", preferredHourUtc = 7, retentionDays = 30 }),
        (HttpMethod.Post, "/api/admin/backups/request", null),
        (HttpMethod.Get, "/api/admin/storage", null),
    ];

    private readonly IdentityApiFactory _factory;
    private WebApplicationFactory<global::Program> _host = null!;

    public OperationsApiTests(IdentityApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        // Host propio con límites altos: todas las pruebas usan a la misma persona propietaria y el límite es por persona.
        _host = NewHost(600, 600);
        await ResetAsync();
    }

    public async Task DisposeAsync()
    {
        await ResetAsync();
        _host.Dispose();
    }

    private WebApplicationFactory<global::Program> NewHost(int readPerMinute, int writePerMinute)
    {
        var host = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Identity:Operations:ReadPerMinute"] = readPerMinute.ToString(),
                ["Identity:Operations:WritePerMinute"] = writePerMinute.ToString(),
            })));
        _ = host.Server;
        return host;
    }

    private async Task<HttpClient> SignedInAsync(string email, string password, WebApplicationFactory<global::Program>? host = null)
    {
        var client = NewClient(host ?? _host);
        await LoginAsync(client, email, password);
        return client;
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("PASTEL_TEST_CONNECTION_STRING"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<T?> ScalarAsync<T>(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }

    private static async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task ResetAsync()
    {
        _ = _factory.Server; // aplica las migraciones
        await ExecuteAsync(
            """
            TRUNCATE identity.backup_runs;
            DELETE FROM identity.backup_settings;
            DELETE FROM identity.storage_snapshots;
            DELETE FROM identity.audit_logs WHERE "Action" LIKE 'admin.backups.%' OR "Action" = 'admin.storage.viewed';
            """);
    }

    private static Task<long> AuditCountAsync(string action) =>
        ScalarAsync<long>("SELECT count(*) FROM identity.audit_logs WHERE \"Action\" = @a AND \"Module\" = 'identity'", ("a", action));

    private static async Task<JsonElement> JsonOfAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Se esperaba {(int)expected} y se obtuvo {(int)response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static void AssertNoSecrets(string body)
    {
        foreach (var forbidden in new[]
        {
            "Host=", "Username=", "Password=", "postgres://", "postgresql://", "neon.tech", "NEON_", "DATABASE_URL",
            "BACKUP_REPO", "GH_TOKEN", "github.com", "age1", "AGE-SECRET-KEY", "leandro-mc",
        })
        {
            Assert.DoesNotContain(forbidden, body, StringComparison.OrdinalIgnoreCase);
        }

        // Ni el usuario ni la contraseña reales de la conexión de pruebas.
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PASTEL_TEST_CONNECTION_STRING"));
        foreach (var value in new[] { connection.Password, connection.Username }.Where(x => !string.IsNullOrEmpty(x) && x.Length >= 6))
        {
            Assert.DoesNotContain(value!, body, StringComparison.Ordinal);
        }
    }

    // ---------------------------------------------------------------- autorización

    [RequiresPostgresFact]
    public async Task Anonymous_requests_are_401_on_every_endpoint()
    {
        using var anonymous = NewClient(_host);
        foreach (var (method, path, body) in Endpoints)
        {
            using var response = await SendAsync(anonymous, method, path, body);
            await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        }

        Assert.Equal(0L, await AuditCountAsync("admin.backups.viewed") + await AuditCountAsync("admin.backups.requested"));
    }

    [RequiresPostgresFact]
    public async Task Administrator_and_member_are_403_on_every_endpoint_and_nothing_changes()
    {
        foreach (var (email, password) in new[] { (AdminEmail, AdminPassword), (MemberEmail, MemberPassword) })
        {
            using var client = await SignedInAsync(email, password);
            foreach (var (method, path, body) in Endpoints)
            {
                using var response = await SendAsync(client, method, path, body);
                await AssertProblemAsync(response, HttpStatusCode.Forbidden);
            }
        }

        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_settings"));
        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_runs"));
        Assert.Equal(0L, await AuditCountAsync("admin.backups.settings.changed"));
        Assert.Equal(0L, await AuditCountAsync("admin.backups.requested"));
        Assert.Equal(0L, await AuditCountAsync("admin.backups.viewed"));
        Assert.Equal(0L, await AuditCountAsync("admin.storage.viewed"));
    }

    [RequiresPostgresFact]
    public async Task Only_the_owner_holds_the_three_permissions()
    {
        foreach (var (email, password, expected) in new[]
        {
            (OwnerEmail, OwnerPassword, true),
            (AdminEmail, AdminPassword, false),
            (MemberEmail, MemberPassword, false),
        })
        {
            using var client = await SignedInAsync(email, password);
            using var response = await SendAsync(client, HttpMethod.Get, "/api/auth/me");
            var permissions = (await JsonOfAsync(response)).GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ToArray();
            foreach (var code in new[] { BackupsRead, BackupsManage, StorageRead })
            {
                Assert.Equal(expected, permissions.Contains(code));
            }
        }
    }

    [RequiresPostgresFact]
    public async Task The_permissions_cannot_be_given_to_a_custom_role_or_to_one_account()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);
        var ids = new List<Guid>();
        foreach (var code in new[] { BackupsRead, BackupsManage, StorageRead })
        {
            ids.Add(await ScalarAsync<Guid>("SELECT \"Id\" FROM identity.permissions WHERE \"Code\" = @c", ("c", code)));
        }

        // Rol personalizado con alguno de los permisos: rechazado (no son permisos de plataforma de rol).
        var roleName = $"QA ops {Guid.NewGuid():N}"[..20];
        using var role = await SendAsync(owner, HttpMethod.Post, "/api/admin/roles", new { name = roleName, description = "No debe crearse", permissionIds = ids });
        Assert.True(role.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.BadRequest, $"Respuesta inesperada {(int)role.StatusCode}.");
        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.roles WHERE \"Name\" = @n", ("n", roleName)));

        // Excepción individual para una cuenta que no es propietaria: rechazada y sin efecto.
        var memberId = await ScalarAsync<Guid>("SELECT \"Id\" FROM identity.users WHERE \"NormalizedEmail\" = @e", ("e", MemberEmail.ToUpperInvariant()));
        using var grant = await SendAsync(
            owner, HttpMethod.Put, $"/api/admin/users/{memberId}/permissions",
            new { changes = ids.Select(id => new { permissionId = id, effect = "Grant" }).ToArray() });
        Assert.True(grant.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.BadRequest, $"Respuesta inesperada {(int)grant.StatusCode}.");
        Assert.Equal(
            0L,
            await ScalarAsync<long>(
                "SELECT count(*) FROM identity.user_permission_overrides o JOIN identity.permissions p ON p.\"Id\" = o.\"PermissionId\" WHERE p.\"Code\" LIKE 'platform.backups.%' OR p.\"Code\" = 'platform.storage.read'"));
        Assert.Equal(
            0L,
            await ScalarAsync<long>(
                "SELECT count(*) FROM identity.role_permissions rp JOIN identity.permissions p ON p.\"Id\" = rp.\"PermissionId\" JOIN identity.roles r ON r.\"Id\" = rp.\"RoleId\" WHERE (p.\"Code\" LIKE 'platform.backups.%' OR p.\"Code\" = 'platform.storage.read') AND r.\"NormalizedName\" <> 'OWNER/SUPERUSER'"));
    }

    // ---------------------------------------------------------------- respaldos

    [RequiresPostgresFact]
    public async Task Owner_reads_the_status_with_closed_options_and_no_secrets()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);

        using var response = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups");
        var body = await response.Content.ReadAsStringAsync();
        AssertNoSecrets(body);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.False(root.GetProperty("settingsSaved").GetBoolean());
        var settings = root.GetProperty("settings");
        Assert.Equal("daily", settings.GetProperty("frequency").GetString());
        Assert.Equal(7, settings.GetProperty("preferredHourUtc").GetInt32());
        Assert.Equal(30, settings.GetProperty("retentionDays").GetInt32());
        Assert.Equal("never", root.GetProperty("health").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("lastSuccess").ValueKind);
        var options = root.GetProperty("options");
        Assert.Equal(
            ["every_6h", "every_12h", "daily", "weekly", "disabled"],
            options.GetProperty("frequencies").EnumerateArray().Select(x => x.GetProperty("value").GetString()!).ToArray());
        Assert.Equal([7, 14, 30, 60, 90, 180, 365], options.GetProperty("retentionDays").EnumerateArray().Select(x => x.GetInt32()).ToArray());
        Assert.Equal(17, options.GetProperty("gateMinuteUtc").GetInt32());
        Assert.Equal([0, 5, 10, 15, 20], options.GetProperty("gateHoursUtc").EnumerateArray().Select(x => x.GetInt32()).ToArray());

        // Leer no crea la configuración: la fila solo se crea al guardar.
        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_settings"));
    }

    [RequiresPostgresFact]
    public async Task Owner_changes_the_settings_and_the_change_is_audited_with_before_and_after()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);
        var body = new { frequency = "weekly", preferredHourUtc = 3, retentionDays = 90 };

        using var response = await SendAsync(owner, HttpMethod.Put, "/api/admin/backups/settings", body);
        var root = await JsonOfAsync(response);

        Assert.True(root.GetProperty("settingsSaved").GetBoolean());
        Assert.Equal("weekly", root.GetProperty("settings").GetProperty("frequency").GetString());
        Assert.Equal(3, root.GetProperty("settings").GetProperty("preferredHourUtc").GetInt32());
        Assert.Equal(90, root.GetProperty("settings").GetProperty("retentionDays").GetInt32());
        Assert.Equal("weekly", await ScalarAsync<string>("SELECT frequency FROM identity.backup_settings WHERE id = 1"));
        Assert.Equal((short)3, await ScalarAsync<short>("SELECT preferred_hour_utc FROM identity.backup_settings WHERE id = 1"));
        Assert.Equal(90, await ScalarAsync<int>("SELECT retention_days FROM identity.backup_settings WHERE id = 1"));

        var details = await ScalarAsync<string>(
            "SELECT \"DetailsJson\"::text FROM identity.audit_logs WHERE \"Action\" = 'admin.backups.settings.changed' ORDER BY \"Id\" DESC LIMIT 1");
        Assert.NotNull(details);
        using var audit = JsonDocument.Parse(details!);
        Assert.Equal("daily", audit.RootElement.GetProperty("before").GetProperty("frequency").GetString());
        Assert.Equal("weekly", audit.RootElement.GetProperty("after").GetProperty("frequency").GetString());
        Assert.Equal(90, audit.RootElement.GetProperty("after").GetProperty("retentionDays").GetInt32());
        Assert.Equal(1L, await AuditCountAsync("admin.backups.settings.changed"));
        Assert.NotNull(await ScalarAsync<Guid?>("SELECT \"ActorUserId\" FROM identity.audit_logs WHERE \"Action\" = 'admin.backups.settings.changed' LIMIT 1"));

        // Guardar los mismos valores no cambia nada ni llena la auditoría.
        using var repeat = await SendAsync(owner, HttpMethod.Put, "/api/admin/backups/settings", body);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal(1L, await AuditCountAsync("admin.backups.settings.changed"));
    }

    public static TheoryData<string, string> InvalidSettings => new()
    {
        { """{"frequency":"hourly","preferredHourUtc":7,"retentionDays":30}""", "frequency" },
        { """{"frequency":"DAILY","preferredHourUtc":7,"retentionDays":30}""", "frequency" },
        { """{"frequency":" daily","preferredHourUtc":7,"retentionDays":30}""", "frequency" },
        { """{"frequency":"daily'; DROP TABLE identity.backup_runs;--","preferredHourUtc":7,"retentionDays":30}""", "frequency" },
        { """{"frequency":"","preferredHourUtc":7,"retentionDays":30}""", "frequency" },
        { """{"preferredHourUtc":7,"retentionDays":30}""", "frequency" },
        { """{"frequency":"daily","preferredHourUtc":24,"retentionDays":30}""", "preferredHourUtc" },
        { """{"frequency":"daily","preferredHourUtc":-1,"retentionDays":30}""", "preferredHourUtc" },
        { """{"frequency":"daily","retentionDays":30}""", "preferredHourUtc" },
        { """{"frequency":"daily","preferredHourUtc":7,"retentionDays":6}""", "retentionDays" },
        { """{"frequency":"daily","preferredHourUtc":7,"retentionDays":31}""", "retentionDays" },
        { """{"frequency":"daily","preferredHourUtc":7,"retentionDays":366}""", "retentionDays" },
        { """{"frequency":"daily","preferredHourUtc":7,"retentionDays":0}""", "retentionDays" },
        { """{"frequency":"daily","preferredHourUtc":7}""", "retentionDays" },
        { """{}""", "frequency" },
    };

    [RequiresPostgresFact]
    public async Task Invalid_settings_are_rejected_with_field_errors_and_change_nothing()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);

        foreach (var row in InvalidSettings)
        {
            var json = (string)row[0];
            var field = (string)row[1];
            using var request = new HttpRequestMessage(HttpMethod.Put, "/api/admin/backups/settings")
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-CSRF-TOKEN", await CsrfTokenAsync(owner));
            using var response = await owner.SendAsync(request);
            var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.Equal("identity.backups.invalid_settings", problem.GetProperty("code").GetString());
            Assert.Contains(field, problem.GetRawText(), StringComparison.Ordinal);
        }

        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_settings"));
        Assert.Equal(0L, await AuditCountAsync("admin.backups.settings.changed"));
    }

    [RequiresPostgresFact]
    public async Task Wrongly_typed_or_malformed_bodies_are_400_without_internal_details()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);

        foreach (var json in new[]
        {
            """{"frequency":5,"preferredHourUtc":7,"retentionDays":30}""",
            """{"frequency":"daily","preferredHourUtc":"siete","retentionDays":30}""",
            """{"frequency":"daily","preferredHourUtc":7.5,"retentionDays":30}""",
            """{"frequency":"daily",""",
            "[]",
            "null",
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, "/api/admin/backups/settings")
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("X-CSRF-TOKEN", await CsrfTokenAsync(owner));
            using var response = await owner.SendAsync(request);
            Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnsupportedMediaType, $"{json} → {(int)response.StatusCode}");
            await AssertProblemAsync(response, response.StatusCode);
        }

        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_settings"));
    }

    [RequiresPostgresFact]
    public async Task Changes_without_the_csrf_token_are_rejected()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);

        using var put = new HttpRequestMessage(HttpMethod.Put, "/api/admin/backups/settings")
        {
            Content = JsonContent.Create(new { frequency = "weekly", preferredHourUtc = 3, retentionDays = 90 }),
        };
        using var putResponse = await owner.SendAsync(put);
        using var post = new HttpRequestMessage(HttpMethod.Post, "/api/admin/backups/request");
        using var postResponse = await owner.SendAsync(post);

        Assert.Equal(HttpStatusCode.Forbidden, putResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, postResponse.StatusCode);
        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_settings"));
    }

    [RequiresPostgresFact]
    public async Task Requesting_a_backup_flags_it_once_and_is_audited()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);

        using var first = await SendAsync(owner, HttpMethod.Post, "/api/admin/backups/request");
        var root = await JsonOfAsync(first, HttpStatusCode.Accepted);
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("requestPendingSince").ValueKind);
        Assert.Equal(1L, await ScalarAsync<long>("SELECT count(*) FROM identity.backup_settings WHERE id = 1 AND run_requested_at IS NOT NULL AND run_requested_by IS NOT NULL"));
        Assert.Equal(1L, await AuditCountAsync("admin.backups.requested"));

        // Una solicitud en espera no se duplica.
        using var second = await SendAsync(owner, HttpMethod.Post, "/api/admin/backups/request");
        var problem = await AssertProblemAsync(second, HttpStatusCode.Conflict);
        Assert.Equal("identity.backups.request_pending", problem.GetProperty("code").GetString());
        Assert.Equal(1L, await AuditCountAsync("admin.backups.requested"));

        // El estado la muestra como pendiente y el próximo respaldo se espera en el siguiente ciclo del flujo (minuto 17).
        using var status = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups");
        var state = await JsonOfAsync(status);
        Assert.NotEqual(JsonValueKind.Null, state.GetProperty("requestPendingSince").ValueKind);
        Assert.Equal(17, state.GetProperty("nextRunAt").GetDateTimeOffset().Minute);

        // Cuando el flujo la atiende (la limpia), se puede pedir otra.
        await ExecuteAsync("UPDATE identity.backup_settings SET run_requested_at = NULL, run_requested_by = NULL WHERE id = 1");
        using var third = await SendAsync(owner, HttpMethod.Post, "/api/admin/backups/request");
        Assert.Equal(HttpStatusCode.Accepted, third.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task History_is_paginated_newest_first_and_never_echoes_free_text_from_the_table()
    {
        var baseTime = new DateTimeOffset(2026, 12, 1, 7, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 25; i++)
        {
            await ExecuteAsync(
                "INSERT INTO identity.backup_runs (started_at, finished_at, status, label, size_bytes, duration_ms, error_code) VALUES (@s, @f, 'success', 'programado', @size, 1500, NULL)",
                ("s", baseTime.AddDays(i)), ("f", baseTime.AddDays(i).AddMinutes(2)), ("size", 1_000_000L + i));
        }

        // Valores que no deberían existir (alguien escribió en la tabla a mano): se muestran como genéricos.
        await ExecuteAsync(
            "INSERT INTO identity.backup_runs (started_at, finished_at, status, label, size_bytes, duration_ms, error_code) VALUES (@s, @f, 'failed', 'etiqueta-rara', NULL, 90, 'postgres-secreto-interno')",
            ("s", baseTime.AddDays(40)), ("f", baseTime.AddDays(40).AddMinutes(1)));

        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);
        using var page1 = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups/history?page=1&pageSize=10");
        var body = await page1.Content.ReadAsStringAsync();
        AssertNoSecrets(body);
        Assert.DoesNotContain("postgres-secreto-interno", body, StringComparison.Ordinal);
        Assert.DoesNotContain("etiqueta-rara", body, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(26, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(10, root.GetProperty("items").GetArrayLength());
        var first = root.GetProperty("items")[0];
        Assert.Equal("failed", first.GetProperty("status").GetString());
        Assert.Equal("otro", first.GetProperty("label").GetString());
        Assert.Equal("unknown", first.GetProperty("errorCode").GetString());

        var finished = root.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("finishedAt").GetDateTimeOffset()).ToArray();
        Assert.Equal(finished.OrderByDescending(x => x), finished);

        using var page3 = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups/history?page=3&pageSize=10");
        Assert.Equal(6, (await JsonOfAsync(page3)).GetProperty("items").GetArrayLength());

        // Tamaños de página desmedidos o inválidos se normalizan, no se obedecen.
        using var huge = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups/history?page=1&pageSize=100000");
        Assert.True((await JsonOfAsync(huge)).GetProperty("items").GetArrayLength() <= 100);
        using var negative = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups/history?page=-4&pageSize=-1");
        Assert.Equal(HttpStatusCode.OK, negative.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Status_reports_health_and_the_age_alert_from_the_history()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);
        var now = DateTimeOffset.UtcNow;

        await ExecuteAsync(
            "INSERT INTO identity.backup_runs (started_at, finished_at, status, label, size_bytes, duration_ms) VALUES (@s, @f, 'success', 'programado', 4096, 100)",
            ("s", now.AddHours(-5).AddMinutes(-1)), ("f", now.AddHours(-5)));
        using var ok = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups");
        var okRoot = await JsonOfAsync(ok);
        Assert.Equal("ok", okRoot.GetProperty("health").GetString());
        Assert.Equal(4096, okRoot.GetProperty("lastSuccess").GetProperty("sizeBytes").GetInt64());
        Assert.Equal(48, okRoot.GetProperty("staleAfterHours").GetInt32());

        await ExecuteAsync("TRUNCATE identity.backup_runs");
        await ExecuteAsync(
            "INSERT INTO identity.backup_runs (started_at, finished_at, status, label, size_bytes, duration_ms) VALUES (@s, @f, 'success', 'programado', 4096, 100)",
            ("s", now.AddDays(-3).AddMinutes(-1)), ("f", now.AddDays(-3)));
        using var stale = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups");
        Assert.Equal("stale", (await JsonOfAsync(stale)).GetProperty("health").GetString());

        await ExecuteAsync(
            "INSERT INTO identity.backup_runs (started_at, finished_at, status, label, duration_ms, error_code) VALUES (@s, @f, 'failed', 'programado', 10, 'upload_failed')",
            ("s", now.AddMinutes(-31)), ("f", now.AddMinutes(-30)));
        using var failing = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups");
        var failingRoot = await JsonOfAsync(failing);
        Assert.Equal("stale", failingRoot.GetProperty("health").GetString()); // la antigüedad pesa más que el último intento
        Assert.Equal("upload_failed", failingRoot.GetProperty("lastRun").GetProperty("errorCode").GetString());
    }

    // ---------------------------------------------------------------- auditoría de lecturas y límites de uso

    [RequiresPostgresFact]
    public async Task Reads_are_audited_once_per_person_and_action_in_the_window()
    {
        using var host = NewHost(600, 600); // singleton de auditoría propio: la primera lectura de este host siempre se audita
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword, host);
        var backupsBefore = await AuditCountAsync("admin.backups.viewed");
        var storageBefore = await AuditCountAsync("admin.storage.viewed");

        for (var i = 0; i < 3; i++)
        {
            using var status = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups");
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            using var history = await SendAsync(owner, HttpMethod.Get, "/api/admin/backups/history");
            Assert.Equal(HttpStatusCode.OK, history.StatusCode);
            using var storage = await SendAsync(owner, HttpMethod.Get, "/api/admin/storage");
            Assert.Equal(HttpStatusCode.OK, storage.StatusCode);
        }

        Assert.Equal(backupsBefore + 1, await AuditCountAsync("admin.backups.viewed"));
        Assert.Equal(storageBefore + 1, await AuditCountAsync("admin.storage.viewed"));
        Assert.NotNull(await ScalarAsync<Guid?>("SELECT \"ActorUserId\" FROM identity.audit_logs WHERE \"Action\" = 'admin.storage.viewed' ORDER BY \"Id\" DESC LIMIT 1"));
    }

    [RequiresPostgresFact]
    public async Task Usage_limits_answer_429_per_person_for_reads_and_for_changes()
    {
        using var host = NewHost(2, 2);
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword, host);

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(owner, HttpMethod.Get, "/api/admin/storage"));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(owner, HttpMethod.Get, "/api/admin/backups"));
        using var limitedRead = await SendAsync(owner, HttpMethod.Get, "/api/admin/storage");
        await AssertProblemAsync(limitedRead, HttpStatusCode.TooManyRequests);
        Assert.NotNull(limitedRead.Headers.RetryAfter);

        var body = new { frequency = "daily", preferredHourUtc = 7, retentionDays = 30 };
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(owner, HttpMethod.Put, "/api/admin/backups/settings", body));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(owner, HttpMethod.Put, "/api/admin/backups/settings", body));
        using var limitedWrite = await SendAsync(owner, HttpMethod.Put, "/api/admin/backups/settings", body);
        await AssertProblemAsync(limitedWrite, HttpStatusCode.TooManyRequests);

        // El límite es por persona: otra cuenta con el permiso no comparte el contador (aquí, sin permiso → 403, no 429).
        using var admin = await SignedInAsync(AdminEmail, AdminPassword, host);
        using var denied = await SendAsync(admin, HttpMethod.Get, "/api/admin/storage");
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden);
    }

    [Fact]
    public void Rate_limit_configuration_can_only_tighten_or_loosen_within_bounds_and_never_disable()
    {
        Assert.Equal(30, Pastel.Modules.Identity.Security.IdentityOpsRateLimitOptions.Effective(0, 30));
        Assert.Equal(30, Pastel.Modules.Identity.Security.IdentityOpsRateLimitOptions.Effective(-5, 30));
        Assert.Equal(30, Pastel.Modules.Identity.Security.IdentityOpsRateLimitOptions.Effective(601, 30));
        Assert.Equal(1, Pastel.Modules.Identity.Security.IdentityOpsRateLimitOptions.Effective(1, 30));
        Assert.Equal(600, Pastel.Modules.Identity.Security.IdentityOpsRateLimitOptions.Effective(600, 30));
    }

    // ---------------------------------------------------------------- almacenamiento

    [RequiresPostgresFact]
    public async Task Storage_panel_reports_real_sizes_per_schema_without_secrets()
    {
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword);

        using var response = await SendAsync(owner, HttpMethod.Get, "/api/admin/storage");
        var body = await response.Content.ReadAsStringAsync();
        AssertNoSecrets(body);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        Assert.True(root.GetProperty("databaseBytes").GetInt64() > 0);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("databaseIssue").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("schemasIssue").ValueKind);
        Assert.Equal(536_870_912L, root.GetProperty("limit").GetProperty("bytes").GetInt64());
        Assert.True(root.GetProperty("limit").GetProperty("isDefault").GetBoolean());
        Assert.Equal(80, root.GetProperty("warningPercent").GetInt32());
        Assert.Equal(90, root.GetProperty("criticalPercent").GetInt32());
        Assert.Contains(root.GetProperty("level").GetString(), new[] { "normal", "warning", "critical" });
        Assert.True(root.GetProperty("usagePercent").GetDouble() >= 0);

        var schemas = root.GetProperty("schemas").EnumerateArray().ToArray();
        var names = schemas.Select(x => x.GetProperty("schema").GetString()).ToArray();
        Assert.Contains("identity", names);
        Assert.DoesNotContain(names, name => name!.StartsWith("pg_", StringComparison.Ordinal) || name == "information_schema");
        var identity = schemas.Single(x => x.GetProperty("schema").GetString() == "identity");
        Assert.Equal("app", identity.GetProperty("kind").GetString());
        Assert.True(identity.GetProperty("tableCount").GetInt32() >= 17);

        foreach (var schema in schemas)
        {
            var total = schema.GetProperty("totalBytes").GetInt64();
            Assert.Equal(
                total,
                schema.GetProperty("tableBytes").GetInt64() + schema.GetProperty("indexBytes").GetInt64() + schema.GetProperty("toastBytes").GetInt64());
            var top = schema.GetProperty("topTables").EnumerateArray().ToArray();
            Assert.True(top.Length <= 5);
            Assert.Equal(top.Select(x => x.GetProperty("totalBytes").GetInt64()).OrderByDescending(x => x), top.Select(x => x.GetProperty("totalBytes").GetInt64()));
            Assert.True(top.All(x => x.GetProperty("totalBytes").GetInt64() <= total));
        }

        // Los esquemas se ordenan del más grande al más pequeño.
        var totals = schemas.Select(x => x.GetProperty("totalBytes").GetInt64()).ToArray();
        Assert.Equal(totals.OrderByDescending(x => x), totals);

        // Sin instantáneas previas no hay tendencia: se dice con honestidad.
        Assert.Equal("insufficient", root.GetProperty("growth").GetProperty("trend").GetString());
    }

    [RequiresPostgresFact]
    public async Task Storage_readings_are_cached_so_the_panel_cannot_hammer_the_catalog()
    {
        using var host = NewHost(600, 600);
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword, host);

        using var first = await SendAsync(owner, HttpMethod.Get, "/api/admin/storage");
        var firstBytes = (await JsonOfAsync(first)).GetProperty("databaseBytes").GetInt64();

        // Crece la base de verdad (≈ 6 MB en un esquema ajeno a los módulos); la segunda lectura, dentro de la ventana, es la misma.
        await ExecuteAsync("CREATE TABLE IF NOT EXISTS public.qa_storage_cache_probe AS SELECT i, md5(i::text) AS h FROM generate_series(1, 150000) AS i");
        try
        {
            using var second = await SendAsync(owner, HttpMethod.Get, "/api/admin/storage");
            Assert.Equal(firstBytes, (await JsonOfAsync(second)).GetProperty("databaseBytes").GetInt64());

            // Otro host (otra caché) sí lo ve: la lectura es real, no un valor fijo.
            using var other = NewHost(600, 600);
            using var otherOwner = await SignedInAsync(OwnerEmail, OwnerPassword, other);
            using var fresh = await SendAsync(otherOwner, HttpMethod.Get, "/api/admin/storage");
            var freshRoot = await JsonOfAsync(fresh);
            Assert.True(freshRoot.GetProperty("databaseBytes").GetInt64() > firstBytes);
            Assert.Contains(
                freshRoot.GetProperty("schemas").EnumerateArray(),
                schema => schema.GetProperty("schema").GetString() == "public"
                    && schema.GetProperty("topTables").EnumerateArray().Any(t => t.GetProperty("name").GetString() == "qa_storage_cache_probe"));
        }
        finally
        {
            await ExecuteAsync("DROP TABLE IF EXISTS public.qa_storage_cache_probe");
        }
    }

    [RequiresPostgresFact]
    public async Task The_daily_snapshot_is_idempotent_and_feeds_growth_history()
    {
        _ = _host.Server;
        using (var scope = _host.Services.CreateScope())
        {
            var snapshotter = scope.ServiceProvider.GetRequiredService<StorageSnapshotter>();
            Assert.True(await snapshotter.TakeAsync(CancellationToken.None));
            Assert.False(await snapshotter.TakeAsync(CancellationToken.None)); // una por día UTC
        }

        Assert.Equal(1L, await ScalarAsync<long>("SELECT count(*) FROM identity.storage_snapshots"));
        Assert.True(await ScalarAsync<long>("SELECT database_bytes FROM identity.storage_snapshots LIMIT 1") > 0);
        var schemasJson = await ScalarAsync<string>("SELECT schemas::text FROM identity.storage_snapshots LIMIT 1");
        using (var snapshot = JsonDocument.Parse(schemasJson!))
        {
            Assert.Contains(snapshot.RootElement.EnumerateArray(), x => x.GetProperty("schema").GetString() == "identity");
        }

        // Con datos de varios días anteriores el panel estima la tendencia y la fecha de llenado.
        await ExecuteAsync("DELETE FROM identity.storage_snapshots");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var current = await ScalarAsync<long>("SELECT pg_database_size(current_database())");
        for (var back = 1; back <= 10; back++)
        {
            await ExecuteAsync(
                "INSERT INTO identity.storage_snapshots (id, taken_on, taken_at, database_bytes, schemas) VALUES (gen_random_uuid(), @d, now(), @b, '[]'::jsonb)",
                ("d", today.AddDays(-back)), ("b", Math.Max(1L, current - (back * 1_048_576L))));
        }

        using var host = NewHost(600, 600);
        using var owner = await SignedInAsync(OwnerEmail, OwnerPassword, host);
        using var response = await SendAsync(owner, HttpMethod.Get, "/api/admin/storage");
        var root = await JsonOfAsync(response);
        var growth = root.GetProperty("growth");
        Assert.Equal("growing", growth.GetProperty("trend").GetString());
        Assert.InRange(growth.GetProperty("bytesPerDay").GetInt64(), 900_000, 1_200_000);
        Assert.True(root.GetProperty("history").GetArrayLength() >= 10);
    }

    [RequiresPostgresFact]
    public async Task The_catalog_query_runs_read_only_and_degrades_honestly_when_privileges_are_missing()
    {
        await using var admin = await OpenAsync();
        var role = "qa_storage_limited";
        var password = $"Qa-{Guid.NewGuid():N}";
        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PASTEL_TEST_CONNECTION_STRING"));

        // Una lectura normal devuelve datos y no deja ninguna transacción abierta (todo se hizo en READ ONLY y se cerró).
        using (var scope = _host.Services.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<StorageCatalog>();
            var reading = await catalog.ReadAsync(CancellationToken.None);
            Assert.True(reading.DatabaseBytes > 0);
            Assert.Null(reading.DatabaseIssue);
            Assert.Null(reading.RelationsIssue);
            Assert.Contains(reading.Relations!, x => x is { Schema: "identity", Table: "audit_logs" });
        }

        // Restablece primero los permisos por si una ejecución anterior quedó a medias.
        await ExecuteOn(admin, "GRANT EXECUTE ON FUNCTION pg_catalog.pg_database_size(name) TO PUBLIC");
        await ExecuteOn(admin, "GRANT EXECUTE ON FUNCTION pg_catalog.pg_table_size(regclass) TO PUBLIC");
        await ExecuteOn(admin, $"DROP ROLE IF EXISTS {role}");
        await ExecuteOn(admin, $"CREATE ROLE {role} LOGIN PASSWORD '{password}'");
        try
        {
            // Rol sin permiso para calcular tamaños (como una cuenta restringida): el panel muestra lo que puede y lo dice.
            await ExecuteOn(admin, "REVOKE EXECUTE ON FUNCTION pg_catalog.pg_database_size(name) FROM PUBLIC");
            await ExecuteOn(admin, "REVOKE EXECUTE ON FUNCTION pg_catalog.pg_table_size(regclass) FROM PUBLIC");
            builder.Username = role;
            builder.Password = password;
            builder.Pooling = false;
            var options = new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql(builder.ConnectionString).Options;
            await using var limited = new IdentityDbContext(options);
            var degraded = await new StorageCatalog(limited, NullLogger<StorageCatalog>.Instance).ReadAsync(CancellationToken.None);

            Assert.Null(degraded.DatabaseBytes);
            Assert.Equal(StorageIssues.Permission, degraded.DatabaseIssue);
            Assert.Null(degraded.Relations);
            Assert.Equal(StorageIssues.Permission, degraded.RelationsIssue);
        }
        finally
        {
            await ExecuteOn(admin, "GRANT EXECUTE ON FUNCTION pg_catalog.pg_database_size(name) TO PUBLIC");
            await ExecuteOn(admin, "GRANT EXECUTE ON FUNCTION pg_catalog.pg_table_size(regclass) TO PUBLIC");
            await ExecuteOn(admin, $"DROP ROLE IF EXISTS {role}");
        }
    }

    private static async Task ExecuteOn(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
