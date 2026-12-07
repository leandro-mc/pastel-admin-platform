using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Pastel.Modules.Identity.Email;

/// <summary>Correo listo para enviar. <paramref name="Kind"/> solo sirve para los registros (nunca se escribe el destinatario ni el cuerpo).</summary>
internal sealed record EmailMessage(string To, string ToName, string Subject, string TextBody, string HtmlBody, string Kind);

/// <summary>Entrega un correo al proveedor. Lanza si el proveedor lo rechaza o no responde.</summary>
internal interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Solo para desarrollo: escribe el correo en el registro (con el enlace) para poder probar el flujo sin proveedor.
/// Production lo rechaza al arrancar, porque el enlace de recuperación equivale a una credencial.
/// </summary>
internal sealed class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Correo de desarrollo ({Kind}) para {To}. Asunto: {Subject}\n{Body}", message.Kind, message.To, message.Subject, message.TextBody);
        return Task.CompletedTask;
    }
}

/// <summary>Brevo (API transaccional, 300 correos al día gratis, sin dominio propio: basta verificar el remitente).</summary>
internal sealed class BrevoEmailSender(IHttpClientFactory clients, IOptions<EmailOptions> options) : IEmailSender
{
    public const string ClientName = "brevo";

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var config = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email")
        {
            Content = JsonContent.Create(new
            {
                sender = new { name = config.FromName, email = config.FromAddress },
                to = new[] { new { email = message.To, name = message.ToName } },
                subject = message.Subject,
                htmlContent = message.HtmlBody,
                textContent = message.TextBody,
            }),
        };
        request.Headers.Add("api-key", config.Brevo.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var http = clients.CreateClient(ClientName);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Solo el estado: el cuerpo de la respuesta puede repetir datos del envío.
            throw new HttpRequestException($"Brevo respondió {(int)response.StatusCode}.", null, response.StatusCode);
        }
    }
}

/// <summary>
/// Cola en memoria: la petición HTTP responde igual exista o no la cuenta, sin esperar al proveedor (que tardaría distinto
/// y delataría qué correos están registrados). Si el proceso se detiene, lo pendiente se pierde y se vuelve a pedir.
/// </summary>
internal sealed class EmailOutbox
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public bool TryEnqueue(EmailMessage message) => _channel.Writer.TryWrite(message);

    public ChannelReader<EmailMessage> Reader => _channel.Reader;
}

internal sealed class EmailDispatchService(
    EmailOutbox outbox, IEmailSender sender, ILogger<EmailDispatchService> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);
    private const int Attempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in outbox.Reader.ReadAllAsync(stoppingToken))
            {
                await DeliverAsync(message, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Cierre normal del host.
        }
    }

    private async Task DeliverAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                await sender.SendAsync(message, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Sin destinatario ni cuerpo: el registro no debe revelar a quién se escribió ni el enlace.
                logger.LogWarning(
                    "No se pudo enviar un correo de tipo {Kind} (intento {Attempt} de {Attempts}): {Reason}",
                    message.Kind, attempt, Attempts, ex is HttpRequestException { StatusCode: { } code } ? (int)code : ex.GetType().Name);
                if (attempt < Attempts)
                {
                    await Task.Delay(RetryDelay, cancellationToken);
                }
            }
        }

        logger.LogError("Se agotaron los intentos de envío de un correo de tipo {Kind}", message.Kind);
    }
}
