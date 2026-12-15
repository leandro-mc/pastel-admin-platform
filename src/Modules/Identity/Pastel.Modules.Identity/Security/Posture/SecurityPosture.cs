namespace Pastel.Modules.Identity.Security.Posture;

internal enum PostureSeverity
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3,
}

internal enum PostureOutcome
{
    /// <summary>Cumple.</summary>
    Ok,

    /// <summary>No cumple: tiene una gravedad y una acción recomendada.</summary>
    Attention,

    /// <summary>Informativo: depende del tipo de despliegue o no aplica; no cuenta como falla.</summary>
    Info,
}

/// <summary>Destinos simbólicos de las verificaciones; la interfaz los traduce a su ruta. Así el servidor no conoce las rutas de la web.</summary>
internal static class PostureLinks
{
    public const string AccountPassword = "account.password";
    public const string Users = "users";
    public const string SecurityAccounts = "security.accounts";
    public const string SecurityAgents = "security.agents";
    public const string AuditSession = "audit.session";
    public const string AuditFailedLogins = "audit.failed-logins";
    public const string AuditPrivilege = "audit.privilege";
}

/// <summary>Una verificación calculada. Nunca lleva valores de configuración ni secretos: solo conclusiones.</summary>
internal sealed record PostureCheck(
    string Id,
    string Area,
    PostureOutcome Outcome,
    PostureSeverity Severity,
    string Title,
    string Detail,
    string? Action,
    string? Link);

/// <summary>
/// Hechos con los que se calculan las verificaciones. Son valores simples (cuentas, banderas, conteos): quien los reúne lee la
/// configuración y la base, y esta clase no toca ninguna de las dos, así que cada regla se prueba con una tabla de casos.
/// </summary>
internal sealed record PostureInput
{
    public required DateTimeOffset Now { get; init; }
    public required bool IsProduction { get; init; }

    /// <summary>Development o Testing: las cuentas y valores de ejemplo son esperables.</summary>
    public required bool IsLocalEnvironment { get; init; }

    // Conexión y configuración
    public bool RequestIsHttps { get; init; }
    public bool PublicBaseUrlConfigured { get; init; }
    public bool PublicBaseUrlIsHttps { get; init; }
    public bool AllowedHostsRestricted { get; init; }
    public bool EdgeSecretConfigured { get; init; }
    public bool JwtKeyStrong { get; init; } = true;
    public bool JwtPreviousKeyConfigured { get; init; }
    public bool BootstrapEmailIsExample { get; init; }
    public bool TestingSeedEnabled { get; init; }
    public bool GoogleEnabled { get; init; }
    public bool GoogleSignUpOpen { get; init; }
    public bool LocalLoginEnabled { get; init; } = true;
    public bool SelfRegistrationOpen { get; init; }
    public string EmailProvider { get; init; } = "None";
    public int AuditRetentionDays { get; init; } = 365;

    // Cuentas y accesos
    public int ActiveOwners { get; init; } = 1;
    public int ActiveAdministrators { get; init; } = 1;
    public bool BootstrapAccountExists { get; init; } = true;
    public bool BootstrapStillTemporary { get; init; }
    public int ActiveTestFixtureAccounts { get; init; }
    public int PrivilegedTotal { get; init; }
    public int PrivilegedInactive { get; init; }
    public int DirectAdminGrants { get; init; }

    // Señales recientes (de la auditoría)
    public int RefreshReuseLast7Days { get; init; }
    public int FailedLoginsLast24Hours { get; init; }
    public int PrivilegeDeniedLast7Days { get; init; }

    // Agentes de IA
    public int AgentGrantsStale { get; init; }
    public int AgentGrantsWithDelete { get; init; }
}

/// <summary>
/// Verificaciones de postura de seguridad de Workspace. Función pura: mismo <see cref="PostureInput"/>, mismo resultado.
/// Cada verificación dice qué se comprobó, por qué importa y qué hacer; las que dependen del tipo de despliegue (producción o local)
/// ajustan su gravedad en lugar de alarmar donde el valor es normal.
/// </summary>
internal static class SecurityPosture
{
    /// <summary>Más de estas cuentas administradoras activas se señalan: cada una es una vía de ataque con todos los permisos generales.</summary>
    public const int MaxRecommendedAdministrators = 5;

