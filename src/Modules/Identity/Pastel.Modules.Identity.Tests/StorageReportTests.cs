using Pastel.Modules.Identity.Features.Storage;
using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;
using Xunit;

namespace Pastel.Modules.Identity.Tests;

/// <summary>Cálculo del panel de almacenamiento (porcentajes, alertas, desglose y proyección) sobre datos ya leídos: sin base de datos.</summary>
public sealed class StorageReportTests
{
    private const long MiB = 1024L * 1024;
    private const long Limit = 512 * MiB;
    private static readonly DateOnly Today = new(2026, 12, 15);

    private static IReadOnlyList<StorageHistoryRow> Linear(int days, long startBytes, long perDay) =>
        Enumerable.Range(1, days)
            .Select(back => new StorageHistoryRow(Today.AddDays(-back), startBytes - (back * perDay)))
            .Reverse()
            .ToArray();

    [Theory]
    [InlineData(null, "unknown")]
    [InlineData(0d, "normal")]
    [InlineData(79.9d, "normal")]
    [InlineData(80d, "warning")]
    [InlineData(89.9d, "warning")]
    [InlineData(90d, "critical")]
    [InlineData(100d, "critical")]
    [InlineData(135.5d, "critical")]
    public void AlertLevelsStartAtEightyAndNinetyPercent(double? usage, string expected)
    {
        Assert.Equal(expected, StorageReport.LevelFor(usage));
    }

    [Fact]
    public void GrowingTrendProjectsTheDateTheLimitIsReached()
    {
        // 10 MiB al día durante 10 días hasta 200 MiB: faltan 312 MiB → 32 días.
        var history = Linear(10, 200 * MiB, 10 * MiB);

        var growth = StorageProjection.Estimate(history, 200 * MiB, Today, Limit);

        Assert.Equal(StorageProjection.Growing, growth.Trend);
        Assert.Equal(10 * MiB, growth.BytesPerDay);
        Assert.Equal(32, growth.DaysToLimit);
        Assert.Equal(Today.AddDays(32), growth.ProjectedFullOn);
    }

    [Fact]
    public void SizeAtOrOverTheLimitProjectsToday()
    {
        var history = Linear(5, 520 * MiB, MiB);

        var growth = StorageProjection.Estimate(history, 520 * MiB, Today, Limit);

        Assert.Equal(StorageProjection.Growing, growth.Trend);
        Assert.Equal(0, growth.DaysToLimit);
        Assert.Equal(Today, growth.ProjectedFullOn);
    }

    [Fact]
    public void TinyGrowthBeyondTheHorizonAnnouncesNoDate()
    {
        // ~5 KB al día: más de 3 650 días para llenar: «sin riesgo previsible».
        var history = Linear(10, 100 * MiB, 5000);

        var growth = StorageProjection.Estimate(history, 100 * MiB, Today, Limit);

        Assert.Equal(StorageProjection.Growing, growth.Trend);
        Assert.Null(growth.DaysToLimit);
        Assert.Null(growth.ProjectedFullOn);
    }

    [Fact]
    public void ConstantSizeIsStable()
    {
        var history = Linear(10, 100 * MiB, 0);

        var growth = StorageProjection.Estimate(history, 100 * MiB, Today, Limit);

        Assert.Equal(StorageProjection.Stable, growth.Trend);
        Assert.Equal(0, growth.BytesPerDay);
        Assert.Null(growth.ProjectedFullOn);
    }

    [Fact]
    public void ShrinkingSizeIsReportedWithoutProjection()
    {
        var history = Linear(10, 300 * MiB, -MiB);

        var growth = StorageProjection.Estimate(history, 300 * MiB, Today, Limit);

        Assert.Equal(StorageProjection.Shrinking, growth.Trend);
        Assert.True(growth.BytesPerDay < 0);
        Assert.Null(growth.DaysToLimit);
    }

    [Fact]
    public void FewerThanTwoDaysOfDataIsInsufficient()
    {
        Assert.Equal(
            StorageProjection.Insufficient,
            StorageProjection.Estimate([], 100 * MiB, Today, Limit).Trend);

        // Un punto de ayer y la lectura de hoy: solo 1 día de separación.
        Assert.Equal(
            StorageProjection.Insufficient,
            StorageProjection.Estimate([new StorageHistoryRow(Today.AddDays(-1), 90 * MiB)], 100 * MiB, Today, Limit).Trend);

        // Sin lectura actual y un solo punto.
        Assert.Equal(
            StorageProjection.Insufficient,
            StorageProjection.Estimate([new StorageHistoryRow(Today.AddDays(-5), 90 * MiB)], null, Today, Limit).Trend);
    }

