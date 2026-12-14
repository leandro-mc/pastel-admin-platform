using Pastel.Platform.Modules;

namespace Pastel.Modules.Asistente;

/// <summary>
/// Permisos del Asistente (<c>docs/modules/ASISTENTE.md</c>). Hay uno solo: lo que el asistente puede hacer en las demás apps lo
/// deciden los permisos que la persona ya tiene en ellas, calculados en cada llamada; este solo habilita el chat y su configuración.
/// </summary>
internal static class AsistentePermissions
{
    public const string Code = "asistente";
    public const string Access = "asistente.access";

    public static IReadOnlyList<PermissionGroup> Groups { get; } =
    [
        new(Code, "Asistente", 260,
        [
            new(Access, "Usar el Asistente", "Chatear con el asistente de IA y configurar su proveedor y su clave."),
        ]),
    ];
}
