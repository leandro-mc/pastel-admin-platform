using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Common;

/// <summary>Errores esperables de Identity. Códigos <c>identity.&lt;recurso&gt;.&lt;motivo&gt;</c>; mensajes en español de Costa Rica (trato de usted).</summary>
internal static class IdentityErrors
{
    // Acceso
    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "identity.login.invalid_credentials", "Correo o contraseña incorrectos, o cuenta no disponible.");

    public static readonly Error LocalLoginDisabled = Error.Forbidden(
        "identity.login.disabled", "El ingreso con contraseña no está disponible. Use otro método de acceso.");

    public static readonly Error RegistrationDisabled = Error.Forbidden(
        "identity.register.disabled", "El registro no está disponible. Solicite su cuenta a administración.");

    public static readonly Error RegistrationRejected = Error.Conflict(
        "identity.register.unavailable", "No se pudo crear la cuenta con esos datos.");

    public static readonly Error InvalidSession = Error.Unauthorized(
        "identity.session.invalid", "La sesión no es válida. Ingrese de nuevo.");

    public static readonly Error SessionExpired = Error.Unauthorized(
        "identity.session.expired", "La sesión expiró o dejó de ser válida. Ingrese de nuevo.");

    // Contraseñas
    public static Error CurrentPasswordIncorrect() => Error.Validation(
        "identity.password.current_incorrect", "La contraseña actual no es correcta.",
        new Dictionary<string, string[]> { ["currentPassword"] = ["La contraseña actual no es correcta."] });

    public static Error PasswordWeak(string field) => Error.Validation(
        "identity.password.weak", "La contraseña no cumple los requisitos de seguridad.",
        new Dictionary<string, string[]> { [field] = [PasswordPolicy.Description] });

    // Recuperación de contraseña
    public static readonly Error PasswordResetUnavailable = Error.Forbidden(
        "identity.password_reset.unavailable", "La recuperación de contraseña no está disponible. Comuníquese con administración.");

    public static readonly Error PasswordResetInvalid = Error.Validation(
        "identity.password_reset.invalid", "El enlace no es válido o ya venció. Solicite uno nuevo desde la pantalla de ingreso.");

    // Cambio de correo propio («Mi cuenta»)
    public static readonly Error EmailChangeUnavailable = Error.Forbidden(
        "identity.email_change.unavailable", "Cambiar el correo no está disponible ahora. Pida el cambio a administración.");

    public static readonly Error EmailChangeGoogleManaged = Error.Forbidden(
        "identity.email_change.google_managed", "Su cuenta ingresa con Google y su correo lo administra Google. Pida el cambio a administración.");

    public static readonly Error EmailChangeReserved = Error.Forbidden(
        "identity.email_change.reserved", "El correo de esta cuenta se define en la configuración del servidor y no se cambia desde aquí.");

    public static readonly Error EmailChangeInvalid = Error.Validation(
        "identity.email_change.invalid", "El enlace no es válido o ya venció. Pida el cambio de correo de nuevo desde Mi cuenta.");

    public static readonly Error ReauthLocked = Error.TooManyRequests(
        "identity.reauth.locked", "Demasiados intentos con la contraseña. Espere unos minutos e intente de nuevo.", 900);

    // Usuarios
    public static readonly Error UserNotFound = Error.NotFound("identity.user.not_found", "No se encontró la persona usuaria.");

    public static readonly Error EmailTaken = Error.Conflict(
        "identity.user.email_taken", "No se puede crear una cuenta con esos datos.");

    public static readonly Error LastActiveAdministrator = Error.Conflict(
        "identity.user.last_admin", "No se puede dejar la plataforma sin una persona administradora activa.");

    public static readonly Error OverridesNotForAdministrator = Error.Conflict(
        "identity.user.overrides_not_allowed", "Los permisos directos no aplican a una cuenta de administración. Modifique sus roles.");

    // Roles y permisos
    public static readonly Error RoleNotFound = Error.NotFound("identity.role.not_found", "No se encontró el rol.");

    public static readonly Error UnknownRoles = Error.Validation(
        "identity.role.unknown", "Uno o más roles no existen.",
        new Dictionary<string, string[]> { ["roleIds"] = ["Uno o más roles no existen."] });

    public static readonly Error UnknownPermissions = Error.Validation(
        "identity.permission.unknown", "Uno o más permisos no existen.",
        new Dictionary<string, string[]> { ["permissionIds"] = ["Uno o más permisos no existen."] });

    public static readonly Error RoleNameTaken = Error.Conflict(
        "identity.role.name_taken", "Ya existe un rol con ese nombre.",
        new Dictionary<string, string[]> { ["name"] = ["Ya existe un rol con ese nombre."] });

    public static readonly Error RoleRequiresPlatformPermission = Error.Validation(
        "identity.role.platform_scope_required", "Un rol de Workspace debe incluir al menos un permiso de configuración de plataforma.",
        new Dictionary<string, string[]> { ["permissionIds"] = ["Seleccione al menos un permiso settings.*. Los roles funcionales pertenecen a cada app."] });

    // Jerarquía de privilegios (S1): todas son 403
    public static readonly Error PrivilegeAdministratorRoleRequired = Error.Forbidden(
        "identity.privilege.escalation", "Solo una persona administradora puede asignar o quitar el rol Administrator.");

    public static readonly Error PrivilegeAdministratorAccountProtected = Error.Forbidden(
        "identity.privilege.administrator_account_protected", "Solo una persona administradora puede actuar sobre una cuenta de administración.");

    public static readonly Error PrivilegeOwnerAccountProtected = Error.Forbidden(
        "identity.privilege.owner_account_protected", "La cuenta del propietario está protegida y solo puede administrarla el propio Owner/Superuser.");

    public static readonly Error PrivilegeOwnerRoleProtected = Error.Forbidden(
        "identity.privilege.owner_role_protected", "El rol Owner/Superuser está reservado a la cuenta de arranque y no se puede asignar ni retirar desde la administración.");

    public static readonly Error PrivilegeOwnerPermissionRequired = Error.Forbidden(
        "identity.privilege.owner_permission_required", "Solo Owner/Superuser puede conceder este privilegio reservado de plataforma o de una aplicación.");

    public static readonly Error AppNotFound = Error.NotFound("identity.app.not_found", "No encontramos esa aplicación.");

    public static readonly Error AppActivationUnavailable = Error.Conflict(
        "identity.app.activation_unavailable", "Esta aplicación no se puede activar por cuenta propia. Pida acceso a quien administra Pastel.");

    public static readonly Error AppRoleNotInApp = Error.Validation(
        "identity.app.role_not_in_app", "Uno o más roles no pertenecen a esta aplicación.",
        new Dictionary<string, string[]> { ["roleIds"] = ["Elija solo roles de esta aplicación."] });

    public static readonly Error PrivilegeAppScopeRequired = Error.Forbidden(
        "identity.privilege.app_scope_required", "Los permisos funcionales de una aplicación se administran desde la configuración de esa aplicación, no desde Workspace.");

    public static readonly Error PrivilegeSelfAction = Error.Forbidden(
        "identity.privilege.self_action_not_allowed", "No puede realizar esta acción sobre su propia cuenta.");

    public static readonly Error PrivilegePermissionNotHeld = Error.Forbidden(
        "identity.privilege.permission_not_held", "No puede conceder permisos que usted no tiene.");

    public static readonly Error PrivilegeOwnRoleProtected = Error.Forbidden(
        "identity.privilege.own_role_protected", "No puede modificar un rol que usted mismo tiene.");

    public static readonly Error PrivilegeSystemRoleImmutable = Error.Forbidden(
        "identity.privilege.system_role_immutable", "Los roles de sistema no se pueden modificar.");

    public static readonly Error PrivilegeDeveloperModeIndividualOnly = Error.Forbidden(
        "identity.privilege.developer_mode_individual_only", "El modo desarrollador se concede a cuentas concretas, no a roles.");

    // Modo desarrollador
    public static readonly Error DeveloperAppNotFound = Error.NotFound(
        "identity.developer.app_not_found", "No se encontró la aplicación.");

    // Módulos
    public static readonly Error ModuleNotFound = Error.NotFound("identity.module.not_found", "No se encontró el módulo.");

    public static readonly Error SettingsModuleLocked = Error.Conflict(
        "identity.module.settings_locked", "El módulo de configuración del sistema no se puede desactivar.");
}