    /// <summary>Días sin renovar sesión para considerar inactiva a una cuenta con privilegios.</summary>
    public const int InactiveDays = 30;

    public const int MinRecommendedAuditRetentionDays = 90;
    public const int FailedLoginsMedium = 10;
    public const int FailedLoginsHigh = 50;

    private const string Connection = "Conexión y configuración";
    private const string Keys = "Claves y secretos";
    private const string Accounts = "Cuentas y privilegios";
    private const string Access = "Ingreso y registro";
    private const string Signals = "Señales recientes";
    private const string Agents = "Agentes de IA";
    private const string AuditArea = "Auditoría";

    public static IReadOnlyList<PostureCheck> Evaluate(PostureInput input)
    {
        List<PostureCheck> checks =
        [
            Https(input),
            PublicBaseUrl(input),
            AllowedHosts(input),
            EdgeSecret(input),
            JwtKey(input),
            JwtRotation(input),
            BootstrapPassword(input),
            BootstrapEmail(input),
            TestAccounts(input),
            Owners(input),
            Administrators(input),
            PrivilegedInactive(input),
            DirectGrants(input),
            GoogleSignUp(input),
            SelfRegistration(input),
            Email(input),
            RefreshReuse(input),
            FailedLogins(input),
            PrivilegeDenied(input),
            StaleAgents(input),
            DeleteAgents(input),
            Retention(input),
        ];
        return checks;
    }

    private static PostureCheck Ok(string id, string area, string title, string detail) =>
        new(id, area, PostureOutcome.Ok, PostureSeverity.Low, title, detail, null, null);

    private static PostureCheck Fail(string id, string area, PostureSeverity severity, string title, string detail, string action, string? link = null) =>
        new(id, area, PostureOutcome.Attention, severity, title, detail, action, link);

    private static PostureCheck Note(string id, string area, string title, string detail, string? action = null) =>
        new(id, area, PostureOutcome.Info, PostureSeverity.Low, title, detail, action, null);

    private static PostureCheck Https(PostureInput i)
    {
        const string title = "Conexión cifrada (HTTPS)";
        if (i.RequestIsHttps)
        {
            return Ok("https", Connection, title, "La API recibe esta conexión como HTTPS: las cookies seguras y HSTS se aplican.");
        }

        return i.IsProduction
            ? Fail("https", Connection, PostureSeverity.High, title,
                "La API recibe la conexión sin HTTPS. Sin eso HSTS no se envía y las cookies de sesión no viajan con seguridad.",
                "Revise que el proxy o balanceador envíe X-Forwarded-Proto: https y que su red figure en ReverseProxy:TrustedNetworks.")
            : Note("https", Connection, title, "Esta instalación recibe la conexión sin HTTPS. Es normal en una máquina de desarrollo; no lo es en un despliegue compartido.");
    }

    private static PostureCheck PublicBaseUrl(PostureInput i)
    {
        const string title = "Dirección pública (App:PublicBaseUrl)";
        if (i.PublicBaseUrlConfigured && i.PublicBaseUrlIsHttps)
        {
            return Ok("public-base-url", Connection, title, "La dirección pública está definida con HTTPS: los enlaces de recuperación, Google y agentes salen de ella.");
        }

        if (!i.IsProduction)
        {
            return Note("public-base-url", Connection, title, "Sin dirección pública con HTTPS. Es normal en desarrollo.");
        }

        return Fail("public-base-url", Connection, PostureSeverity.Medium, title,
            i.PublicBaseUrlConfigured
                ? "La dirección pública no usa HTTPS: los enlaces de recuperación de contraseña y el retorno de Google irían sin cifrar."
                : "No hay dirección pública definida: la recuperación de contraseña y el ingreso con Google no pueden armar sus enlaces con seguridad.",
            "Defina APP_PUBLIC_BASE_URL con la dirección https:// con la que la gente entra a Pastel.");
    }