    [Fact]
    public void PointsOutsideTheWindowOrWithoutSizeAreIgnored()
    {
        var history = Linear(10, 100 * MiB, 0)
            .Concat([new StorageHistoryRow(Today.AddDays(-40), 0), new StorageHistoryRow(Today.AddDays(-3), null)])
            .ToArray();

        var growth = StorageProjection.Estimate(history, 100 * MiB, Today, Limit);

        Assert.Equal(StorageProjection.Stable, growth.Trend);
    }

    [Fact]
    public void ToSnapshotSumsEachSchemaAndSkipsEmptyOnes()
    {
        var relations = new[]
        {
            new StorageRelationRow("identity", "users", 10, 100, 50, 10),
            new StorageRelationRow("identity", "roles", 5, 200, 0, 0),
            new StorageRelationRow("brisa", null, 0, 0, 0, 0),
        };

        var snapshot = StorageReport.ToSnapshot(relations);

        Assert.Equal(["brisa", "identity"], snapshot.Select(x => x.Schema));
        Assert.Equal(new StorageSchemaSnapshot("brisa", 0, 0, 0, 0, 0), snapshot[0]);
        Assert.Equal(new StorageSchemaSnapshot("identity", 360, 300, 50, 10, 15), snapshot[1]);
    }

    [Fact]
    public void BuildProducesUsageBreakdownAndTopTables()
    {
        var relations = new List<StorageRelationRow>
        {
            new("identity", "users", 100, 40 * MiB, 20 * MiB, 10 * MiB),
            new("identity", "audit_events", 5000, 100 * MiB, 30 * MiB, 0),
            new("brisa", "tasks", 300, 20 * MiB, 5 * MiB, 0),
            new("legacy", "old", 1, MiB, 0, 0),
            new("public", "migrations", 3, MiB, 0, 0),
            new("agora", null, 0, 0, 0, 0),
        };
        for (var i = 0; i < 7; i++)
        {
            relations.Add(new StorageRelationRow("balance", $"t{i}", 1, (i + 1) * MiB, 0, 0));
        }

        var reading = new StorageReading(300 * MiB, null, relations, null);
        var appNames = new Dictionary<string, string> { ["identity"] = "Workspace", ["brisa"] = "Brisa", ["agora"] = "Ágora", ["balance"] = "Balance" };
        var baseline = new[] { new StorageSchemaSnapshot("identity", 150 * MiB, 0, 0, 0, 0) };
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        var report = StorageReport.Build(reading, appNames, Limit, [], baseline, now);

        Assert.Equal(300 * MiB, report.DatabaseBytes);
        Assert.Equal(58.6, report.UsagePercent);
        Assert.Equal(StorageReport.LevelNormal, report.Level);
        Assert.Equal(80, report.WarningPercent);
        Assert.Equal(90, report.CriticalPercent);
        Assert.True(report.Limit.IsDefault);
        Assert.Null(report.DatabaseIssue);
        Assert.Null(report.SchemasIssue);

        // Orden: el más grande primero; el resto, alfabético a igual tamaño.
        Assert.Equal("identity", report.Schemas[0].Schema);
        var identity = report.Schemas[0];
        Assert.Equal("Workspace", identity.Name);
        Assert.Equal(StorageReport.KindApp, identity.Kind);
        Assert.Equal(200 * MiB, identity.TotalBytes);
        Assert.Equal(140 * MiB, identity.TableBytes);
        Assert.Equal(50 * MiB, identity.IndexBytes);
        Assert.Equal(10 * MiB, identity.ToastBytes);
        Assert.Equal(2, identity.TableCount);
        Assert.Equal(5100, identity.EstimatedRows);
        Assert.Equal(50 * MiB, identity.GrowthBytes);
        Assert.Equal(["audit_events", "users"], identity.TopTables.Select(x => x.Name));
        Assert.Equal(130 * MiB, identity.TopTables[0].TotalBytes);
        Assert.Equal(66.7, identity.SharePercent);

        var balance = report.Schemas.Single(x => x.Schema == "balance");
        Assert.Equal(StorageReport.TopTablesPerSchema, balance.TopTables.Count);
        Assert.Equal("t6", balance.TopTables[0].Name);
        Assert.Equal(7, balance.TableCount);

        Assert.Equal(StorageReport.KindPublic, report.Schemas.Single(x => x.Schema == "public").Kind);
        Assert.Equal(StorageReport.KindOther, report.Schemas.Single(x => x.Schema == "legacy").Kind);
        var empty = report.Schemas.Single(x => x.Schema == "agora");
        Assert.Equal(0, empty.TotalBytes);
        Assert.Equal(0, empty.TableCount);
        Assert.Null(empty.GrowthBytes);

        // El resto (catálogo del sistema, etc.) es lo que no pertenece a ningún esquema listado.
        var listed = report.Schemas.Sum(x => x.TotalBytes);
        Assert.Equal(300 * MiB - listed, report.OtherBytes);
    }

