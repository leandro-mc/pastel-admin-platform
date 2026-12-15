namespace Pastel.Modules.Identity.Features.Backups;

/// <summary>Frecuencias admitidas (lista cerrada). El valor de texto es el contrato con la API, la base y la compuerta del script.</summary>
internal enum BackupFrequency
{
    Disabled,
    Every6Hours,
    Every12Hours,
    Daily,
    Weekly,
}

internal static class BackupFrequencies
{
    public const string Disabled = "disabled";
    public const string Every6Hours = "every_6h";
    public const string Every12Hours = "every_12h";
    public const string Daily = "daily";
    public const string Weekly = "weekly";

    /// <summary>Todos los valores admitidos, en el orden en que se ofrecen.</summary>
    public static readonly string[] All = [Every6Hours, Every12Hours, Daily, Weekly, Disabled];

    /// <summary>Coincidencia exacta (distingue mayúsculas): cualquier otro texto no es una frecuencia.</summary>
    public static bool TryParse(string? value, out BackupFrequency frequency)
    {
        frequency = value switch
        {
            Disabled => BackupFrequency.Disabled,
            Every6Hours => BackupFrequency.Every6Hours,
            Every12Hours => BackupFrequency.Every12Hours,
            Daily => BackupFrequency.Daily,
            Weekly => BackupFrequency.Weekly,
            _ => default,
        };
        return value is Disabled or Every6Hours or Every12Hours or Daily or Weekly;
    }

    public static string ToWire(BackupFrequency frequency) => frequency switch
    {
        BackupFrequency.Every6Hours => Every6Hours,
        BackupFrequency.Every12Hours => Every12Hours,
        BackupFrequency.Daily => Daily,
        BackupFrequency.Weekly => Weekly,
        _ => Disabled,
    };

    /// <summary>Duración de un ciclo; nulo si los respaldos programados están desactivados.</summary>
    public static TimeSpan? Period(BackupFrequency frequency) => frequency switch
    {
        BackupFrequency.Every6Hours => TimeSpan.FromHours(6),
        BackupFrequency.Every12Hours => TimeSpan.FromHours(12),
        BackupFrequency.Daily => TimeSpan.FromHours(24),
        BackupFrequency.Weekly => TimeSpan.FromDays(7),
        _ => null,
    };
}

/// <summary>Estado de salud del respaldo que ve quien administra.</summary>
internal static class BackupHealth
{
    public const string Ok = "ok";

    /// <summary>Pasó más del doble de la frecuencia desde el último respaldo correcto.</summary>
    public const string Stale = "stale";

    /// <summary>El último intento falló y todavía no hay uno correcto posterior.</summary>
    public const string Failing = "failing";

    /// <summary>Aún no hay ningún respaldo correcto registrado.</summary>
    public const string Never = "never";

    public const string Disabled = "disabled";
}

/// <summary>Lo que lee la compuerta: configuración (cruda, tal como está en la base) y estado del último respaldo.</summary>
internal sealed record BackupGateInput(
    DateTimeOffset Now,
    string? Frequency,
    int? PreferredHourUtc,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastFailureAt,
    DateTimeOffset? RunRequestedAt);

/// <summary>Resultado de la compuerta. <see cref="Reason"/>: <c>requested</c>, <c>slot</c>, <c>none</c>, <c>disabled</c> o <c>backoff</c>.</summary>
internal sealed record BackupDecision(bool Due, string Reason, string Label);

/// <summary>
/// Función pura de «¿toca respaldar?». <b>Es el espejo exacto de <c>scripts/backup-gate.sql</c></b>: <c>BackupGateTests</c> ejecuta
/// el mismo conjunto de casos contra ambos y exige el mismo resultado. Si cambia una regla, cambian las dos.
/// </summary>
/// <remarks>
/// Los ciclos («slots») son fijos y no se desplazan: arrancan a la hora preferida (UTC) y se repiten cada periodo; el semanal
/// arranca los domingos. Un ciclo está cubierto si el último respaldo correcto terminó dentro de él o después de su inicio.
/// </remarks>
internal static class BackupSchedule
{
    /// <summary>Minuto UTC en que corre el ciclo del flujo (<c>cron: "17 */5 * * *"</c> de <c>backup.yml</c>; lo comprueba <c>BackupGateTests</c>).</summary>
    public const int GateMinuteUtc = 17;

    /// <summary>Horas UTC en que corre el flujo: cada 5 horas (<c>*/5</c>), de modo que el hueco de las 20:17 a las 00:17 es de 4 h. Es también el retardo máximo habitual de una solicitud inmediata.</summary>
    public static readonly int[] GateHoursUtc = [0, 5, 10, 15, 20];

    /// <summary>Valores que usa la compuerta si la configuración falta o es inválida: diario, 07:00 UTC (01:00 en Costa Rica) y 30 días.</summary>
    public const int DefaultHourUtc = 7;

    public const int DefaultRetentionDays = 30;

    /// <summary>Tras un fallo, los respaldos programados esperan este tiempo antes de reintentar (no aplica a una solicitud inmediata).</summary>
    public static readonly TimeSpan FailureBackoff = TimeSpan.FromHours(3);