    private static PostureCheck AllowedHosts(PostureInput i)
    {
        const string title = "Hosts permitidos (AllowedHosts)";
        if (i.AllowedHostsRestricted)
        {
            return Ok("allowed-hosts", Connection, title, "La API solo atiende los nombres de host configurados.");
        }

        return i.IsProduction
            ? Fail("allowed-hosts", Connection, PostureSeverity.Medium, title,
                "La API acepta cualquier nombre de host, lo que facilita ataques con la cabecera Host (enlaces envenenados, cachés).",
                "Defina AllowedHosts con el dominio público (por ejemplo, pastel.ejemplo.com) y los nombres internos que use el balanceador.")
            : Note("allowed-hosts", Connection, title, "La API acepta cualquier nombre de host. Es normal en desarrollo; en producción conviene restringirlo.");
    }

    private static PostureCheck EdgeSecret(PostureInput i) =>
        i.EdgeSecretConfigured
            ? Ok("edge-secret", Connection, "Secreto del borde público", "La API solo atiende /api si la petición trae el secreto del borde; no acepta peticiones directas al origen.")
            : Note("edge-secret", Connection, "Secreto del borde público",
                "No hay secreto de borde: la API atiende peticiones directas. Es lo habitual con Docker Compose y nginx; si hay un Worker o proxy público delante, configúrelo.",
                "Defina ReverseProxy:EdgeSecret (32 caracteres o más) si un proxy público protege el origen.");

    private static PostureCheck JwtKey(PostureInput i) =>
        i.JwtKeyStrong
            ? Ok("jwt-key", Keys, "Clave de firma de sesiones", "La clave de firma está configurada, tiene longitud suficiente y no es un valor de ejemplo.")
            : Fail("jwt-key", Keys, i.IsLocalEnvironment ? PostureSeverity.Medium : PostureSeverity.Critical, "Clave de firma de sesiones",
                "La clave de firma es un valor de ejemplo o muy corto. Quien lo conozca puede fabricar sesiones válidas; también protege las claves de IA guardadas.",
                "Genere una clave aleatoria de 32 bytes o más, guárdela en los secretos del entorno (JWT_SIGNING_KEY) y rote las sesiones.");

    private static PostureCheck JwtRotation(PostureInput i) =>
        i.JwtPreviousKeyConfigured
            ? Fail("jwt-rotation", Keys, PostureSeverity.Low, "Rotación de la clave de firma",
                "Sigue configurada la clave anterior. Solo debe estar mientras vencen los accesos emitidos con ella.",
                "Cuando pase la vida del acceso, retire JWT_PREVIOUS_SIGNING_KEY y su identificador.")
            : Ok("jwt-rotation", Keys, "Rotación de la clave de firma", "No hay una rotación de clave pendiente de cerrar.");

    private static PostureCheck BootstrapPassword(PostureInput i)
    {
        const string title = "Contraseña de la cuenta de arranque";
        if (!i.BootstrapAccountExists)
        {
            return Note("bootstrap-password", Accounts, title, "No existe la cuenta de arranque (acceso de emergencia). Si es lo esperado, asegúrese de tener otra cuenta propietaria.");
        }

        return i.BootstrapStillTemporary
            ? Fail("bootstrap-password", Accounts, i.IsProduction ? PostureSeverity.Critical : PostureSeverity.High, title,
                "La cuenta de arranque sigue con la contraseña temporal del entorno, que quien administra el despliegue puede leer.",
                "Ingrese con esa cuenta y cambie la contraseña de inmediato; después guarde la nueva en un gestor de contraseñas.",
                PostureLinks.AccountPassword)
            : Ok("bootstrap-password", Accounts, title, "La cuenta de arranque ya cambió su contraseña temporal.");
    }

