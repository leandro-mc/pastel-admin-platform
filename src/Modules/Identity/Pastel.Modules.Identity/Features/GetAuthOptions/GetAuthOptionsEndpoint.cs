using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Features.ForgotPassword;
using Pastel.Modules.Identity.Features.MyApps;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.GetAuthOptions;

/// <summary>
/// GET /api/auth/options: configuración pública de acceso y política única de contraseñas.
/// <c>google</c> es true solo si el esquema Google está registrado (credenciales configuradas o proveedor de pruebas).
/// </summary>
internal static class GetAuthOptionsEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) =>
        auth.MapGet("/options", Handle)
            .AllowAnonymousExplicit()
            .RequireRateLimiting(PastelHostingExtensions.AuthRateLimit);

    private static async Task<IResult> Handle(
        IOptions<AuthOptions> options,
        IOptions<EmailOptions> email,
        IOptions<PublicBaseUrlOptions> publicBase,
        IAuthenticationSchemeProvider schemes,
        SelfServiceApps apps,
        CancellationToken cancellationToken)
    {
        var local = options.Value.Local;
        var google = await schemes.GetSchemeAsync(ExternalSchemes.Google) is not null;
        var registration = local.Enabled && local.SelfRegistrationEnabled;
        // Lo que el registro puede preguntar: lo incluido en toda cuenta y lo que se activa por cuenta propia.
        List<RegistrationApp> offered = [];
        if (registration)
        {
            offered.AddRange((await apps.IncludedAsync(cancellationToken)).Select(m => new RegistrationApp(m.Code, m.Name, Included: true)));
            offered.AddRange((await apps.AvailableAsync(cancellationToken)).Where(a => a.CanBeGranted)
                .Select(a => new RegistrationApp(a.Module.Code, a.Module.Name, Included: false)));
        }

        return Results.Ok(new AuthOptionsResponse(
            Google: google,
            LocalLogin: local.Enabled,
            LocalRegistration: registration,
            PasswordReset: PasswordResetLinks.IsAvailable(options.Value, email.Value, publicBase.Value),
            PasswordPolicy: new PasswordPolicyInfo(
                PasswordPolicy.MinLength,
                PasswordPolicy.MaxLength,
                PasswordPolicy.Description),
            Apps: offered));
    }
}

internal sealed record AuthOptionsResponse(
    bool Google,
    bool LocalLogin,
    bool LocalRegistration,
    bool PasswordReset,
    PasswordPolicyInfo PasswordPolicy,
    IReadOnlyList<RegistrationApp> Apps);

/// <summary>Aplicación que se muestra al registrarse; <c>Included</c> la tiene toda cuenta y no se puede desmarcar.</summary>
internal sealed record RegistrationApp(string Code, string Name, bool Included);

internal sealed record PasswordPolicyInfo(int MinLength, int MaxLength, string Description);
