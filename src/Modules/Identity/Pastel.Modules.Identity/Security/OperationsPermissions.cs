using Pastel.Platform.Modules;

namespace Pastel.Modules.Identity.Security;

/// <summary>
/// Permisos de operación de la plataforma (pantallas «Respaldos» y «Almacenamiento» de Workspace). Son de plataforma
/// (<c>platform.*</c>) y de uso exclusivo del Owner/Superuser: <c>CatalogSyncTask</c> los retira de cualquier otro rol o
/// excepción y <c>PrivilegeGuard</c> rechaza concederlos, aunque el propio Owner lo intente. Denegar por defecto.
/// </summary>
internal static class OperationsPermissions
{
    /// <summary>Ver el estado, el historial y la configuración de los respaldos.</summary>
    public const string BackupsRead = "platform.backups.read";

    /// <summary>Cambiar la frecuencia, la hora y la retención, y pedir un respaldo inmediato.</summary>
    public const string BackupsManage = "platform.backups.manage";

    /// <summary>Ver cuánto ocupa la base y cada esquema (solo lectura del catálogo de PostgreSQL).</summary>
    public const string StorageRead = "platform.storage.read";

    public static readonly string[] OwnerOnly = [BackupsRead, BackupsManage, StorageRead];

    public static bool IsOwnerOnly(string code) => Array.IndexOf(OwnerOnly, code) >= 0;

    public static IReadOnlyList<PermissionInfo> Catalog { get; } =
    [
        new(BackupsRead, "Ver respaldos", "Consultar el estado, el historial y la configuración de los respaldos de la base. Reservado al propietario."),
        new(BackupsManage, "Administrar respaldos", "Cambiar la frecuencia, la hora y la retención de los respaldos y pedir uno inmediato. Reservado al propietario."),
        new(StorageRead, "Ver almacenamiento", "Consultar cuánto ocupan la base de datos y cada aplicación. Reservado al propietario."),
    ];
}
