namespace Pastel.Modules.Identity.Domain;

/// <summary>
/// Configuración del respaldo (una sola fila, <c>id = 1</c>). La escribe la API; la lee la compuerta de <c>scripts/backup-gate.sql</c>,
/// que también limpia <see cref="RunRequestedAt"/> al registrar un respaldo (acoplamiento: <c>docs/OPERATIONS.md</c> §8 y el MODULE.md de Identity).
/// Sin fila, o con valores fuera de rango, la compuerta usa los valores por defecto: diario, 07:00 UTC y 30 días.
/// </summary>
internal sealed class BackupSettings
{
    public const short SingletonId = 1;

    public short Id { get; set; } = SingletonId;

    /// <summary>Valor de <c>BackupFrequencies</c>: <c>disabled</c>, <c>every_6h</c>, <c>every_12h</c>, <c>daily</c> o <c>weekly</c>.</summary>
    public string Frequency { get; set; } = "daily";

    /// <summary>Hora (0–23, UTC) en que empieza cada ciclo; en semanal, la del domingo.</summary>
    public short PreferredHourUtc { get; set; } = 7;

    /// <summary>Días que se conservan todos los respaldos; de lo anterior queda el último de cada mes.</summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>Solicitud de «respaldar ahora» pendiente: la atiende el siguiente ciclo y la limpia el script al registrar el resultado.</summary>
    public DateTimeOffset? RunRequestedAt { get; set; }

    public Guid? RunRequestedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedBy { get; set; }

    /// <summary>Token de concurrencia (<c>xmin</c> de PostgreSQL).</summary>
    public uint Version { get; set; }
}

/// <summary>
/// Resultado de un respaldo. Lo inserta <c>scripts/backup-db.sh</c> con SQL fijo (<c>scripts/backup-record.sql</c>); la API solo lo lee.
/// Nunca guarda cadenas de conexión, rutas del repositorio de respaldos ni mensajes libres: solo valores de listas cerradas y números.
/// </summary>
internal sealed class BackupRun
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }

    /// <summary><c>success</c> o <c>failed</c>.</summary>
    public required string Status { get; set; }

    /// <summary>Etiqueta del respaldo: <c>programado</c>, <c>solicitado</c>, <c>manual</c> o <c>pre-deploy</c>.</summary>
    public required string Label { get; set; }

    public long? SizeBytes { get; set; }
    public int DurationMs { get; set; }

    /// <summary>Etapa que falló (<c>connect_failed</c>, <c>dump_failed</c>, <c>too_small</c>, <c>upload_failed</c>); nulo si salió bien.</summary>
    public string? ErrorCode { get; set; }
}

/// <summary>Instantánea diaria del tamaño de la base y de cada esquema, para mostrar crecimiento y proyección.</summary>
internal sealed class StorageSnapshot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Día UTC de la instantánea (único: una por día).</summary>
    public DateOnly TakenOn { get; set; }

    public DateTimeOffset TakenAt { get; set; }

    /// <summary>Tamaño total de la base; nulo si el rol de la base no pudo leerlo.</summary>
    public long? DatabaseBytes { get; set; }

    /// <summary>JSON con una entrada por esquema (<c>StorageSchemaSnapshot</c>).</summary>
    public required string SchemasJson { get; set; }
}
