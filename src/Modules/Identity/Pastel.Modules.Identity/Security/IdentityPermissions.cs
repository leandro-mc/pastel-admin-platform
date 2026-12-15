using Pastel.Platform.Modules;

namespace Pastel.Modules.Identity.Security;

/// <summary>Códigos de permiso de Identity. No se cambian los códigos existentes (los usan roles y excepciones guardados).</summary>
internal static class IdentityPermissions
{
    public const string DashboardView = "dashboard.view";

    public const string UsersRead = "settings.users.read";
    public const string UsersCreate = "settings.users.create";
    public const string UsersUpdate = "settings.users.update";
    public const string UsersLock = "settings.users.lock";
    public const string UsersResetPassword = "settings.users.reset_password";
    public const string RolesRead = "settings.roles.read";
    public const string RolesCreate = "settings.roles.create";
    public const string RolesUpdate = "settings.roles.update";
    public const string PermissionsRead = "settings.permissions.read";
    public const string ModulesRead = "settings.modules.read";
    public const string ModulesManage = "settings.modules.manage";
    public const string AuditRead = "settings.audit.read";

    /// <summary>Panel de administración: cifras agregadas y salud del sistema. Cada sección además exige su permiso de origen.</summary>
    public const string OverviewRead = "settings.overview.read";

    /// <summary>Seguridad: sesiones activas, clientes de agentes, cuentas con privilegios y verificaciones de postura.</summary>
    public const string SecurityRead = "settings.security.read";

    /// <summary>Seguridad: cerrar sesiones y revocar agentes de otras personas. No concede nada nuevo a nadie.</summary>
    public const string SecurityManage = "settings.security.manage";
    public const string WorkspaceAccess = "platform.workspace.access";
    public const string OwnerPrivilege = "platform.owner";

    /// <summary>Vista previa por rol (modo desarrollador). Solo cambia lo que muestra la interfaz; el servidor sigue autorizando con la sesión real.</summary>
    public const string DeveloperMode = "platform.developer.mode";

    public static IReadOnlyList<PermissionGroup> Groups { get; } =
    [
        new("dashboard", "Inicio", 0,
        [
            new(DashboardView, "Ver panel", "Ver el panel principal."),
        ]),
        new("settings", "Configuración", 100,
        [
            new(UsersRead, "Ver usuarios", "Consultar la lista y los detalles de usuarios."),
            new(UsersCreate, "Crear usuarios", "Crear cuentas desde administración."),
            new(UsersUpdate, "Actualizar usuarios", "Modificar la asignación de roles."),
            new(UsersLock, "Bloquear usuarios", "Bloquear o desbloquear cuentas."),
            new(UsersResetPassword, "Restablecer contraseñas", "Generar una contraseña temporal."),
            new(RolesRead, "Ver roles", "Consultar roles y permisos."),
            new(RolesCreate, "Crear roles", "Crear roles de la aplicación."),
            new(RolesUpdate, "Editar permisos", "Asignar permisos a roles."),
            new(PermissionsRead, "Ver permisos", "Consultar el catálogo de permisos."),
            new(ModulesRead, "Ver módulos", "Consultar los módulos registrados."),
            new(ModulesManage, "Administrar módulos", "Activar o desactivar módulos."),
            new(AuditRead, "Ver auditoría", "Consultar los eventos de auditoría administrativos."),
            new(OverviewRead, "Ver el panel", "Consultar el panel de administración: cifras agregadas y salud del sistema."),
            new(SecurityRead, "Ver seguridad", "Consultar sesiones activas, agentes de IA conectados, cuentas con privilegios y la postura de seguridad."),
            new(SecurityManage, "Gestionar seguridad", "Cerrar sesiones de otras personas y revocar agentes de IA conectados."),
        ]),
        new("platform", "Plataforma", 200,
        [
            new(WorkspaceAccess, "Acceder a Pastel Workspace", "Entrar al espacio de administración global de la plataforma."),
            new(DeveloperMode, "Modo desarrollador", "Previsualizar cada aplicación con los permisos de otro rol. Solo cambia lo que se muestra; la autorización real no cambia."),
            new(OwnerPrivilege, "Propietario y superusuario", "Privilegio reservado al rol Owner/Superuser; no se concede a administradores generales ni a roles de aplicaciones."),
            .. OperationsPermissions.Catalog,
        ]),
    ];
}
