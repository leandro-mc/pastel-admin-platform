using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Persistence;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>Apoyo de las pruebas de «Mi cuenta»: personas con contraseña conocida, lecturas de la base y un emisor de correo que captura lo enviado.</summary>
internal static class AccountQa
{
    public const string Password = "Qa-Account-Passphrase-2026!";

    public sealed record TestUser(Guid Id, string Email);

    /// <summary>Host propio de la prueba (así no comparte el límite por IP con otras) con el correo capturado.</summary>
    public static WebApplicationFactory<global::Program> CreateHost(IdentityApiFactory factory, CapturingEmailSender? mail = null)
    {
        var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            if (mail is null)
            {
                return;
            }

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(mail);
        }));
        _ = host.Server;
        return host;
    }

    public static async Task<TestUser> CreateUserAsync(
        WebApplicationFactory<global::Program> host,
        string name = "QA cuenta",
        bool withPassword = true,
        bool mustChangePassword = false,
        bool googleLinked = false,
        string? timeZoneId = null,
        string? roleName = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var email = $"qa.account.{Guid.NewGuid().ToString("N")[..10]}@pastel.test";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = name,
            TimeZoneId = timeZoneId,
            MustChangePassword = mustChangePassword,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = withPassword ? hasher.HashPassword(user, Password) : null;
        if (googleLinked)
        {
            user.ExternalLogins.Add(new ExternalLogin
            {
                Provider = ExternalLogin.GoogleProvider,
                ProviderSubject = Guid.NewGuid().ToString("N"),
                EmailAtLink = email,
                EmailVerified = true,
            });
        }

        if (roleName is not null)
        {
            var role = await db.Roles.SingleAsync(x => x.Name == roleName);
            user.UserRoles.Add(new UserRole { Role = role });
        }

        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new TestUser(user.Id, email);
    }

    /// <summary>Deja la cuenta como la deja vincular Google: sin contraseña y con el vínculo (la sesión abierta no se invalida).</summary>
    public static async Task MakeGoogleOnlyAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = await db.Users.SingleAsync(x => x.Id == userId);
        user.PasswordHash = null;
        db.ExternalLogins.Add(new ExternalLogin
        {
            UserId = userId,
            Provider = ExternalLogin.GoogleProvider,
            ProviderSubject = Guid.NewGuid().ToString("N"),
            EmailAtLink = user.Email,
            EmailVerified = true,
        });
        await db.SaveChangesAsync();
    }

    public static async Task<AppUser> ReadUserAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.Users.AsNoTracking().Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == userId);
    }

    public static async Task<List<AuditLog>> AuditAsync(WebApplicationFactory<global::Program> host, Guid userId, string action)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.AuditLogs.AsNoTracking().Where(x => x.TargetUserId == userId && x.Action == action).OrderBy(x => x.Id).ToListAsync();
    }

    /// <summary>Emisor de correo de prueba: guarda lo que se enviaría y deja que la prueba lo espere (el envío es asíncrono).</summary>
    public sealed class CapturingEmailSender : IEmailSender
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
        public async Task ExpectTotalAsync(int expectedTotal)
        {
            await Task.Delay(400);
            Assert.Equal(expectedTotal, _sent.Count);
        }
    }
}