    private static PostureCheck BootstrapEmail(PostureInput i) =>
        i.BootstrapEmailIsExample
            ? Fail("bootstrap-email", Accounts, i.IsProduction ? PostureSeverity.High : PostureSeverity.Medium, "Correo de la cuenta de arranque",
                "La cuenta de arranque usa el correo de ejemplo del proyecto, que cualquiera conoce.",
                "Configure BOOTSTRAP_ADMIN_EMAIL con un correo controlado por quien responde por la plataforma y cree esa cuenta.")
            : Ok("bootstrap-email", Accounts, "Correo de la cuenta de arranque", "El correo de la cuenta de arranque no es el de ejemplo.");

    private static PostureCheck TestAccounts(PostureInput i)
    {
        const string title = "Cuentas de prueba públicas";
        var present = i.TestingSeedEnabled || i.ActiveTestFixtureAccounts > 0;
        if (!present)
        {
            return Ok("test-accounts", Accounts, title, "No hay cuentas de prueba activas ni el sembrador de pruebas está encendido.");
        }

        if (i.IsLocalEnvironment)
        {
            return Note("test-accounts", Accounts, title, "Las cuentas de prueba están activas. Es lo esperado en desarrollo y pruebas; sus contraseñas son públicas.");
        }

        return Fail("test-accounts", Accounts, i.IsProduction ? PostureSeverity.Critical : PostureSeverity.High, title,
            i.ActiveTestFixtureAccounts > 0
                ? $"Hay {i.ActiveTestFixtureAccounts} cuenta(s) de prueba activa(s) con contraseñas publicadas en la documentación, una de ellas con privilegios."
                : "El sembrador de cuentas de prueba está encendido: crearía cuentas con contraseñas públicas.",
            "Apague TESTING_SEED_ENABLED y bloquee o elimine las cuentas de prueba desde Usuarios.",
            PostureLinks.Users);
    }

    private static PostureCheck Owners(PostureInput i)
    {
        const string title = "Cuentas propietarias";
        if (i.ActiveOwners == 0)
        {
            return Fail("owners", Accounts, PostureSeverity.High, title,
                "No hay ninguna cuenta propietaria activa: nadie puede conceder privilegios reservados ni recuperar la plataforma.",
                "Reinicie la API con la cuenta de arranque configurada para restaurar el rol de propietario.");
        }

        return i.ActiveOwners > 1
            ? Fail("owners", Accounts, PostureSeverity.Medium, title,
                $"Hay {i.ActiveOwners} cuentas propietarias activas. El diseño prevé una sola (la de arranque); las demás se crearon fuera de la administración.",
                "Revise quién tiene el rol Owner/Superuser y retire el que no corresponda.",
                PostureLinks.SecurityAccounts)
            : Ok("owners", Accounts, title, "Hay una sola cuenta propietaria activa.");
    }

    private static PostureCheck Administrators(PostureInput i) =>
        i.ActiveAdministrators > MaxRecommendedAdministrators
            ? Fail("administrators", Accounts, PostureSeverity.Medium, "Cuentas administradoras",
                $"Hay {i.ActiveAdministrators} cuentas con el rol Administrator (lo recomendable es {MaxRecommendedAdministrators} o menos). Cada una es una vía de acceso con todos los permisos generales.",
                "Quite el rol a quien no lo necesite y deles un rol con solo los permisos que usan.",
                PostureLinks.SecurityAccounts)
            : Ok("administrators", Accounts, "Cuentas administradoras", $"Hay {i.ActiveAdministrators} cuenta(s) con el rol Administrator, dentro de lo recomendable.");

    private static PostureCheck PrivilegedInactive(PostureInput i) =>
        i.PrivilegedInactive > 0
            ? Fail("privileged-inactive", Accounts, PostureSeverity.Medium, "Cuentas con privilegios sin actividad",
                $"{i.PrivilegedInactive} de {i.PrivilegedTotal} cuenta(s) con privilegios de administración no renuevan su sesión hace {InactiveDays} días o más. Una cuenta olvidada es un buen objetivo.",
                "Confirme con cada persona si sigue necesitando el acceso; si no, bloquee la cuenta o quítele el rol.",
                PostureLinks.SecurityAccounts)
            : Ok("privileged-inactive", Accounts, "Cuentas con privilegios sin actividad", "Todas las cuentas con privilegios tuvieron actividad en los últimos 30 días.");