    /// <summary>Retenciones admitidas, en días (lista cerrada). El mínimo evita que un cambio borre casi todo el historial.</summary>
    public static readonly int[] AllowedRetentionDays = [7, 14, 30, 60, 90, 180, 365];

    /// <summary>Domingo 1970-01-04 00:00 UTC en segundos Unix: ancla común de todos los ciclos.</summary>
    private const long SundayAnchorSeconds = 259_200;

    public static bool IsValidHour(int? hour) => hour is >= 0 and <= 23;

    /// <summary>Frecuencia efectiva: una inválida o ausente se trata como diaria (falla hacia el lado seguro).</summary>
    public static BackupFrequency EffectiveFrequency(string? raw) =>
        BackupFrequencies.TryParse(raw, out var frequency) ? frequency : BackupFrequency.Daily;

    public static int EffectiveHour(int? raw) => IsValidHour(raw) ? raw!.Value : DefaultHourUtc;

    public static int EffectiveRetention(int? raw) =>
        raw is >= 7 and <= 365 ? raw.Value : DefaultRetentionDays;

    /// <summary>Inicio del ciclo vigente en <paramref name="now"/>; nulo si los respaldos programados están desactivados.</summary>
    public static DateTimeOffset? SlotStart(DateTimeOffset now, BackupFrequency frequency, int hourUtc)
    {
        if (BackupFrequencies.Period(frequency) is not { } period)
        {
            return null;
        }

        var periodSeconds = (long)period.TotalSeconds;
        var anchor = SundayAnchorSeconds + (hourUtc * 3600L);
        var elapsed = now.ToUnixTimeSeconds() - anchor;
        var start = anchor + (long)Math.Floor(elapsed / (double)periodSeconds) * periodSeconds;
        return DateTimeOffset.FromUnixTimeSeconds(start);
    }

    public static BackupDecision Decide(BackupGateInput input)
    {
        var frequency = EffectiveFrequency(input.Frequency);
        var hour = EffectiveHour(input.PreferredHourUtc);

        // Una solicitud inmediata manda, incluso con los respaldos programados desactivados.
        if (input.RunRequestedAt is not null)
        {
            return new BackupDecision(true, "requested", "solicitado");
        }

        if (SlotStart(input.Now, frequency, hour) is not { } slot)
        {
            return new BackupDecision(false, "disabled", string.Empty);
        }

        if (input.LastSuccessAt is { } success && success >= slot)
        {
            return new BackupDecision(false, "none", string.Empty);
        }

        var failedAfterSuccess = input.LastFailureAt is { } failure
            && (input.LastSuccessAt is null || failure > input.LastSuccessAt)
            && input.Now - failure < FailureBackoff;
        return failedAfterSuccess
            ? new BackupDecision(false, "backoff", string.Empty)
            : new BackupDecision(true, "slot", "programado");
    }

    /// <summary>Primer ciclo del flujo (<see cref="GateHoursUtc"/> al minuto <see cref="GateMinuteUtc"/>) en o después de <paramref name="moment"/>.</summary>
    public static DateTimeOffset NextGateRun(DateTimeOffset moment)
    {
        var utc = moment.ToUniversalTime();
        var midnight = new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, GateMinuteUtc, 0, TimeSpan.Zero);
        foreach (var hour in GateHoursUtc)
        {
            var tick = midnight.AddHours(hour);
            if (tick >= utc)
            {
                return tick;
            }
        }

        return midnight.AddDays(1).AddHours(GateHoursUtc[0]);
    }

    /// <summary>
    /// Cuándo se espera el próximo respaldo: el primer ciclo del flujo que lo atienda. Nulo si no hay nada programado ni solicitado.
    /// Es una estimación: GitHub puede demorar los ciclos programados.
    /// </summary>
    public static DateTimeOffset? NextRunAt(BackupGateInput input)
    {
        var decision = Decide(input);
        if (decision.Due)
        {
            return NextGateRun(input.Now);
        }

        var frequency = EffectiveFrequency(input.Frequency);
        var hour = EffectiveHour(input.PreferredHourUtc);
        if (SlotStart(input.Now, frequency, hour) is not { } slot || BackupFrequencies.Period(frequency) is not { } period)
        {
            return null;
        }

        return decision.Reason == "backoff"
            ? NextGateRun(input.LastFailureAt!.Value + FailureBackoff)
            : NextGateRun(slot + period);
    }

    /// <summary>Antigüedad máxima tolerada del último respaldo correcto: el doble de la frecuencia. Nulo si está desactivado.</summary>
    public static TimeSpan? StaleAfter(BackupFrequency frequency) =>
        BackupFrequencies.Period(frequency) is { } period ? period * 2 : null;

    public static string Health(BackupGateInput input)
    {
        var frequency = EffectiveFrequency(input.Frequency);
        if (frequency == BackupFrequency.Disabled)
        {
            return BackupHealth.Disabled;
        }

        if (input.LastSuccessAt is not { } success)
        {
            return BackupHealth.Never;
        }

        if (input.Now - success > StaleAfter(frequency))
        {
            return BackupHealth.Stale;
        }

        return input.LastFailureAt is { } failure && failure > success ? BackupHealth.Failing : BackupHealth.Ok;
    }
}
