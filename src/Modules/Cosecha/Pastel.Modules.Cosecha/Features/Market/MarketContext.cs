using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Cosecha.Common;
using Pastel.Modules.Cosecha.Domain;
using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Modules.Cosecha.Persistence;

namespace Pastel.Modules.Cosecha.Features.Market;

internal sealed record WeekSupply(DateOnly WeekStart, decimal Kg);

/// <summary>Lo que varios casos de Mercado calculan igual: oferta semanal, meses de temporada, peldaño y supresión.</summary>
internal sealed class MarketContext(CosechaDbContext db, MarketSettingsStore settings, Stamper stamper)
{
    public DateOnly Today => CostaRicaTime.Today(stamper.Now);

    public async Task<Season?> ActiveSeasonAsync(CancellationToken ct) =>
        await db.Seasons.AsNoTracking().Where(s => s.Status == SeasonStatus.Active).OrderByDescending(s => s.EndsOn).FirstOrDefaultAsync(ct);

    /// <summary>Capacidad semanal de los productores activos en la temporada activa (la capacidad es por envío semanal).</summary>
    public async Task<decimal> WeeklyCapacityAsync(Season? season, CancellationToken ct)
    {
        if (season is null)
        {
            return 0;
        }

        return await db.ProducerCapacities.AsNoTracking()
            .Where(c => c.SeasonId == season.Id)
            .Join(db.Producers.AsNoTracking().Where(p => p.ArchivedAt == null), c => c.ProducerId, p => p.Id, (c, _) => c.EstimatedCapacityKg)
            .SumAsync(ct);
    }

    /// <summary>
    /// Oferta prometible por semana (requisitos §8.1): capacidad × factor de confiabilidad, menos lo ya comprometido en
    /// pedidos confirmados de esa semana, solo dentro de la temporada activa. Redondeada a 10 kg; nunca nombra productores.
    /// </summary>
    public async Task<IReadOnlyList<WeekSupply>> PromisableWeeksAsync(int weeks, decimal reliability, CancellationToken ct)
    {
        var season = await ActiveSeasonAsync(ct);
        var capacity = await WeeklyCapacityAsync(season, ct) * Math.Clamp(reliability, 0.3m, 1m);
        var monday = Today.AddDays(-(((int)Today.DayOfWeek + 6) % 7));
        var until = monday.AddDays(weeks * 7);
        var committed = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Confirmed && o.RequiredOn >= monday && o.RequiredOn < until)
            .Join(db.OrderLines.AsNoTracking(), o => o.Id, l => l.OrderId, (o, l) => new { o.RequiredOn, l.Kilograms })
            .ToListAsync(ct);
        var result = new List<WeekSupply>();
        for (var i = 0; i < weeks; i++)
        {
            var start = monday.AddDays(i * 7);
            var end = start.AddDays(7);
            var inSeason = season is not null && start <= season.EndsOn && end > season.StartsOn;
            var used = committed.Where(c => c.RequiredOn >= start && c.RequiredOn < end).Sum(c => c.Kilograms);
            var kg = inSeason ? Math.Max(0, capacity - used) : 0;
            result.Add(new WeekSupply(start, Math.Floor(kg / 10) * 10));
        }