    private static PostureCheck DirectGrants(PostureInput i) =>
        i.DirectAdminGrants > 0
            ? Fail("direct-grants", Accounts, PostureSeverity.Low, "Permisos de administración por excepción",
                $"{i.DirectAdminGrants} excepción(es) individual(es) conceden permisos de administración fuera de un rol. Son más difíciles de revisar que un rol.",
                "Reemplácelas por un rol con nombre claro, o retírelas si ya no hacen falta.",
                PostureLinks.SecurityAccounts)
            : Ok("direct-grants", Accounts, "Permisos de administración por excepción", "Ningún permiso de administración se concede por excepción individual.");

    private static PostureCheck GoogleSignUp(PostureInput i)
    {
        const string title = "Alta abierta con Google";
        if (!i.GoogleEnabled || !i.GoogleSignUpOpen)
        {
            return Ok("google-signup", Access, title, i.GoogleEnabled
                ? "El ingreso con Google solo entra a cuentas que ya existen."
                : "El ingreso con Google no está activo.");
        }

        return i.IsProduction
            ? Fail("google-signup", Access, PostureSeverity.Medium, title,
                "Cualquier persona con una cuenta de Google puede crear una cuenta en Pastel y activar las aplicaciones de activación propia.",
                "Si Pastel es de uso privado, defina AUTH_GOOGLE_ALLOW_SIGNUP=false y cree las cuentas desde Usuarios.")
            : Note("google-signup", Access, title, "El alta con Google está abierta. Revise si es lo deseado antes de publicar.");
    }

    private static PostureCheck SelfRegistration(PostureInput i)
    {
        const string title = "Registro con contraseña";
        if (!i.LocalLoginEnabled || !i.SelfRegistrationOpen)
        {
            return Ok("self-registration", Access, title, "El registro con contraseña está cerrado: las cuentas las crea administración o Google.");
        }

        return i.IsProduction
            ? Fail("self-registration", Access, PostureSeverity.Medium, title,
                "Cualquiera puede registrarse con correo y contraseña, sin confirmación de correo.",
                "Si Pastel es de uso privado, defina AUTH_LOCAL_SELFREGISTRATIONENABLED=false.")
            : Note("self-registration", Access, title, "El registro con contraseña está abierto. Revise si es lo deseado antes de publicar.");
    }

    private static PostureCheck Email(PostureInput i)
    {
        const string title = "Correo saliente y recuperación de contraseña";
        if (string.Equals(i.EmailProvider, "Brevo", StringComparison.OrdinalIgnoreCase))
        {
            return Ok("email", Access, title, "Hay un proveedor de correo real: las personas pueden recuperar su contraseña por sí mismas.");
        }

        return string.Equals(i.EmailProvider, "Log", StringComparison.OrdinalIgnoreCase)
            ? Note("email", Access, title, "El correo solo se escribe en el registro técnico (modo de desarrollo): los enlaces de recuperación quedan a la vista de quien lea el registro.")
            : Note("email", Access, title, "No hay proveedor de correo: la recuperación de contraseña está apagada y quien administra debe restablecerlas a mano.");
    }

    private static PostureCheck RefreshReuse(PostureInput i) =>
        i.RefreshReuseLast7Days > 0
            ? Fail("refresh-reuse", Signals, PostureSeverity.High, "Reutilización de sesiones",
                $"En los últimos 7 días se detectaron {i.RefreshReuseLast7Days} caso(s) de reutilización de una sesión ya renovada, señal de un posible robo de sesión.",
                "Revise en la auditoría a qué cuentas afectó, cierre sus sesiones y pídales cambiar la contraseña.",
                PostureLinks.AuditSession)
            : Ok("refresh-reuse", Signals, "Reutilización de sesiones", "No se detectó reutilización de sesiones en los últimos 7 días.");

