using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Recuperación de contraseña por correo (<c>/api/auth/forgot-password</c> y <c>/api/auth/reset-password</c>). Cada prueba usa su
/// propio host con un emisor que captura los correos (el enlace nunca sale de la prueba) y su propia persona usuaria, así que no
/// tocan las cuentas sembradas ni comparten el límite por IP.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed partial class PasswordRecoveryTests : IClassFixture<IdentityApiFactory>
{
    private const string OldPassword = "Qa-Old-Passphrase-2026!";
    private const string NewPassword = "Qa-New-Passphrase-2027!";

    private readonly IdentityApiFactory _factory;

    public PasswordRecoveryTests(IdentityApiFactory factory) => _factory = factory;

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Forgot_password_answers_the_same_for_a_registered_and_an_unknown_email_and_only_mails_the_real_one()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);

        using var known = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email = user.Email });
        using var unknown = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/forgot-password", new { email = $"nadie.{Guid.NewGuid():N}@pastel.test" });

        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());

        var sent = await mail.WaitForAsync(1);
        Assert.Single(sent);
        Assert.Equal(user.Email, sent[0].To);
        // Solo el hash del secreto queda en la base; el secreto viaja en el fragmento del enlace (nunca llega al servidor).
        var secret = SecretFrom(sent[0]);
        Assert.StartsWith("http://localhost/restablecer-contrasena#", LinkFrom(sent[0]), StringComparison.Ordinal);
        Assert.Equal(1, await CountTokensAsync(host, user.Id, TokenHashOf(secret)));
        Assert.Equal(0, await CountTokensWithSecretAsync(host, secret));
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Forgot_password_rejects_a_malformed_email_and_never_mails_an_inactive_account()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var inactive = await CreateUserAsync(host, isActive: false);
        using var client = QaSupport.NewClient(host);

        using var malformed = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email = "no-es-un-correo" });
        using var disabled = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email = inactive.Email });

        await QaSupport.AssertProblemAsync(malformed, HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.Accepted, disabled.StatusCode);
        await mail.ExpectNoMoreAsync();
        Assert.Equal(0, await CountTokensAsync(host, inactive.Id));
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Reset_password_changes_the_password_once_closes_every_session_and_clears_the_lockout()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host, lockedOut: true);
        await SessionIssueAsync(host, user.Id);
        var versionBefore = await TokenVersionAsync(host, user.Id);
        using var client = QaSupport.NewClient(host);

        var secret = await RequestLinkAsync(client, mail, user.Email);
        using var reset = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        // La contraseña vieja ya no sirve, la nueva sí, el bloqueo por intentos se quitó y no quedan sesiones previas.
        using var oldLogin = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/login", new { email = user.Email, password = OldPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        await QaSupport.LoginAsync(client, user.Email, NewPassword);
        Assert.True(await TokenVersionAsync(host, user.Id) > versionBefore, "TokenVersion debe aumentar.");
        Assert.Equal(1, await CountAuditAsync(host, user.Id, "auth.password-reset.completed"));

        // El mismo enlace no se puede reutilizar.
        using var again = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = "Qa-Third-Passphrase-2028!" });
        var problem = await QaSupport.AssertProblemAsync(again, HttpStatusCode.BadRequest);
        Assert.Equal("identity.password_reset.invalid", problem.GetProperty("code").GetString());

        // Y se avisa por correo a la persona dueña de la cuenta.
        var sent = await mail.WaitForAsync(2);
        Assert.Contains(sent, message => message.Kind == "password-reset-done" && message.To == user.Email);
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Reset_password_closes_the_sessions_that_were_open_before_the_change()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, user.Email, OldPassword);
        Assert.True(await CountUnrevokedRefreshTokensAsync(host, user.Id) > 0);

        var secret = await RequestLinkAsync(client, mail, user.Email);
        using var reset = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(0, await CountUnrevokedRefreshTokensAsync(host, user.Id));
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Reset_password_refuses_unknown_expired_and_replaced_links_with_one_generic_error()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);

        var expired = await RequestLinkAsync(client, mail, user.Email);
        await MoveTokenAsync(host, expired, expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        // Un enlace nuevo reemplaza al anterior: pasado el enfriamiento de 60 s, solo el último sirve.
        var replaced = await RequestLinkAsync(client, mail, user.Email, afterCooldown: true, host: host);
        var latest = await RequestLinkAsync(client, mail, user.Email, afterCooldown: true, host: host);

        var bodies = new List<string>();
        foreach (var token in new[] { "esto-no-existe", expired, replaced })
        {
            using var response = await QaSupport.SendAsync(
                client, HttpMethod.Post, "/api/auth/reset-password", new { token, newPassword = NewPassword });
            var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.Equal("identity.password_reset.invalid", problem.GetProperty("code").GetString());
            bodies.Add(problem.GetProperty("detail").GetString()!);
        }

        Assert.Single(bodies.Distinct());
        using var accepted = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = latest, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Reset_password_with_a_weak_password_does_not_spend_the_link()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);
        var secret = await RequestLinkAsync(client, mail, user.Email);

        using var weak = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = "corta" });
        var problem = await QaSupport.AssertProblemAsync(weak, HttpStatusCode.BadRequest);
        Assert.Equal("identity.password.weak", problem.GetProperty("code").GetString());

        using var retry = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        await QaSupport.LoginAsync(client, user.Email, NewPassword);
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Two_simultaneous_uses_of_the_same_link_change_the_password_only_once()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);
        var secret = await RequestLinkAsync(client, mail, user.Email);

        using var first = QaSupport.NewClient(host);
        using var second = QaSupport.NewClient(host);
        var responses = await Task.WhenAll(
            QaSupport.SendAsync(first, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = NewPassword }),
            QaSupport.SendAsync(second, HttpMethod.Post, "/api/auth/reset-password", new { token = secret, newPassword = "Qa-Rival-Passphrase-2029!" }));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
            Assert.Equal(1, await CountAuditAsync(host, user.Id, "auth.password-reset.completed"));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Forgot_password_stops_mailing_after_three_requests_per_email_without_telling_the_caller()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email = user.Email });
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            if (attempt < 4)
            {
                await ExpireCooldownAsync(host, user.Id);
                await mail.WaitForAsync(attempt);
            }
        }

        await mail.ExpectNoMoreAsync(expectedTotal: 3);
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task A_second_request_inside_the_cooldown_does_not_send_a_second_mail()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host);
        using var client = QaSupport.NewClient(host);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email = user.Email });
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        await mail.WaitForAsync(1);
        await mail.ExpectNoMoreAsync(expectedTotal: 1);
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task An_account_that_only_signs_in_with_google_gets_a_notice_instead_of_a_reset_link()
    {
        var mail = new CapturingEmailSender();
        using var host = CreateHost(mail);
        var user = await CreateUserAsync(host, withPassword: false);
        using var client = QaSupport.NewClient(host);

        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email = user.Email });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var sent = await mail.WaitForAsync(1);
        Assert.DoesNotContain("restablecer-contrasena#", sent[0].TextBody, StringComparison.Ordinal);
        Assert.Equal(0, await CountTokensAsync(host, user.Id));
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Auth_options_announce_that_password_recovery_is_available()
    {
        using var host = CreateHost(new CapturingEmailSender());
        using var client = QaSupport.NewClient(host);

        using var response = await client.GetAsync("/api/auth/options");

        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.GetProperty("passwordReset").GetBoolean());
    }

    [Trait("RequirementId", "F0-S301")]
    [RequiresPostgresFact]
    public async Task Recovery_is_off_and_answers_403_when_there_is_no_email_provider()
    {
        using var host = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Provider"] = "None" })));
        _ = host.Server;
        using var client = QaSupport.NewClient(host);

        using var options = await client.GetAsync("/api/auth/options");
        using var forgot = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/forgot-password", new { email = "alguien@pastel.test" });
        using var reset = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { token = "cualquiera", newPassword = NewPassword });

        using var document = JsonDocument.Parse(await options.Content.ReadAsStringAsync());
        Assert.False(document.RootElement.GetProperty("passwordReset").GetBoolean());
        await QaSupport.AssertProblemAsync(forgot, HttpStatusCode.Forbidden);
        await QaSupport.AssertProblemAsync(reset, HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------- apoyo

    private WebApplicationFactory<global::Program> CreateHost(CapturingEmailSender mail)
    {
        var host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(mail);
        }));
        _ = host.Server;
        return host;
    }

    private sealed record TestUser(Guid Id, string Email);

    private static async Task<TestUser> CreateUserAsync(
        WebApplicationFactory<global::Program> host,
        bool isActive = true,
        bool lockedOut = false,
        bool withPassword = true)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var email = $"qa.recovery.{Guid.NewGuid().ToString("N")[..10]}@pastel.test";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = "QA recuperación",
            IsActive = isActive,
            AccessFailedCount = lockedOut ? 5 : 0,
            LockoutEnd = lockedOut ? now.AddMinutes(15) : null,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = withPassword ? hasher.HashPassword(user, OldPassword) : null;
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new TestUser(user.Id, email);
    }

    /// <summary>Pide el enlace por HTTP y devuelve su secreto tomado del correo capturado.</summary>
    private static async Task<string> RequestLinkAsync(
        HttpClient client,
        CapturingEmailSender mail,
        string email,
        bool afterCooldown = false,
        WebApplicationFactory<global::Program>? host = null)
    {
        if (afterCooldown && host is not null)
        {
            await ExpireCooldownForEmailAsync(host, email);
        }

        var before = mail.Count;
        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var sent = await mail.WaitForAsync(before + 1);
        return SecretFrom(sent[before]);
    }

    [GeneratedRegex(@"(?<link>https?://\S*restablecer-contrasena#(?<secret>[A-Za-z0-9_-]+))")]
    private static partial Regex LinkPattern();

    private static Match LinkMatch(EmailMessage message)
    {
        var match = LinkPattern().Match(message.TextBody);
        Assert.True(match.Success, "El correo no trae el enlace de recuperación.");
        return match;
    }

    private static string LinkFrom(EmailMessage message) => LinkMatch(message).Groups["link"].Value;

    private static string SecretFrom(EmailMessage message) => LinkMatch(message).Groups["secret"].Value;

    private static string TokenHashOf(string secret) => TokenSecrets.Hash(secret);

    private static async Task<int> CountTokensAsync(WebApplicationFactory<global::Program> host, Guid userId, string? hash = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.PasswordResetTokens.CountAsync(token => token.UserId == userId && (hash == null || token.TokenHash == hash));
    }

    /// <summary>Cuántas filas guardan el secreto tal cual (debe ser cero: solo se guarda su hash).</summary>
    private static async Task<int> CountTokensWithSecretAsync(WebApplicationFactory<global::Program> host, string secret)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.PasswordResetTokens.CountAsync(token => token.TokenHash == secret);
    }

    private static async Task MoveTokenAsync(WebApplicationFactory<global::Program> host, string secret, DateTimeOffset expiresAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hash = TokenSecrets.Hash(secret);
        await db.PasswordResetTokens.Where(token => token.TokenHash == hash)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.ExpiresAt, expiresAt));
    }

    /// <summary>Retrasa 2 minutos la creación de los enlaces vigentes para saltar el enfriamiento de 60 s sin esperar.</summary>
    private static async Task ExpireCooldownAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var past = DateTimeOffset.UtcNow.AddMinutes(-2);
        await db.PasswordResetTokens.Where(token => token.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.CreatedAt, past));
    }

    private static async Task ExpireCooldownForEmailAsync(WebApplicationFactory<global::Program> host, string email)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var normalized = email.ToUpperInvariant();
        var userId = await db.Users.Where(user => user.NormalizedEmail == normalized).Select(user => user.Id).SingleAsync();
        await ExpireCooldownAsync(host, userId);
    }

    private static async Task SessionIssueAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var issuer = scope.ServiceProvider.GetRequiredService<SessionIssuer>();
        var user = await db.Users.SingleAsync(item => item.Id == userId);
        issuer.Issue(user);
        await db.SaveChangesAsync();
    }

    private static async Task<int> TokenVersionAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.Users.Where(user => user.Id == userId).Select(user => user.TokenVersion).SingleAsync();
    }

    private static async Task<int> CountUnrevokedRefreshTokensAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.RefreshTokens.CountAsync(token => token.UserId == userId && token.RevokedAt == null);
    }

    private static async Task<int> CountAuditAsync(WebApplicationFactory<global::Program> host, Guid userId, string action)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.AuditLogs.CountAsync(entry => entry.TargetUserId == userId && entry.Action == action);
    }

    /// <summary>Emisor de correo de prueba: guarda lo que se enviaría y deja que la prueba lo espere (el envío es asíncrono).</summary>
    private sealed class CapturingEmailSender : IEmailSender
    {
        private readonly ConcurrentQueue<EmailMessage> _sent = new();

        public int Count => _sent.Count;

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            _sent.Enqueue(message);
            return Task.CompletedTask;
        }

        public async Task<IReadOnlyList<EmailMessage>> WaitForAsync(int count)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (_sent.Count < count && DateTime.UtcNow < deadline)
            {
                await Task.Delay(25);
            }

            Assert.True(_sent.Count >= count, $"Se esperaban {count} correos y llegaron {_sent.Count}.");
            return _sent.ToArray();
        }

        /// <summary>Da tiempo al despacho en segundo plano y comprueba que no salió nada más.</summary>
        public async Task ExpectNoMoreAsync(int expectedTotal = 0)
        {
            await Task.Delay(400);
            Assert.Equal(expectedTotal, _sent.Count);
        }
    }
}
