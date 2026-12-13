using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace Pastel.Agents;

/// <summary>Políticas de límite de tasa de los endpoints de agentes (registradas en el limitador de la plataforma).</summary>
internal static class AgentRateLimits
{
    public const string Mcp = "agents-mcp";
    public const string Register = "agents-register";
    public const string Token = "agents-token";
    public const string Metadata = "agents-metadata";

    public static void AddPolicies(RateLimiterOptions options)
    {
        // Por IP: la autenticación llega después del limitador, así que aquí solo se frena el abuso desde una misma dirección
        // (adivinar tokens, inundar). El límite por concesión se aplica en `AgentGateway`, ya con la identidad validada.
        options.AddPolicy(Mcp, context => RateLimitPartition.GetFixedWindowLimiter("mcp:" + Ip(context), _ => Window(300)));
        options.AddPolicy(Register, context => RateLimitPartition.GetFixedWindowLimiter("reg:" + Ip(context), _ => Window(10)));
        options.AddPolicy(Token, context => RateLimitPartition.GetFixedWindowLimiter("tok:" + Ip(context), _ => Window(30)));
        options.AddPolicy(Metadata, context => RateLimitPartition.GetFixedWindowLimiter("meta:" + Ip(context), _ => Window(60)));
    }

    private static string Ip(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static FixedWindowRateLimiterOptions Window(int permits) =>
        new() { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true };
}

/// <summary>Límites por concesión, en memoria: llamadas por minuto y, aparte, las «pesadas» (las que gastan la IA del propietario).</summary>
internal sealed class GrantCallLimiter
{
    private readonly ConcurrentDictionary<(Guid Grant, bool Heavy), Queue<DateTimeOffset>> _calls = new();

    public bool TryAcquire(Guid grantId, bool heavy, int perMinute, DateTimeOffset now)
    {
        if (_calls.Count > 5000)
        {
            _calls.Clear();
        }

        var queue = _calls.GetOrAdd((grantId, heavy), _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= TimeSpan.FromMinutes(1))
            {
                queue.Dequeue();
            }

            if (queue.Count >= perMinute)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