    private static PostureCheck FailedLogins(PostureInput i)
    {
        const string title = "Intentos de ingreso fallidos";
        if (i.FailedLoginsLast24Hours >= FailedLoginsHigh)
        {
            return Fail("failed-logins", Signals, PostureSeverity.High, title,
                $"{i.FailedLoginsLast24Hours} intentos fallidos en 24 horas: puede ser un ataque de fuerza bruta o de relleno de credenciales.",
                "Revise las direcciones de origen en la auditoría y bloquéelas en el borde; confirme que las cuentas afectadas tengan contraseñas robustas.",
                PostureLinks.AuditFailedLogins);
        }

        return i.FailedLoginsLast24Hours >= FailedLoginsMedium
            ? Fail("failed-logins", Signals, PostureSeverity.Medium, title,
                $"{i.FailedLoginsLast24Hours} intentos fallidos en 24 horas, más de lo habitual.",
                "Revise en la auditoría si se concentran en una cuenta o en una dirección.",
                PostureLinks.AuditFailedLogins)
            : Ok("failed-logins", Signals, title, $"{i.FailedLoginsLast24Hours} intento(s) fallido(s) en 24 horas, dentro de lo normal.");
    }

    private static PostureCheck PrivilegeDenied(PostureInput i) =>
        i.PrivilegeDeniedLast7Days > 0
            ? Fail("privilege-denied", Signals, PostureSeverity.Medium, "Acciones denegadas por privilegios",
                $"En los últimos 7 días se denegaron {i.PrivilegeDeniedLast7Days} acción(es) administrativa(s) por exceder los privilegios de quien las pidió.",
                "Revise quién las intentó: puede ser un error de uso o un intento de escalar privilegios.",
                PostureLinks.AuditPrivilege)
            : Ok("privilege-denied", Signals, "Acciones denegadas por privilegios", "No hubo acciones administrativas denegadas por privilegios en los últimos 7 días.");

    private static PostureCheck StaleAgents(PostureInput i) =>
        i.AgentGrantsStale > 0
            ? Fail("agents-stale", Agents, PostureSeverity.Low, "Conexiones de agentes sin uso",
                $"{i.AgentGrantsStale} conexión(es) de agentes de IA siguen vigentes sin usarse hace 30 días o más.",
                "Revoque las que ya no se usan: cada una es un acceso a datos de una persona.",
                PostureLinks.SecurityAgents)
            : Ok("agents-stale", Agents, "Conexiones de agentes sin uso", "Todas las conexiones de agentes vigentes se usaron en los últimos 30 días.");

    private static PostureCheck DeleteAgents(PostureInput i) =>
        i.AgentGrantsWithDelete > 0
            ? Fail("agents-delete", Agents, PostureSeverity.Medium, "Agentes con permiso para eliminar",
                $"{i.AgentGrantsWithDelete} conexión(es) de agentes de IA pueden eliminar datos. Es el nivel más delicado y viene apagado de forma predeterminada.",
                "Confirme con cada persona que lo concedió a propósito; si no, revoque la conexión.",
                PostureLinks.SecurityAgents)
            : Ok("agents-delete", Agents, "Agentes con permiso para eliminar", "Ningún agente de IA conectado puede eliminar datos.");

    private static PostureCheck Retention(PostureInput i) =>
        i.AuditRetentionDays < MinRecommendedAuditRetentionDays
            ? Fail("audit-retention", AuditArea, PostureSeverity.Low, "Retención de la auditoría",
                $"La auditoría se conserva solo {i.AuditRetentionDays} días: un incidente descubierto tarde ya no dejaría rastro.",
                $"Suba Identity:Retention:AuditLogRetentionDays a {MinRecommendedAuditRetentionDays} o más, según lo que exijan sus obligaciones.")
            : Ok("audit-retention", AuditArea, "Retención de la auditoría", $"La auditoría se conserva {i.AuditRetentionDays} días.");
}
