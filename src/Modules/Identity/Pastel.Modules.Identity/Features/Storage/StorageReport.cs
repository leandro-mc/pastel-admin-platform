namespace Pastel.Modules.Identity.Features.Storage;

/// <summary>Crecimiento diario y proyección contra el límite, por regresión lineal sobre las instantáneas de los últimos días.</summary>
internal static class StorageProjection
{
    public const int WindowDays = 30;

    /// <summary>Días mínimos entre el primer y el último punto para estimar una tendencia.</summary>
    public const int MinSpanDays = 2;

    /// <summary>Más allá de este horizonte no se anuncia una fecha: «sin riesgo previsible».</summary>
    public const int MaxProjectionDays = 3650;

    /// <summary>Por debajo de esta pendiente (4 KiB al día) el tamaño se considera estable: PostgreSQL crece y libera por páginas.</summary>
    public const double StableBytesPerDay = 4096;

    public const string Growing = "growing";
    public const string Stable = "stable";
    public const string Shrinking = "shrinking";
    public const string Insufficient = "insufficient";

    public static StorageGrowth Estimate(IReadOnlyList<StorageHistoryRow> history, long? currentBytes, DateOnly today, long limitBytes)
    {
        var from = today.AddDays(-WindowDays);
        var points = history
            .Where(x => x.Bytes is not null && x.Date >= from && x.Date < today)
            .Select(x => (x.Date, Bytes: x.Bytes!.Value))
            .ToList();
        if (currentBytes is { } now)
        {
            points.Add((today, now));
        }

        points = points.GroupBy(x => x.Date).Select(g => g.Last()).OrderBy(x => x.Date).ToList();
        if (points.Count < 2 || points[^1].Date.DayNumber - points[0].Date.DayNumber < MinSpanDays)
        {
            return new StorageGrowth(Insufficient, WindowDays, null, null, null);
        }

        var x0 = points[0].Date.DayNumber;
        var xs = points.Select(p => (double)(p.Date.DayNumber - x0)).ToArray();
        var ys = points.Select(p => (double)p.Bytes).ToArray();
        var meanX = xs.Average();
        var meanY = ys.Average();
        var variance = xs.Sum(x => (x - meanX) * (x - meanX));
        var slope = xs.Zip(ys, (x, y) => (x - meanX) * (y - meanY)).Sum() / variance;
        var perDay = (long)Math.Round(slope);

        if (slope < -StableBytesPerDay)
        {
            return new StorageGrowth(Shrinking, WindowDays, perDay, null, null);
        }

        if (slope <= StableBytesPerDay)
        {
            return new StorageGrowth(Stable, WindowDays, perDay, null, null);
        }

        var current = currentBytes ?? points[^1].Bytes;
        var days = current >= limitBytes ? 0 : (int)Math.Min(MaxProjectionDays + 1, Math.Ceiling((limitBytes - current) / slope));
        return days > MaxProjectionDays
            ? new StorageGrowth(Growing, WindowDays, perDay, null, null)
            : new StorageGrowth(Growing, WindowDays, perDay, days, today.AddDays(days));
    }
}

/// <summary>Arma la respuesta del panel a partir de la lectura del catálogo, el límite y las instantáneas. Función pura (sin base ni reloj).</summary>
internal static class StorageReport
{
    public const int WarningPercent = 80;
    public const int CriticalPercent = 90;
    public const int TopTablesPerSchema = 5;

    public const string KindApp = "app";
    public const string KindPublic = "public";
    public const string KindOther = "other";

    public const string LevelNormal = "normal";
    public const string LevelWarning = "warning";
    public const string LevelCritical = "critical";
    public const string LevelUnknown = "unknown";

    /// <summary>Suma por esquema, en el formato que se guarda en la instantánea diaria.</summary>
    public static IReadOnlyList<StorageSchemaSnapshot> ToSnapshot(IReadOnlyList<StorageRelationRow> relations) =>
        relations
            .GroupBy(x => x.Schema, StringComparer.Ordinal)
            .Select(group =>
            {
                var tables = group.Where(x => x.Table is not null).ToArray();
                var tableBytes = tables.Sum(x => x.TableBytes);
                var indexBytes = tables.Sum(x => x.IndexBytes);
                var toastBytes = tables.Sum(x => x.ToastBytes);
                return new StorageSchemaSnapshot(
                    group.Key, tableBytes + indexBytes + toastBytes, tableBytes, indexBytes, toastBytes, tables.Sum(x => x.EstimatedRows));
            })
            .OrderBy(x => x.Schema, StringComparer.Ordinal)
            .ToArray();