    [Theory]
    [InlineData(409, 79.9, "normal")]
    [InlineData(410, 80.1, "warning")]
    [InlineData(460, 89.8, "warning")]
    [InlineData(461, 90.0, "critical")]
    [InlineData(300, 58.6, "normal")]
    public void BuildAssignsTheAlertLevelFromTheDatabaseSize(long mib, double expectedUsage, string expectedLevel)
    {
        var reading = new StorageReading(mib * MiB, null, [], null);

        var report = StorageReport.Build(reading, new Dictionary<string, string>(), Limit, [], null, DateTimeOffset.UtcNow);

        // 409 MiB / 512 MiB = 79,88 % → se muestra 79,9 y sigue en «normal»; el nivel se calcula sobre el valor mostrado.
        Assert.Equal(expectedLevel, report.Level);
        Assert.InRange(report.UsagePercent!.Value, expectedUsage - 0.2, expectedUsage + 0.2);
    }

    [Fact]
    public void BuildDegradesHonestlyWhenThePrivilegesAreMissing()
    {
        var reading = new StorageReading(null, StorageIssues.Permission, null, StorageIssues.Unavailable);

        var report = StorageReport.Build(reading, new Dictionary<string, string>(), Limit, [], null, DateTimeOffset.UtcNow);

        Assert.Null(report.DatabaseBytes);
        Assert.Null(report.UsagePercent);
        Assert.Equal(StorageReport.LevelUnknown, report.Level);
        Assert.Equal(StorageIssues.Permission, report.DatabaseIssue);
        Assert.Equal(StorageIssues.Unavailable, report.SchemasIssue);
        Assert.Empty(report.Schemas);
        Assert.Null(report.OtherBytes);
        Assert.Equal(StorageProjection.Insufficient, report.Growth.Trend);
    }

    [Fact]
    public void BuildWithoutDatabaseSizeStillSharesTheSchemasTotal()
    {
        var reading = new StorageReading(
            null, StorageIssues.Permission, [new StorageRelationRow("identity", "users", 1, 100, 0, 0)], null);

        var report = StorageReport.Build(reading, new Dictionary<string, string>(), Limit, [], null, DateTimeOffset.UtcNow);

        Assert.Equal(100d, report.Schemas[0].SharePercent);
        Assert.Null(report.UsagePercent);
        Assert.Null(report.OtherBytes);
    }

    [Fact]
    public void ACustomLimitIsNotMarkedAsTheDefault()
    {
        var reading = new StorageReading(MiB, null, [], null);

        var report = StorageReport.Build(reading, new Dictionary<string, string>(), 1024 * MiB, [], null, DateTimeOffset.UtcNow);

        Assert.False(report.Limit.IsDefault);
        Assert.Equal(1024 * MiB, report.Limit.Bytes);
    }

    private sealed class FakeClock(DateTimeOffset start) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = start;
    }

    [Fact]
    public void ReadAuditIsThrottledPerPersonAndActionWithinFiveMinutes()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        var throttle = new ReadAuditThrottle(clock);
        var ana = Guid.NewGuid();
        var luis = Guid.NewGuid();

        Assert.True(throttle.ShouldAudit(ana, "admin.storage.viewed"));
        Assert.False(throttle.ShouldAudit(ana, "admin.storage.viewed"));
        Assert.True(throttle.ShouldAudit(luis, "admin.storage.viewed"));
        Assert.True(throttle.ShouldAudit(ana, "admin.backups.viewed"));

        clock.UtcNow = clock.UtcNow.AddMinutes(4).AddSeconds(59);
        Assert.False(throttle.ShouldAudit(ana, "admin.storage.viewed"));

        clock.UtcNow = clock.UtcNow.AddSeconds(2);
        Assert.True(throttle.ShouldAudit(ana, "admin.storage.viewed"));
        Assert.False(throttle.ShouldAudit(ana, "admin.storage.viewed"));
    }

    [Fact]
    public void OperationsPermissionsAreOwnerOnlyAndBelongToThePlatformGroup()
    {
        Assert.All(OperationsPermissions.OwnerOnly, code => Assert.StartsWith("platform.", code));
        Assert.All(OperationsPermissions.OwnerOnly, code => Assert.True(OperationsPermissions.IsOwnerOnly(code)));
        Assert.Contains(OperationsPermissions.BackupsRead, OperationsPermissions.OwnerOnly);
        Assert.Contains(OperationsPermissions.BackupsManage, OperationsPermissions.OwnerOnly);
        Assert.Contains(OperationsPermissions.StorageRead, OperationsPermissions.OwnerOnly);
        Assert.False(OperationsPermissions.IsOwnerOnly("settings.users.read"));
        Assert.False(OperationsPermissions.IsOwnerOnly("platform.unknown"));
    }
}
