using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Cambio de correo propio: reautenticación con la contraseña actual, enlace de un uso enviado a la dirección nueva, confirmación con
/// la sesión de la misma cuenta, sesiones cerradas, aviso a la dirección anterior y ninguna pista de qué correos existen.
/// </summary>
[Collection(IdentityApiCollection.Name)]
public sealed partial class AccountEmailChangeTests : IClassFixture<IdentityApiFactory>
{
    private readonly IdentityApiFactory _factory;

    public AccountEmailChangeTests(IdentityApiFactory factory) => _factory = factory;

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task Anonymous_requests_get_401()
    {
        using var host = AccountQa.CreateHost(_factory, new AccountQa.CapturingEmailSender());
        using var client = QaSupport.NewClient(host);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            await QaSupport.StatusOfAsync(client, HttpMethod.Post, "/api/auth/account/email", new { newEmail = "x@pastel.test", currentPassword = "x" }));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            await QaSupport.StatusOfAsync(client, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = "x" }));
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task The_email_changes_only_after_the_link_is_confirmed_and_then_every_session_closes()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);
        var newEmail = NewAddress();
        var versionBefore = (await AccountQa.ReadUserAsync(host, ana.Id)).TokenVersion;

        using var request = await RequestAsync(client, newEmail, AccountQa.Password);
        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);

        // Hasta confirmar nada cambia; el enlace va solo a la dirección nueva y el aviso a la actual, sin la dirección nueva completa.
        var sent = await mail.WaitForAsync(2);
        var confirm = Assert.Single(sent, message => message.Kind == EmailTemplates.KindEmailChangeConfirm);
        var notice = Assert.Single(sent, message => message.Kind == EmailTemplates.KindEmailChangeNotice);
        Assert.Equal(newEmail, confirm.To);
        Assert.Equal(ana.Email, notice.To);
        Assert.DoesNotContain(newEmail, notice.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(newEmail, notice.HtmlBody, StringComparison.OrdinalIgnoreCase);
        var secret = SecretFrom(confirm);
        Assert.Equal(ana.Email, (await AccountQa.ReadUserAsync(host, ana.Id)).Email);
        Assert.Equal(0, await CountTokensWithSecretAsync(host, secret)); // solo se guarda el hash
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(client, HttpMethod.Get, "/api/auth/me"));

        using var done = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = secret });
        Assert.Equal(HttpStatusCode.NoContent, done.StatusCode);

        var row = await AccountQa.ReadUserAsync(host, ana.Id);
        Assert.Equal(newEmail, row.Email);
        Assert.Equal(newEmail.ToUpperInvariant(), row.NormalizedEmail);
        Assert.True(row.TokenVersion > versionBefore, "TokenVersion debe aumentar.");
        Assert.Equal(0, await CountUnrevokedRefreshTokensAsync(host, ana.Id));

        // La sesión abierta ya no sirve; el correo viejo no ingresa; el nuevo sí, con la misma contraseña.
        Assert.Equal(HttpStatusCode.Unauthorized, await QaSupport.StatusOfAsync(client, HttpMethod.Get, "/api/auth/me"));
        using var anon = QaSupport.NewClient(host);
        using var oldLogin = await QaSupport.SendAsync(anon, HttpMethod.Post, "/api/auth/login", new { email = ana.Email, password = AccountQa.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        await QaSupport.LoginAsync(anon, newEmail, AccountQa.Password);

        // Auditoría con antes y después, y aviso a la dirección anterior.
        var entry = Assert.Single(await AccountQa.AuditAsync(host, ana.Id, "user.email-change.completed"));
        using var details = JsonDocument.Parse(entry.DetailsJson!);
        Assert.Equal(ana.Email, details.RootElement.GetProperty("before").GetProperty("email").GetString());
        Assert.Equal(newEmail, details.RootElement.GetProperty("after").GetProperty("email").GetString());
        Assert.DoesNotContain(secret, entry.DetailsJson!, StringComparison.Ordinal);
        var all = await mail.WaitForAsync(3);
        Assert.Contains(all, message => message.Kind == EmailTemplates.KindEmailChangeDone && message.To == ana.Email);

        // El enlace no se reutiliza.
        using var again = await QaSupport.SendAsync(anon, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = secret });
        var problem = await QaSupport.AssertProblemAsync(again, HttpStatusCode.BadRequest);
        Assert.Equal("identity.email_change.invalid", problem.GetProperty("code").GetString());
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task A_wrong_password_changes_nothing_counts_toward_the_lockout_and_locks_after_five()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        using var wrong = await RequestAsync(client, NewAddress(), "contraseña-equivocada");
        var problem = await QaSupport.AssertProblemAsync(wrong, HttpStatusCode.BadRequest);
        Assert.Equal("identity.password.current_incorrect", problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("currentPassword", out _));
        using var missing = await RequestAsync(client, NewAddress(), null);
        await QaSupport.AssertProblemAsync(missing, HttpStatusCode.BadRequest);

        Assert.Equal(2, (await AccountQa.ReadUserAsync(host, ana.Id)).AccessFailedCount);
        Assert.Equal(0, await CountTokensAsync(host, ana.Id));
        Assert.Equal(2, (await AccountQa.AuditAsync(host, ana.Id, "user.email-change.reauth-failed")).Count); // uno por intento fallido
        await mail.ExpectTotalAsync(0);

        for (var i = 0; i < 3; i++)
        {
            using var more = await RequestAsync(client, NewAddress(), "otra-equivocada");
            Assert.Equal(HttpStatusCode.BadRequest, more.StatusCode);
        }

        // Con la cuenta bloqueada ni la contraseña correcta sirve hasta que pase el bloqueo.
        using var locked = await RequestAsync(client, NewAddress(), AccountQa.Password);
        var lockedProblem = await QaSupport.AssertProblemAsync(locked, HttpStatusCode.TooManyRequests);
        Assert.Equal("identity.reauth.locked", lockedProblem.GetProperty("code").GetString());
        Assert.Equal(0, await CountTokensAsync(host, ana.Id));
        Assert.Equal(ana.Email, (await AccountQa.ReadUserAsync(host, ana.Id)).Email);
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task An_address_already_in_use_gets_the_same_answer_and_no_link_is_sent()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        var beto = await AccountQa.CreateUserAsync(host, "Beto");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        using var taken = await RequestAsync(client, beto.Email.ToUpperInvariant(), AccountQa.Password);
        await ExpireCooldownAsync(host, ana.Id);
        using var free = await RequestAsync(client, NewAddress(), AccountQa.Password);

        Assert.Equal(HttpStatusCode.Accepted, taken.StatusCode);
        Assert.Equal(taken.StatusCode, free.StatusCode);
        Assert.Equal(await taken.Content.ReadAsStringAsync(), await free.Content.ReadAsStringAsync());

        // Al correo de Beto no llega nada; la dirección actual de Ana recibe el aviso en ambos casos.
        var sent = await mail.WaitForAsync(3);
        await mail.ExpectTotalAsync(3);
        Assert.DoesNotContain(sent, message => message.To == beto.Email);
        Assert.Equal(2, sent.Count(message => message.Kind == EmailTemplates.KindEmailChangeNotice && message.To == ana.Email));
        Assert.Single(sent, message => message.Kind == EmailTemplates.KindEmailChangeConfirm);

        // La solicitud de la dirección ocupada quedó inservible y el correo de Ana sigue igual.
        Assert.Equal(ana.Email, (await AccountQa.ReadUserAsync(host, ana.Id)).Email);
        Assert.Equal(beto.Email, (await AccountQa.ReadUserAsync(host, beto.Id)).Email);
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task Requests_are_limited_per_account_the_same_for_free_and_taken_addresses()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        var beto = await AccountQa.CreateUserAsync(host, "Beto");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        // Enfriamiento: una segunda solicitud inmediata se niega.
        using var first = await RequestAsync(client, beto.Email, AccountQa.Password);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        using var immediate = await RequestAsync(client, NewAddress(), AccountQa.Password);
        await QaSupport.AssertProblemAsync(immediate, HttpStatusCode.TooManyRequests);

        // Tres por hora aunque sean de direcciones ocupadas: la cuarta se niega igual que con direcciones libres.
        for (var i = 0; i < 2; i++)
        {
            await ExpireCooldownAsync(host, ana.Id);
            using var accepted = await RequestAsync(client, beto.Email, AccountQa.Password);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        await ExpireCooldownAsync(host, ana.Id);
        using var fourth = await RequestAsync(client, NewAddress(), AccountQa.Password);
        await QaSupport.AssertProblemAsync(fourth, HttpStatusCode.TooManyRequests);
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task A_link_only_works_for_the_account_that_asked_with_its_own_session()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        var beto = await AccountQa.CreateUserAsync(host, "Beto");
        using var anaClient = QaSupport.NewClient(host);
        using var betoClient = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(anaClient, ana.Email, AccountQa.Password);
        await QaSupport.LoginAsync(betoClient, beto.Email, AccountQa.Password);
        var newEmail = NewAddress();
        using var request = await RequestAsync(anaClient, newEmail, AccountQa.Password);
        var secret = SecretFrom((await mail.WaitForAsync(2)).Single(message => message.Kind == EmailTemplates.KindEmailChangeConfirm));

        // Otra persona con sesión no puede usar el enlace de Ana, y el enlace sigue vivo para ella.
        using var stolen = await QaSupport.SendAsync(betoClient, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = secret });
        var problem = await QaSupport.AssertProblemAsync(stolen, HttpStatusCode.BadRequest);
        Assert.Equal("identity.email_change.invalid", problem.GetProperty("code").GetString());
        Assert.Equal(ana.Email, (await AccountQa.ReadUserAsync(host, ana.Id)).Email);
        Assert.Equal(beto.Email, (await AccountQa.ReadUserAsync(host, beto.Id)).Email);

        // Sin sesión tampoco (el enlace por sí solo no basta).
        using var anonymous = QaSupport.NewClient(host);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            await QaSupport.StatusOfAsync(anonymous, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = secret }));

        using var ok = await QaSupport.SendAsync(anaClient, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = secret });
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Equal(newEmail, (await AccountQa.ReadUserAsync(host, ana.Id)).Email);
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task Expired_unknown_and_taken_in_the_meantime_links_get_one_generic_error_and_change_nothing()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        // Vencido.
        using var first = await RequestAsync(client, NewAddress(), AccountQa.Password);
        var expiredSecret = SecretFrom((await mail.WaitForAsync(2)).Single(message => message.Kind == EmailTemplates.KindEmailChangeConfirm));
        await SetExpiryAsync(host, ana.Id, DateTimeOffset.UtcNow.AddMinutes(-1));
        await ExpireCooldownAsync(host, ana.Id);

        // Otra cuenta toma la dirección mientras el enlace está vigente.
        var contested = await AccountQa.CreateUserAsync(host, "Disputa");
        using var second = await RequestAsync(client, NewAddress(), AccountQa.Password);
        var sent = await mail.WaitForAsync(4);
        var contestedSecret = SecretFrom(sent.Last(message => message.Kind == EmailTemplates.KindEmailChangeConfirm));
        await MoveTokenAddressAsync(host, contestedSecret, contested.Email);

        foreach (var token in new[] { expiredSecret, contestedSecret, "enlace-que-no-existe", new string('a', 300), "" })
        {
            using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/account/email/confirm", new { token });
            var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.Equal("identity.email_change.invalid", problem.GetProperty("code").GetString());
            Assert.DoesNotContain(contested.Email, await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }

        var row = await AccountQa.ReadUserAsync(host, ana.Id);
        Assert.Equal(ana.Email, row.Email);
        Assert.Equal(HttpStatusCode.OK, await QaSupport.StatusOfAsync(client, HttpMethod.Get, "/api/auth/me")); // la sesión sigue abierta
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task Invalid_new_addresses_and_unknown_fields_are_rejected()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        foreach (var address in new[] { "no-es-un-correo", "", "a@b", ana.Email, ana.Email.ToUpperInvariant() })
        {
            using var response = await RequestAsync(client, address, AccountQa.Password);
            var problem = await QaSupport.AssertProblemAsync(response, HttpStatusCode.BadRequest);
            Assert.True(problem.GetProperty("errors").TryGetProperty("newEmail", out _), $"Falta el error de newEmail para «{address}».");
        }

        using var extra = await QaSupport.SendAsync(
            client, HttpMethod.Post, "/api/auth/account/email",
            new { newEmail = NewAddress(), currentPassword = AccountQa.Password, userId = Guid.NewGuid() });
        await QaSupport.AssertProblemAsync(extra, HttpStatusCode.BadRequest);
        Assert.Equal(0, await CountTokensAsync(host, ana.Id));
        await mail.ExpectTotalAsync(0);
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task Google_only_and_owner_accounts_cannot_change_their_email_here()
    {
        var mail = new AccountQa.CapturingEmailSender();
        using var host = AccountQa.CreateHost(_factory, mail);
        var google = await AccountQa.CreateUserAsync(host, "Con Google");
        var owner = await AccountQa.CreateUserAsync(host, "Propietaria", roleName: "Owner/Superuser");
        using var googleClient = QaSupport.NewClient(host);
        using var ownerClient = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(googleClient, google.Email, AccountQa.Password);
        await QaSupport.LoginAsync(ownerClient, owner.Email, AccountQa.Password);
        await AccountQa.MakeGoogleOnlyAsync(host, google.Id);

        using var googleRead = await QaSupport.SendAsync(googleClient, HttpMethod.Get, "/api/auth/account");
        using var googleAccount = JsonDocument.Parse(await googleRead.Content.ReadAsStringAsync());
        Assert.False(googleAccount.RootElement.GetProperty("emailChange").GetProperty("available").GetBoolean());
        Assert.Equal("google", googleAccount.RootElement.GetProperty("emailChange").GetProperty("reason").GetString());
        using var googleTry = await RequestAsync(googleClient, NewAddress(), AccountQa.Password);
        var googleProblem = await QaSupport.AssertProblemAsync(googleTry, HttpStatusCode.Forbidden);
        Assert.Equal("identity.email_change.google_managed", googleProblem.GetProperty("code").GetString());

        using var ownerRead = await QaSupport.SendAsync(ownerClient, HttpMethod.Get, "/api/auth/account");
        using var ownerAccount = JsonDocument.Parse(await ownerRead.Content.ReadAsStringAsync());
        Assert.Equal("reserved", ownerAccount.RootElement.GetProperty("emailChange").GetProperty("reason").GetString());
        using var ownerTry = await RequestAsync(ownerClient, NewAddress(), AccountQa.Password);
        var ownerProblem = await QaSupport.AssertProblemAsync(ownerTry, HttpStatusCode.Forbidden);
        Assert.Equal("identity.email_change.reserved", ownerProblem.GetProperty("code").GetString());

        Assert.Equal(0, await CountTokensAsync(host, google.Id) + await CountTokensAsync(host, owner.Id));
        await mail.ExpectTotalAsync(0);
    }

    [Trait("RequirementId", "F0-S402")]
    [RequiresPostgresFact]
    public async Task Without_an_email_provider_the_change_is_unavailable_and_says_so()
    {
        using var host = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Provider"] = "None" })));
        _ = host.Server;
        var ana = await AccountQa.CreateUserAsync(host, "Ana");
        using var client = QaSupport.NewClient(host);
        await QaSupport.LoginAsync(client, ana.Email, AccountQa.Password);

        using var read = await QaSupport.SendAsync(client, HttpMethod.Get, "/api/auth/account");
        using var account = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.False(account.RootElement.GetProperty("emailChange").GetProperty("available").GetBoolean());
        Assert.Equal("mail_unavailable", account.RootElement.GetProperty("emailChange").GetProperty("reason").GetString());

        using var request = await RequestAsync(client, NewAddress(), AccountQa.Password);
        await QaSupport.AssertProblemAsync(request, HttpStatusCode.Forbidden);
        using var confirm = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/account/email/confirm", new { token = "cualquiera" });
        await QaSupport.AssertProblemAsync(confirm, HttpStatusCode.Forbidden);
        Assert.Equal(ana.Email, (await AccountQa.ReadUserAsync(host, ana.Id)).Email);
    }

    // ---------------------------------------------------------------- apoyo

    private static string NewAddress() => $"nuevo.{Guid.NewGuid().ToString("N")[..10]}@pastel.test";

    private static Task<HttpResponseMessage> RequestAsync(HttpClient client, string newEmail, string? currentPassword) =>
        QaSupport.SendAsync(client, HttpMethod.Post, "/api/auth/account/email", new { newEmail, currentPassword });

    [GeneratedRegex(@"https?://\S*cuenta/correo#(?<secret>[A-Za-z0-9_-]+)")]
    private static partial Regex LinkPattern();

    private static string SecretFrom(EmailMessage message)
    {
        var match = LinkPattern().Match(message.TextBody);
        Assert.True(match.Success, "El correo no trae el enlace de confirmación.");
        return match.Groups["secret"].Value;
    }

    private static async Task<int> CountTokensAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.EmailChangeTokens.CountAsync(token => token.UserId == userId);
    }

    private static async Task<int> CountTokensWithSecretAsync(WebApplicationFactory<global::Program> host, string secret)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.EmailChangeTokens.CountAsync(token => token.TokenHash == secret);
    }

    private static async Task<int> CountUnrevokedRefreshTokensAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.RefreshTokens.CountAsync(token => token.UserId == userId && token.RevokedAt == null);
    }

    /// <summary>Retrasa 2 minutos la creación de las solicitudes para saltar el enfriamiento de 60 s sin esperar.</summary>
    private static async Task ExpireCooldownAsync(WebApplicationFactory<global::Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var past = DateTimeOffset.UtcNow.AddMinutes(-2);
        await db.EmailChangeTokens.Where(token => token.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.CreatedAt, past));
    }

    private static async Task SetExpiryAsync(WebApplicationFactory<global::Program> host, Guid userId, DateTimeOffset expiresAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.EmailChangeTokens.Where(token => token.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.ExpiresAt, expiresAt));
    }

    /// <summary>Simula que otra cuenta ya tiene la dirección cuando se confirma: apunta el enlace vigente a una dirección existente.</summary>
    private static async Task MoveTokenAddressAsync(WebApplicationFactory<global::Program> host, string secret, string address)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hash = TokenSecrets.Hash(secret);
        var normalized = address.ToUpperInvariant();
        await db.EmailChangeTokens.Where(token => token.TokenHash == hash)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.NewEmail, address).SetProperty(token => token.NewNormalizedEmail, normalized));
    }
}
