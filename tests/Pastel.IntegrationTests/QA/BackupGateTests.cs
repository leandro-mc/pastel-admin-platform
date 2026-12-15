using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Npgsql;
using Pastel.Modules.Identity.Features.Backups;
using Pastel.Modules.Identity.Tests;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// La compuerta del respaldo vive en dos lugares que deben decir lo mismo: <c>scripts/backup-gate.sql</c> (lo que ejecuta el flujo
/// <c>Backup</c> contra la base de producción) y <see cref="BackupSchedule"/> (lo que muestra la pantalla Respaldos). Estas pruebas
/// ejecutan el SQL real contra PostgreSQL con la tabla de casos compartida, comprueban el acoplamiento con el esquema de Identity
/// y verifican el flujo (<c>backup.yml</c>) y los scripts sin ejecutar ninguno de ellos contra una base real.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed class BackupGateTests : IClassFixture<IdentityApiFactory>
{
    private readonly IdentityApiFactory _factory;

    public BackupGateTests(IdentityApiFactory factory) => _factory = factory;

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pastel.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio (Pastel.slnx).");
    }

    private static string RepoFile(params string[] parts) => Path.Combine([RepoRoot(), .. parts]);

    private async Task<NpgsqlConnection> OpenAsync()
    {
        _ = _factory.Server; // arranca el host: aplica las migraciones de Identity en la base de pruebas
        var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("PASTEL_TEST_CONNECTION_STRING"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T?> ScalarAsync<T>(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }

    private static Task ResetAsync(NpgsqlConnection connection) =>
        ExecuteAsync(connection, "TRUNCATE identity.backup_runs; DELETE FROM identity.backup_settings;");

    private sealed record GateRow(bool Due, string Reason, string Label, int RetentionDays, string Frequency);

    /// <summary>Ejecuta el SQL de la compuerta tal como está en el repositorio, con el reloj de la sesión fijado y en solo lectura.</summary>
    private static async Task<GateRow> RunGateAsync(NpgsqlConnection connection, DateTimeOffset now)
    {
        await ExecuteAsync(
            connection,
            "SELECT set_config('pastel.gate_now', @now, false); SET default_transaction_read_only = on;",
            ("now", now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
        try
        {
            await using var command = new NpgsqlCommand(File.ReadAllText(RepoFile("scripts", "backup-gate.sql")), connection);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "La compuerta no devolvió ninguna fila.");
            var row = new GateRow(reader.GetString(0) == "t", reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetString(4));
            Assert.False(await reader.ReadAsync(), "La compuerta devolvió más de una fila.");
            return row;
        }
        finally
        {
            await ExecuteAsync(connection, "SET default_transaction_read_only = off; SELECT set_config('pastel.gate_now', '', false);");
        }
    }

    private static async Task SeedAsync(NpgsqlConnection connection, BackupGateCases.Case testCase)
    {
        await ResetAsync(connection);

        // Una configuración ausente (nula) no se puede guardar (las columnas son NOT NULL): equivale a no tener fila, que la
        // compuerta trata con los mismos valores por defecto.
        if (testCase.Frequency is not null && testCase.Hour is not null)
        {
            await ExecuteAsync(
                connection,
                """
                INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at, updated_at)
                VALUES (1, @frequency, @hour, 30, @requested, now())
                """,
                ("frequency", testCase.Frequency),
                ("hour", (short)testCase.Hour.Value),
                ("requested", testCase.Requested is null ? null : DateTimeOffset.Parse(testCase.Requested, null, DateTimeStyles.AssumeUniversal)));
        }
        else if (testCase.Requested is not null)
        {
            await ExecuteAsync(
                connection,
                """
                INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at, updated_at)
                VALUES (1, 'daily', 7, 30, @requested, now())
                """,
                ("requested", DateTimeOffset.Parse(testCase.Requested, null, DateTimeStyles.AssumeUniversal)));
        }

        foreach (var (status, at) in new[] { ("success", testCase.LastSuccess), ("failed", testCase.LastFailure) })
        {
            if (at is null)
            {
                continue;
            }

            var finished = DateTimeOffset.Parse(at, null, DateTimeStyles.AssumeUniversal);
            await ExecuteAsync(
                connection,
                """
                INSERT INTO identity.backup_runs (started_at, finished_at, status, label, size_bytes, duration_ms, error_code)
                VALUES (@started, @finished, @status, 'programado', 1000, 1000, @error)
                """,
                ("started", finished.AddMinutes(-1)),
                ("finished", finished),
                ("status", status),
                ("error", status == "failed" ? "dump_failed" : null));
        }
    }

    [RequiresPostgresFact]
    public async Task The_gate_sql_gives_the_same_decision_as_the_pure_function_on_every_case()
    {
        await using var connection = await OpenAsync();
        var mismatches = new List<string>();
        try
        {
            foreach (var testCase in BackupGateCases.All)
            {
                await SeedAsync(connection, testCase);
                var sql = await RunGateAsync(connection, testCase.NowAt);
                var pure = BackupSchedule.Decide(testCase.ToInput());
                if (sql.Due != testCase.Due || sql.Reason != testCase.Reason || sql.Label != testCase.Label)
                {
                    mismatches.Add($"SQL ≠ tabla en «{testCase.Name}»: toca={sql.Due} motivo={sql.Reason} etiqueta={sql.Label}");
                }

                if (pure.Due != sql.Due || pure.Reason != sql.Reason || pure.Label != sql.Label)
                {
                    mismatches.Add($"SQL ≠ función pura en «{testCase.Name}»: sql=({sql.Due},{sql.Reason},{sql.Label}) pura=({pure.Due},{pure.Reason},{pure.Label})");
                }
            }
        }
        finally
        {
            await ResetAsync(connection);
        }

        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
    }

    [RequiresPostgresFact]
    public async Task A_missing_settings_row_behaves_as_daily_at_0700_utc_with_30_days()
    {
        await using var connection = await OpenAsync();
        try
        {
            await ResetAsync(connection);
            var due = await RunGateAsync(connection, new DateTimeOffset(2026, 12, 15, 7, 17, 0, TimeSpan.Zero));
            Assert.Equal(new GateRow(true, "slot", "programado", 30, "daily"), due);

            await ExecuteAsync(
                connection,
                "INSERT INTO identity.backup_runs (started_at, finished_at, status, label, duration_ms) VALUES (@s, @f, 'success', 'programado', 5)",
                ("s", new DateTimeOffset(2026, 12, 15, 7, 4, 0, TimeSpan.Zero)),
                ("f", new DateTimeOffset(2026, 12, 15, 7, 5, 0, TimeSpan.Zero)));
            var covered = await RunGateAsync(connection, new DateTimeOffset(2026, 12, 15, 9, 17, 0, TimeSpan.Zero));
            Assert.Equal(new GateRow(false, "none", string.Empty, 30, "daily"), covered);
        }
        finally
        {
            await ResetAsync(connection);
        }
    }

    [RequiresPostgresFact]
    public async Task Invalid_stored_values_fall_back_to_the_safe_defaults_and_valid_retention_is_returned()
    {
        await using var connection = await OpenAsync();
        try
        {
            await ResetAsync(connection);
            var now = new DateTimeOffset(2026, 12, 15, 7, 17, 0, TimeSpan.Zero);

            // Frecuencia desconocida, hora fuera de rango y retención por debajo del mínimo: diaria, 07:00 UTC, 30 días.
            await ExecuteAsync(
                connection,
                "INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, updated_at) VALUES (1, 'hourly', 99, 3, now())");
            Assert.Equal(new GateRow(true, "slot", "programado", 30, "daily"), await RunGateAsync(connection, now));

            // Retención por encima del máximo: también 30.
            await ExecuteAsync(connection, "UPDATE identity.backup_settings SET retention_days = 4000 WHERE id = 1");
            Assert.Equal(30, (await RunGateAsync(connection, now)).RetentionDays);

            // Una configuración válida se respeta, incluida la retención.
            await ExecuteAsync(connection, "UPDATE identity.backup_settings SET frequency = 'weekly', preferred_hour_utc = 7, retention_days = 90 WHERE id = 1");
            var weekly = await RunGateAsync(connection, now);
            Assert.Equal(90, weekly.RetentionDays);
            Assert.Equal("weekly", weekly.Frequency);

            // Con los respaldos programados desactivados no toca, pero la retención sigue siendo la configurada.
            await ExecuteAsync(connection, "UPDATE identity.backup_settings SET frequency = 'disabled' WHERE id = 1");
            Assert.Equal(new GateRow(false, "disabled", string.Empty, 90, "disabled"), await RunGateAsync(connection, now));
        }
        finally
        {
            await ResetAsync(connection);
        }
    }

    [Fact]
    public void The_gate_sql_is_a_single_fixed_read_only_statement()
    {
        var sql = File.ReadAllText(RepoFile("scripts", "backup-gate.sql"));
        var code = string.Join('\n', sql.Split('\n').Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));

        Assert.DoesNotMatch(new Regex(@"\b(insert|update|delete|drop|alter|create|truncate|grant|revoke|copy|call|do)\b", RegexOptions.IgnoreCase), code);
        Assert.DoesNotContain("\\", code); // sin metacomandos de psql
        Assert.DoesNotContain(":'", code); // sin variables de psql: nada se interpola
        Assert.Equal(1, code.Count(c => c == ';'));
        Assert.EndsWith(";", code.TrimEnd());
    }

    [RequiresPostgresFact]
    public async Task Script_columns_exist_in_the_identity_schema_the_scripts_are_coupled_to()
    {
        await using var connection = await OpenAsync();
        var columns = new Dictionary<string, string[]>
        {
            ["backup_settings"] = ["id", "frequency", "preferred_hour_utc", "retention_days", "run_requested_at", "run_requested_by"],
            ["backup_runs"] = ["id", "started_at", "finished_at", "status", "label", "size_bytes", "duration_ms", "error_code"],
        };

        foreach (var (table, expected) in columns)
        {
            await using var command = new NpgsqlCommand(
                "SELECT column_name FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = @t", connection);
            command.Parameters.AddWithValue("t", table);
            var actual = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    actual.Add(reader.GetString(0));
                }
            }

            Assert.All(expected, column => Assert.Contains(column, actual));
        }
    }

    [RequiresPostgresFact]
    public async Task Recording_a_run_inserts_it_and_clears_only_requests_made_before_it_started()
    {
        if (!PsqlAvailable())
        {
            return; // sin psql en esta máquina: la prueba equivalente corre en CI y en los runners de GitHub, que lo traen
        }

        await using var connection = await OpenAsync();
        try
        {
            var started = DateTimeOffset.UtcNow.AddMinutes(-10);

            // 1) Solicitud anterior al inicio: el respaldo exitoso la atiende.
            await ResetAsync(connection);
            await ExecuteAsync(
                connection,
                "INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at, updated_at) VALUES (1, 'daily', 7, 30, @r, now())",
                ("r", started.AddMinutes(-1)));
            RunRecord(started, "success", "solicitado", "123456", "4200", string.Empty);
            Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM identity.backup_runs WHERE status = 'success' AND label = 'solicitado' AND size_bytes = 123456 AND duration_ms = 4200 AND error_code IS NULL"));
            Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM identity.backup_settings WHERE id = 1 AND run_requested_at IS NULL AND run_requested_by IS NULL"));

            // 2) Solicitud posterior al inicio: queda pendiente para el siguiente ciclo.
            await ResetAsync(connection);
            await ExecuteAsync(
                connection,
                "INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at, updated_at) VALUES (1, 'daily', 7, 30, @r, now())",
                ("r", started.AddMinutes(1)));
            RunRecord(started, "success", "programado", "999", "10", string.Empty);
            Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM identity.backup_settings WHERE id = 1 AND run_requested_at IS NOT NULL"));

            // 3) Un fallo se registra con su etapa, sin tamaño, y también cierra la solicitud (no hay reintentos en bucle).
            await ResetAsync(connection);
            await ExecuteAsync(
                connection,
                "INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at, updated_at) VALUES (1, 'daily', 7, 30, @r, now())",
                ("r", started.AddMinutes(-1)));
            RunRecord(started, "failed", "solicitado", string.Empty, "77", "dump_failed");
            Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM identity.backup_runs WHERE status = 'failed' AND error_code = 'dump_failed' AND size_bytes IS NULL"));
            Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM identity.backup_settings WHERE id = 1 AND run_requested_at IS NULL AND run_requested_by IS NULL"));
        }
        finally
        {
            await ResetAsync(connection);
        }
    }

    private static bool PsqlAvailable()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("psql", "--version") { RedirectStandardOutput = true, UseShellExecute = false });
            process?.WaitForExit(10_000);
            return process is { ExitCode: 0 };
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static void RunRecord(DateTimeOffset started, string status, string label, string sizeBytes, string durationMs, string errorCode)
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("PASTEL_TEST_CONNECTION_STRING"));
        var info = new ProcessStartInfo("psql")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.Environment["PGHOST"] = connection.Host;
        info.Environment["PGPORT"] = connection.Port.ToString(CultureInfo.InvariantCulture);
        info.Environment["PGDATABASE"] = connection.Database;
        info.Environment["PGUSER"] = connection.Username;
        info.Environment["PGPASSWORD"] = connection.Password;
        foreach (var argument in new[]
        {
            "-X", "-q", "-v", "ON_ERROR_STOP=1", "--single-transaction",
            "-v", $"started_at={started.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'}",
            "-v", $"status={status}",
            "-v", $"label={label}",
            "-v", $"size_bytes={sizeBytes}",
            "-v", $"duration_ms={durationMs}",
            "-v", $"error_code={errorCode}",
            "-f", RepoFile("scripts", "backup-record.sql"),
        })
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit(30_000);
        Assert.True(process.ExitCode == 0, $"psql terminó con {process.ExitCode}: {error}");
    }

    // ---------------------------------------------------------------- flujo y scripts (sin base de datos)

    private static string[] WorkflowLines() => File.ReadAllLines(RepoFile(".github", "workflows", "backup.yml"));

    [Fact]
    public void The_workflow_runs_only_on_a_fixed_five_hour_schedule_or_by_hand()
    {
        var text = string.Join('\n', WorkflowLines());

        Assert.Contains($"cron: \"{BackupSchedule.GateMinuteUtc} */5 * * *\"", text);
        Assert.Equal([0, 5, 10, 15, 20], BackupSchedule.GateHoursUtc);
        var triggers = Regex.Matches(text, @"^  (\w+):", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        Assert.Contains("schedule", triggers);
        Assert.Contains("workflow_dispatch", triggers);
        Assert.DoesNotMatch(new Regex(@"^\s*(push|pull_request|pull_request_target|workflow_run|release|issues)\s*:", RegexOptions.Multiline), text);
        Assert.Single(Regex.Matches(text, @"^\s*- cron:", RegexOptions.Multiline));
    }

    [Fact]
    public void The_workflow_cannot_overlap_runs_and_has_the_least_privilege()
    {
        var text = string.Join('\n', WorkflowLines());

        Assert.Matches(new Regex(@"concurrency:\s*\n\s+group: backup\s*\n\s+cancel-in-progress: false"), text);
        Assert.Matches(new Regex(@"permissions:\s*\n\s+contents: read\s*\n"), text);
        Assert.DoesNotMatch(new Regex(@":\s*write\b"), text);
        Assert.Matches(new Regex(@"timeout-minutes: \d+"), text);
    }

    [Fact]
    public void The_workflow_never_interpolates_expressions_into_shell_commands()
    {
        var lines = WorkflowLines();

        // Todo `run:` ejecuta un script del repositorio; ningún valor de contexto ni de la base entra en el comando.
        foreach (var line in lines.Where(l => l.TrimStart().StartsWith("run:", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("${{", line);
            Assert.Matches(new Regex(@"run: \./scripts/[a-z-]+\.sh( ""\$[A-Z_]+"")?$"), line);
        }

        // Instalar y respaldar solo cuando la compuerta lo decide.
        var text = string.Join('\n', lines);
        Assert.Equal(2, Regex.Matches(text, @"if: steps\.gate\.outputs\.due == 'true'").Count);
        Assert.Contains("BACKUP_LABEL: ${{ steps.gate.outputs.label }}", text);
    }

    [Fact]
    public void Scripts_never_print_connection_strings_or_the_backup_repository()
    {
        foreach (var script in new[] { "backup-db.sh", "backup-gate.sh", "backup-lib.sh" })
        {
            var lines = File.ReadAllLines(RepoFile("scripts", script));
            foreach (var line in lines.Where(l => Regex.IsMatch(l, @"\b(echo|printf)\b")))
            {
                Assert.DoesNotMatch(new Regex(@"\$\{?(DATABASE_URL|BACKUP_REPO|GH_TOKEN|BACKUP_AGE_RECIPIENT)\b"), line);
            }

            Assert.DoesNotContain("set -x", string.Join('\n', lines));
        }
    }

    [Fact]
    public void Scripts_are_executable_and_the_gate_hides_the_database_driver_output()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (var script in new[] { "backup-gate.sh", "backup-db.sh" })
            {
                Assert.True(
                    File.GetUnixFileMode(RepoFile("scripts", script)).HasFlag(UnixFileMode.UserExecute),
                    $"scripts/{script} debe ser ejecutable.");
            }
        }

        // Un registro de Actions de un repositorio público no debe llevar el servidor de la base: la consulta oculta stderr.
        var gate = File.ReadAllText(RepoFile("scripts", "backup-gate.sh"));
        Assert.Contains("2>/dev/null", gate);
        Assert.Contains("default_transaction_read_only=on", gate);
    }
}
