using Pastel.Agents;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// Nombre en español de una herramienta para el chat («Crear una tarea»). El catálogo no trae uno: se toma el primer tramo de su
/// descripción (que ya está en español) y se pasa el verbo a infinitivo cuando se conoce. Un texto que no se pueda mejorar queda tal cual.
/// </summary>
internal static class ToolLabels
{
    private const int MaxChars = 60;

    private static readonly string[] Stops = [".", ":", ";", "(", "\n", "—", ","];

    private static readonly string[] Tails = [" y la ", " y lo ", " y las ", " y los ", " y le ", " y devuelve", " y deja", " y muestra", " y regresa", " y luego"];

    private static readonly Dictionary<string, string> Verbs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["crea"] = "Crear",
        ["lista"] = "Listar",
        ["elimina"] = "Eliminar",
        ["borra"] = "Borrar",
        ["registra"] = "Registrar",
        ["actualiza"] = "Actualizar",
        ["marca"] = "Marcar",
        ["busca"] = "Buscar",
        ["consulta"] = "Consultar",
        ["muestra"] = "Mostrar",
        ["reemplaza"] = "Reemplazar",
        ["publica"] = "Publicar",
        ["regenera"] = "Regenerar",
        ["cambia"] = "Cambiar",
        ["agrega"] = "Agregar",
        ["anota"] = "Anotar",
        ["asigna"] = "Asignar",
        ["cierra"] = "Cerrar",
        ["cancela"] = "Cancelar",
        ["genera"] = "Generar",
        ["importa"] = "Importar",
        ["exporta"] = "Exportar",
        ["guarda"] = "Guardar",
        ["edita"] = "Editar",
        ["archiva"] = "Archivar",
        ["quita"] = "Quitar",
        ["retira"] = "Retirar",
        ["renombra"] = "Renombrar",
        ["redacta"] = "Redactar",
        ["propone"] = "Proponer",
        ["pone"] = "Poner",
        ["mueve"] = "Mover",
        ["hace"] = "Hacer",
        ["descarga"] = "Descargar",
        ["deja"] = "Dejar",
        ["arma"] = "Armar",
        ["verifica"] = "Verificar",
        ["valida"] = "Validar",
        ["suma"] = "Sumar",
        ["sugiere"] = "Sugerir",
        ["saca"] = "Sacar",
        ["reabre"] = "Reabrir",
        ["reanuda"] = "Reanudar",
        ["olvida"] = "Olvidar",
        ["planea"] = "Planear",
        ["nombra"] = "Nombrar",
        ["obtiene"] = "Obtener",
        ["devuelve"] = "Devolver",
        ["revierte"] = "Revertir",
        ["deshace"] = "Deshacer",
        ["lee"] = "Leer",
        ["abre"] = "Abrir",
        ["activa"] = "Activar",
        ["resume"] = "Resumir",
        ["compara"] = "Comparar",
        ["calcula"] = "Calcular",
        ["prepara"] = "Preparar",
        ["aprueba"] = "Aprobar",
        ["rechaza"] = "Rechazar",
        ["vuelve"] = "Volver",
        ["pausa"] = "Pausar",
    };

    public static string For(AssistantToolInfo info) => FromDescription(info.Description, info.Name);

    public static string FromDescription(string? description, string fallbackName)
    {
        var text = (description ?? string.Empty).Trim();
        foreach (var stop in Stops)
        {
            var at = text.IndexOf(stop, StringComparison.Ordinal);
            if (at > 0)
            {
                text = text[..at];
            }
        }

        foreach (var tail in Tails)
        {
            var at = text.IndexOf(tail, StringComparison.OrdinalIgnoreCase);
            if (at > 0)
            {
                text = text[..at];
            }
        }

        text = text.Trim();
        if (text.Length == 0)
        {
            return fallbackName;
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words[0];
        if (first.Length > 1 && first.All(c => !char.IsLetter(c) || char.IsUpper(c)))
        {
            first = char.ToUpperInvariant(first[0]) + first[1..].ToLowerInvariant();
        }

        words[0] = Verbs.TryGetValue(first, out var infinitive) ? infinitive : first;
        var label = string.Join(' ', words);
        if (label.Length > MaxChars)
        {
            var cut = label.LastIndexOf(' ', MaxChars - 1);
            label = label[..(cut > 10 ? cut : MaxChars - 1)] + "…";
        }

        return char.ToUpperInvariant(label[0]) + label[1..];
    }
}
