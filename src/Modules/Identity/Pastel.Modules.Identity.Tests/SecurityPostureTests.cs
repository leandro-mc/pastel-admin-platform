using Xunit;
using Pastel.Modules.Identity.Security.Posture;

namespace Pastel.Modules.Identity.Tests;

/// <summary>Cada verificación de postura es una función pura de sus hechos: se prueba con una tabla de casos (id, cambio, resultado y gravedad esperados).</summary>
public sealed class SecurityPostureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    private static PostureInput Production() => new() { Now = Now, IsProduction = true, IsLocalEnvironment = false };

    private static PostureInput Development() => new() { Now = Now, IsProduction = false, IsLocalEnvironment = true };

    private static PostureInput Staging() => new() { Now = Now, IsProduction = false, IsLocalEnvironment = false };

    private static PostureCheck Check(PostureInput input, string id) =>
        SecurityPosture.Evaluate(input).Single(c => c.Id == id);

    public static TheoryData<string, object, int, int> Cases() => new Rows()
    {
        // https
        { "https", Production() with { RequestIsHttps = false }, PostureOutcome.Attention, PostureSeverity.High },
        { "https", Production() with { RequestIsHttps = true }, PostureOutcome.Ok, null },
        { "https", Development() with { RequestIsHttps = false }, PostureOutcome.Info, null },

        // public-base-url
        { "public-base-url", Production(), PostureOutcome.Attention, PostureSeverity.Medium },
        { "public-base-url", Production() with { PublicBaseUrlConfigured = true, PublicBaseUrlIsHttps = false }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "public-base-url", Production() with { PublicBaseUrlConfigured = true, PublicBaseUrlIsHttps = true }, PostureOutcome.Ok, null },
        { "public-base-url", Development(), PostureOutcome.Info, null },

        // allowed-hosts
        { "allowed-hosts", Production() with { AllowedHostsRestricted = false }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "allowed-hosts", Production() with { AllowedHostsRestricted = true }, PostureOutcome.Ok, null },
        { "allowed-hosts", Development() with { AllowedHostsRestricted = false }, PostureOutcome.Info, null },

        // edge-secret (informativo: depende del despliegue)
        { "edge-secret", Production() with { EdgeSecretConfigured = true }, PostureOutcome.Ok, null },
        { "edge-secret", Production() with { EdgeSecretConfigured = false }, PostureOutcome.Info, null },

        // jwt-key
        { "jwt-key", Production() with { JwtKeyStrong = false }, PostureOutcome.Attention, PostureSeverity.Critical },
        { "jwt-key", Development() with { JwtKeyStrong = false }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "jwt-key", Production() with { JwtKeyStrong = true }, PostureOutcome.Ok, null },

        // jwt-rotation
        { "jwt-rotation", Production() with { JwtPreviousKeyConfigured = true }, PostureOutcome.Attention, PostureSeverity.Low },
        { "jwt-rotation", Production() with { JwtPreviousKeyConfigured = false }, PostureOutcome.Ok, null },

        // bootstrap-password
        { "bootstrap-password", Production() with { BootstrapStillTemporary = true }, PostureOutcome.Attention, PostureSeverity.Critical },
        { "bootstrap-password", Staging() with { BootstrapStillTemporary = true }, PostureOutcome.Attention, PostureSeverity.High },
        { "bootstrap-password", Production() with { BootstrapStillTemporary = false }, PostureOutcome.Ok, null },
        { "bootstrap-password", Production() with { BootstrapAccountExists = false }, PostureOutcome.Info, null },

        // bootstrap-email
        { "bootstrap-email", Production() with { BootstrapEmailIsExample = true }, PostureOutcome.Attention, PostureSeverity.High },
        { "bootstrap-email", Development() with { BootstrapEmailIsExample = true }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "bootstrap-email", Production() with { BootstrapEmailIsExample = false }, PostureOutcome.Ok, null },

        // test-accounts
        { "test-accounts", Production() with { ActiveTestFixtureAccounts = 2 }, PostureOutcome.Attention, PostureSeverity.Critical },
        { "test-accounts", Production() with { TestingSeedEnabled = true }, PostureOutcome.Attention, PostureSeverity.Critical },
        { "test-accounts", Staging() with { ActiveTestFixtureAccounts = 1 }, PostureOutcome.Attention, PostureSeverity.High },
        { "test-accounts", Development() with { ActiveTestFixtureAccounts = 3, TestingSeedEnabled = true }, PostureOutcome.Info, null },
        { "test-accounts", Production(), PostureOutcome.Ok, null },

        // owners
        { "owners", Production() with { ActiveOwners = 0 }, PostureOutcome.Attention, PostureSeverity.High },
        { "owners", Production() with { ActiveOwners = 1 }, PostureOutcome.Ok, null },
        { "owners", Production() with { ActiveOwners = 2 }, PostureOutcome.Attention, PostureSeverity.Medium },

        // administrators (límite recomendado: 5)
        { "administrators", Production() with { ActiveAdministrators = SecurityPosture.MaxRecommendedAdministrators }, PostureOutcome.Ok, null },
        { "administrators", Production() with { ActiveAdministrators = SecurityPosture.MaxRecommendedAdministrators + 1 }, PostureOutcome.Attention, PostureSeverity.Medium },

        // privileged-inactive
        { "privileged-inactive", Production() with { PrivilegedTotal = 3, PrivilegedInactive = 0 }, PostureOutcome.Ok, null },
        { "privileged-inactive", Production() with { PrivilegedTotal = 3, PrivilegedInactive = 1 }, PostureOutcome.Attention, PostureSeverity.Medium },

        // direct-grants
        { "direct-grants", Production() with { DirectAdminGrants = 0 }, PostureOutcome.Ok, null },
        { "direct-grants", Production() with { DirectAdminGrants = 2 }, PostureOutcome.Attention, PostureSeverity.Low },

        // google-signup
        { "google-signup", Production() with { GoogleEnabled = false, GoogleSignUpOpen = true }, PostureOutcome.Ok, null },
        { "google-signup", Production() with { GoogleEnabled = true, GoogleSignUpOpen = false }, PostureOutcome.Ok, null },
        { "google-signup", Production() with { GoogleEnabled = true, GoogleSignUpOpen = true }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "google-signup", Development() with { GoogleEnabled = true, GoogleSignUpOpen = true }, PostureOutcome.Info, null },

        // self-registration
        { "self-registration", Production() with { SelfRegistrationOpen = false }, PostureOutcome.Ok, null },
        { "self-registration", Production() with { SelfRegistrationOpen = true, LocalLoginEnabled = false }, PostureOutcome.Ok, null },
        { "self-registration", Production() with { SelfRegistrationOpen = true }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "self-registration", Development() with { SelfRegistrationOpen = true }, PostureOutcome.Info, null },

        // email
        { "email", Production() with { EmailProvider = "Brevo" }, PostureOutcome.Ok, null },
        { "email", Production() with { EmailProvider = "None" }, PostureOutcome.Info, null },
        { "email", Development() with { EmailProvider = "Log" }, PostureOutcome.Info, null },

        // refresh-reuse
        { "refresh-reuse", Production() with { RefreshReuseLast7Days = 0 }, PostureOutcome.Ok, null },
        { "refresh-reuse", Production() with { RefreshReuseLast7Days = 1 }, PostureOutcome.Attention, PostureSeverity.High },

        // failed-logins (umbrales 10 y 50 en 24 h)
        { "failed-logins", Production() with { FailedLoginsLast24Hours = SecurityPosture.FailedLoginsMedium - 1 }, PostureOutcome.Ok, null },
        { "failed-logins", Production() with { FailedLoginsLast24Hours = SecurityPosture.FailedLoginsMedium }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "failed-logins", Production() with { FailedLoginsLast24Hours = SecurityPosture.FailedLoginsHigh - 1 }, PostureOutcome.Attention, PostureSeverity.Medium },
        { "failed-logins", Production() with { FailedLoginsLast24Hours = SecurityPosture.FailedLoginsHigh }, PostureOutcome.Attention, PostureSeverity.High },

        // privilege-denied
        { "privilege-denied", Production() with { PrivilegeDeniedLast7Days = 0 }, PostureOutcome.Ok, null },
        { "privilege-denied", Production() with { PrivilegeDeniedLast7Days = 4 }, PostureOutcome.Attention, PostureSeverity.Medium },

        // agents-stale / agents-delete
        { "agents-stale", Production() with { AgentGrantsStale = 0 }, PostureOutcome.Ok, null },
        { "agents-stale", Production() with { AgentGrantsStale = 2 }, PostureOutcome.Attention, PostureSeverity.Low },
        { "agents-delete", Production() with { AgentGrantsWithDelete = 0 }, PostureOutcome.Ok, null },
        { "agents-delete", Production() with { AgentGrantsWithDelete = 1 }, PostureOutcome.Attention, PostureSeverity.Medium },

        // audit-retention (mínimo recomendado: 90 días)
        { "audit-retention", Production() with { AuditRetentionDays = SecurityPosture.MinRecommendedAuditRetentionDays - 1 }, PostureOutcome.Attention, PostureSeverity.Low },
        { "audit-retention", Production() with { AuditRetentionDays = SecurityPosture.MinRecommendedAuditRetentionDays }, PostureOutcome.Ok, null },
    };

    // Los tipos de postura son internos del módulo: las filas viajan como object/int para que el método de prueba siga siendo público.
    private sealed class Rows : TheoryData<string, object, int, int>
    {
        public void Add(string id, PostureInput input, PostureOutcome outcome, PostureSeverity? severity) =>
            Add(id, input, (int)outcome, severity is { } s ? (int)s : -1);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EachCheckReportsTheExpectedOutcomeAndSeverity(string id, object input, int outcome, int severity)
    {
        var check = Check((PostureInput)input, id);

        Assert.Equal((PostureOutcome)outcome, check.Outcome);
        if (severity >= 0)
        {
            Assert.Equal((PostureSeverity)severity, check.Severity);
        }
    }

    [Fact]
    public void EveryCheckAppearsOnceAndHasText()
    {
        var checks = SecurityPosture.Evaluate(Production());

        Assert.Equal(checks.Count, checks.Select(c => c.Id).Distinct().Count());
        Assert.All(checks, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Title));
            Assert.False(string.IsNullOrWhiteSpace(c.Detail));
            Assert.False(string.IsNullOrWhiteSpace(c.Area));
        });
    }

    [Fact]
    public void EveryCheckThatNeedsAttentionRecommendsAnAction()
    {
        // El peor caso posible: todo lo que puede fallar, falla.
        var worst = Production() with
        {
            RequestIsHttps = false,
            JwtKeyStrong = false,
            JwtPreviousKeyConfigured = true,
            BootstrapStillTemporary = true,
            BootstrapEmailIsExample = true,
            ActiveTestFixtureAccounts = 1,
            ActiveOwners = 0,
            ActiveAdministrators = 9,
            PrivilegedTotal = 4,
            PrivilegedInactive = 2,
            DirectAdminGrants = 3,
            GoogleEnabled = true,
            GoogleSignUpOpen = true,
            SelfRegistrationOpen = true,
            RefreshReuseLast7Days = 2,
            FailedLoginsLast24Hours = 80,
            PrivilegeDeniedLast7Days = 3,
            AgentGrantsStale = 1,
            AgentGrantsWithDelete = 1,
            AuditRetentionDays = 30,
        };

        var attention = SecurityPosture.Evaluate(worst).Where(c => c.Outcome == PostureOutcome.Attention).ToArray();

        Assert.True(attention.Length >= 18);
        Assert.All(attention, c => Assert.False(string.IsNullOrWhiteSpace(c.Action), $"{c.Id} no recomienda una acción"));
    }

    [Fact]
    public void ChecksNeverEchoTheValuesOfSecrets()
    {
        // La clave y el correo de arranque no forman parte de los hechos: las verificaciones solo ven banderas.
        var input = Production() with { JwtKeyStrong = false, BootstrapEmailIsExample = true, BootstrapStillTemporary = true };

        var text = string.Join(' ', SecurityPosture.Evaluate(input).SelectMany(c => new[] { c.Title, c.Detail, c.Action }));

        Assert.DoesNotContain("admin@pastel.local", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LOCAL-ONLY", text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("*", false)]
    [InlineData("pastel.ejemplo.com;*", false)]
    [InlineData("localhost;127.0.0.1", true)]
    [InlineData("pastel.ejemplo.com", true)]
    public void AllowedHostsAreRestrictedOnlyWithoutAWildcard(string? value, bool expected) =>
        Assert.Equal(expected, PostureService.HostsRestricted(value));
}