    public static string LevelFor(double? usagePercent) => usagePercent switch
    {
        null => LevelUnknown,
        >= CriticalPercent => LevelCritical,
        >= WarningPercent => LevelWarning,
        _ => LevelNormal,
    };

    /// <param name="appNames">Código de esquema de cada módulo cargado → nombre para mostrar.</param>
    /// <param name="baseline">Esquemas de la instantánea más antigua de la ventana de crecimiento, si hay.</param>
    public static StorageResponse Build(
        StorageReading reading,
        IReadOnlyDictionary<string, string> appNames,
        long limitBytes,
        IReadOnlyList<StorageHistoryRow> history,
        IReadOnlyList<StorageSchemaSnapshot>? baseline,
        DateTimeOffset now)
    {
        var baselineBySchema = baseline?.ToDictionary(x => x.Schema, StringComparer.Ordinal);
        var schemas = (reading.Relations ?? [])
            .GroupBy(x => x.Schema, StringComparer.Ordinal)
            .Select(group => BuildSchema(group.Key, group.ToArray(), appNames, baselineBySchema))
            .OrderByDescending(x => x.TotalBytes).ThenBy(x => x.Schema, StringComparer.Ordinal)
            .ToArray();

        var schemasTotal = schemas.Sum(x => x.TotalBytes);
        var share = reading.DatabaseBytes is > 0 ? reading.DatabaseBytes : schemasTotal > 0 ? schemasTotal : null;
        schemas = schemas
            .Select(x => x with { SharePercent = share is { } total ? Math.Round(x.TotalBytes * 100d / total, 1) : null })
            .ToArray();

        var usage = reading.DatabaseBytes is { } database ? Math.Round(database * 100d / limitBytes, 1) : (double?)null;
        var other = reading.DatabaseBytes is { } size && reading.Relations is not null ? Math.Max(0, size - schemasTotal) : (long?)null;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        return new StorageResponse(
            now,
            new StorageLimitView(limitBytes, limitBytes == StorageOptions.DefaultLimitBytes),
            reading.DatabaseBytes,
            usage,
            LevelFor(usage),
            WarningPercent,
            CriticalPercent,
            reading.DatabaseIssue,
            reading.RelationsIssue,
            other,
            schemas,
            StorageProjection.Estimate(history, reading.DatabaseBytes, today, limitBytes),
            history.OrderBy(x => x.Date).ToArray());
    }

    private static StorageSchemaView BuildSchema(
        string schema,
        IReadOnlyList<StorageRelationRow> rows,
        IReadOnlyDictionary<string, string> appNames,
        IReadOnlyDictionary<string, StorageSchemaSnapshot>? baseline)
    {
        var tables = rows.Where(x => x.Table is not null).ToArray();
        var tableBytes = tables.Sum(x => x.TableBytes);
        var indexBytes = tables.Sum(x => x.IndexBytes);
        var toastBytes = tables.Sum(x => x.ToastBytes);
        var total = tableBytes + indexBytes + toastBytes;
        var isApp = appNames.TryGetValue(schema, out var appName);
        var kind = isApp ? KindApp : schema == "public" ? KindPublic : KindOther;
        var top = tables
            .OrderByDescending(x => x.TableBytes + x.IndexBytes + x.ToastBytes).ThenBy(x => x.Table, StringComparer.Ordinal)
            .Take(TopTablesPerSchema)
            .Select(x => new StorageTableView(x.Table!, x.TableBytes + x.IndexBytes + x.ToastBytes, x.EstimatedRows))
            .ToArray();
        long? growth = baseline is not null && baseline.TryGetValue(schema, out var before) ? total - before.TotalBytes : null;
        return new StorageSchemaView(
            schema, appName ?? schema, kind, total, tableBytes, indexBytes, toastBytes, tables.Sum(x => x.EstimatedRows), tables.Length,
            null, growth, top);
    }
}