        return result;
    }

    public static IReadOnlyList<int> MonthsOf(Season? season)
    {
        if (season is null)
        {
            return [];
        }

        var months = new List<int>();
        for (var day = new DateOnly(season.StartsOn.Year, season.StartsOn.Month, 1); day <= season.EndsOn && months.Count < 12; day = day.AddMonths(1))
        {
            months.Add(day.Month);
        }

        return months;
    }

    /// <summary>Fases de la ruta completas en orden (A, luego B…). Determina el peldaño recomendado.</summary>
    public static int CompletedPhases(IReadOnlyList<RoadmapTask> tasks)
    {
        var count = 0;
        foreach (var phase in new[] { "A", "B", "C", "D", "E" })
        {
            var own = tasks.Where(t => t.Phase == phase).ToList();
            if (own.Count == 0 || own.Any(t => !t.Done))
            {
                break;
            }

            count++;
        }

        return count;
    }

    public async Task<ScoreContext> ScoreContextAsync(CancellationToken ct)
    {
        var season = await ActiveSeasonAsync(ct);
        var kit = await settings.KitAsync(ct);
        var roadmap = await settings.RoadmapAsync(ct);
        var met = roadmap.Where(t => t.Done && t.Gives is not null).Select(t => t.Gives!).ToHashSet(StringComparer.Ordinal);
        var supply = await WeeklyCapacityAsync(season, ct) * kit.ReliabilityFactor;
        return new ScoreContext(MarketLadder.TargetRung(CompletedPhases(roadmap)), supply, MonthsOf(season), met);
    }

    public static string ForgottenKey(string email) =>
        "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email))).ToLowerInvariant();

    /// <summary>Valores con los que se busca un correo en la lista de supresión: el correo, su dominio y su huella (olvidados).</summary>
    public static string[] SuppressionKeys(string email) => [email, "@" + EmailCheck.DomainOf(email), ForgottenKey(email)];

    public async Task<HashSet<string>> SuppressedAsync(IEnumerable<string> emails, CancellationToken ct)
    {
        var keys = emails.SelectMany(SuppressionKeys).Distinct().ToList();
        var hits = await db.Suppressions.AsNoTracking().Where(s => keys.Contains(s.Value)).Select(s => s.Value).ToListAsync(ct);
        var set = hits.ToHashSet(StringComparer.Ordinal);
        return emails.Where(e => SuppressionKeys(e).Any(set.Contains)).ToHashSet(StringComparer.Ordinal);
    }

    public void Log(Guid leadId, ActivityKind kind, string? text, MarketChannel? channel = null, string? outcome = null) =>
        db.LeadActivities.Add(new LeadActivity
        {
            LeadId = leadId,
            Kind = kind,
            Channel = channel,
            Outcome = outcome,
            Text = text is null ? null : Texts.Truncate(text, 2000),
            OccurredAt = stamper.Now,
            CreatedBy = stamper.UserId,
            CreatedByName = stamper.UserName is { } name ? Texts.Truncate(name, 100) : null,
        });

    public static string NewUnsubscribeToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_');
}

internal sealed record DomainAuth(bool Spf, bool Dkim, bool Dmarc, bool Mx);

/// <summary>
/// Consultas DNS (MX y TXT) por DNS sobre HTTPS, porque .NET no trae consultas de registros TXT. Se usa para verificar el
/// dominio del remitente (SPF, DKIM, DMARC) y que el dominio de un correo importado reciba correo (MX). Resultado en
/// memoria durante una hora. El resolvedor se configura en <c>Cosecha:DnsResolverUrl</c>.
/// </summary>
internal sealed class DnsLookup(IHttpClientFactory factory, ILogger<DnsLookup> logger)
{
    public const string ClientName = "cosecha-dns";
    private static readonly ConcurrentDictionary<string, (DateTimeOffset At, string[] Answers)> Cache = new(StringComparer.Ordinal);

    public async Task<string[]?> QueryAsync(string name, string type, CancellationToken ct)
    {
        var key = $"{type}:{name}";
        if (Cache.TryGetValue(key, out var hit) && hit.At > DateTimeOffset.UtcNow.AddHours(-1))
        {
            return hit.Answers;
        }

        try
        {
            using var client = factory.CreateClient(ClientName);
            using var response = await client.GetAsync($"?name={Uri.EscapeDataString(name)}&type={type}", ct);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var answers = body.TryGetProperty("Answer", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(a => a.TryGetProperty("data", out var d) ? (d.GetString() ?? string.Empty).Replace("\"", string.Empty, StringComparison.Ordinal) : string.Empty).ToArray()
                : [];
            Cache[key] = (DateTimeOffset.UtcNow, answers);
            return answers;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("No se pudo consultar el DNS ({Type}).", type);
            return null;
        }
    }

    public async Task<bool?> HasMxAsync(string domain, CancellationToken ct) =>
        await QueryAsync(domain, "MX", ct) is { } answers ? answers.Length > 0 : null;

    public async Task<DomainAuth?> CheckAsync(string domain, string? dkimSelector, CancellationToken ct)
    {
        var txt = await QueryAsync(domain, "TXT", ct);
        var dmarc = await QueryAsync("_dmarc." + domain, "TXT", ct);
        var dkim = string.IsNullOrWhiteSpace(dkimSelector) ? [] : await QueryAsync($"{dkimSelector.Trim()}._domainkey.{domain}", "TXT", ct);
        var mx = await HasMxAsync(domain, ct);
        if (txt is null || dmarc is null || dkim is null)
        {
            return null;
        }

        return new DomainAuth(
            txt.Any(t => t.StartsWith("v=spf1", StringComparison.OrdinalIgnoreCase)),
            dkim.Any(t => t.Contains("p=", StringComparison.Ordinal)),
            dmarc.Any(t => t.StartsWith("v=DMARC1", StringComparison.OrdinalIgnoreCase)),
            mx ?? false);
    }
}
