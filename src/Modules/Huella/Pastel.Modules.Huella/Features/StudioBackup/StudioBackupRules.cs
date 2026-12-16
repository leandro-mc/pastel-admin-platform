using System.Text.Json;
using System.Text.Json.Nodes;
using Pastel.Modules.Huella.Domain;
using Pastel.SharedKernel;

namespace Pastel.Modules.Huella.Features.StudioBackup;

/// <summary>
/// Reglas puras del respaldo de ofertas y documentos (sin base de datos, con prueba): qué documento se acepta, cómo se
/// reconcilian los ids del archivo con los que ya hay (se agrega lo nuevo, se actualiza lo que está en ambos y no se toca
/// lo que el archivo no trae) y cómo se limpia el JSON de cada documento antes de guardarlo.
/// </summary>
internal static class StudioBackupRules
{
    public const string FormatName = "pastel-huella-studio";
    public const int CurrentVersion = 1;

    // Topes técnicos del JSON de un documento (CV, carta, correo, reporte): muy por encima de cualquier uso real.
    public const int MaxJsonChars = 250_000;
    public const int MaxStringChars = 6_000;
    public const int MaxArrayItems = 300;
    public const int MaxDepth = 12;
    public const int MaxNodes = 20_000;

    /// <summary>Cuántos problemas se listan como máximo (el resto se resume): evita respuestas enormes con un archivo dañado.</summary>
    public const int MaxListedProblems = 50;

    /// <summary>Comprueba el sobre del documento. Devuelve el error, o <c>null</c> si se puede intentar importar.</summary>
    public static Error? CheckEnvelope(StudioBackupFile? file)
    {
        if (file is null || !string.Equals(file.Format, FormatName, StringComparison.Ordinal))
        {
            return HuellaErrors.StudioBackupNotRecognized;
        }

        if (file.Version is not { } version || version < 1)
        {
            return HuellaErrors.StudioBackupNotRecognized;
        }

        if (version > CurrentVersion)
        {
            return HuellaErrors.StudioBackupTooNew;
        }

        var hasSection = file.Offers is not null || file.CvVersions is not null || file.Letters is not null || file.Emails is not null || file.PublicContent is not null;
        return hasSection ? null : HuellaErrors.StudioBackupNotRecognized;
    }

    /// <summary>
    /// Qué id lleva una fila del archivo. <paramref name="owners"/> dice, de los ids del archivo que ya existen en esa tabla, a qué
    /// perfil pertenecen. Un id libre se conserva (se crea con ese mismo id); uno de este perfil se conserva y la fila se
    /// <b>actualiza</b> (<paramref name="exists"/>); uno de otro perfil, repetido o vacío recibe un id nuevo. Así importar nunca
    /// toca filas de otro perfil.
    /// </summary>
    public static Guid ResolveId(Guid? fileId, IReadOnlyDictionary<Guid, Guid> owners, Guid profileId, ISet<Guid> used, out bool exists)
    {
        exists = false;
        if (fileId is { } id && id != Guid.Empty && used.Add(id))
        {
            if (!owners.TryGetValue(id, out var owner))
            {
                return id;
            }

            if (owner == profileId)
            {
                exists = true;
                return id;
            }
        }

        return Guid.CreateVersion7();
    }

    /// <summary>
    /// Oferta a la que queda ligado un documento: la que quedó en el servidor para esa oferta del archivo, o la misma si ya existe
    /// en este perfil; si no está en ninguna parte, el documento queda suelto (<c>null</c>), igual que al borrar una oferta.
    /// </summary>
    public static Guid? MapOfferId(Guid? fileOfferId, IReadOnlyDictionary<Guid, Guid> fileToServer, IReadOnlySet<Guid> mineOnServer)
    {
        if (fileOfferId is not { } id || id == Guid.Empty)
        {
            return null;
        }

        if (fileToServer.TryGetValue(id, out var mapped))
        {
            return mapped;
        }

        return mineOnServer.Contains(id) ? id : null;
    }

    /// <summary>Fecha de una fila: la del archivo si es razonable; si falta, es anterior al año 2000 o está en el futuro, la de ahora.</summary>
    public static DateTimeOffset Stamp(DateTimeOffset? value, DateTimeOffset now) =>
        value is { } date && date.Year >= 2000 && date <= now.AddDays(1) ? date : now;

    /// <summary>
    /// Deja el JSON de un documento listo para guardar: objeto o lista, con tope de tamaño, profundidad y cantidad, y todo
    /// texto limpio (sin etiquetas con forma de HTML ni caracteres de control, como en cualquier edición). Devuelve <c>false</c> y
    /// el motivo si no se puede.
    /// </summary>
    public static bool TryCleanJson(JsonElement? element, out string json, out string? problem)
    {
        json = string.Empty;
        problem = null;
        if (element is null || element.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            problem = "Falta el contenido del documento (debe ser un objeto JSON).";
            return false;
        }

        var raw = element.Value.GetRawText();
        if (raw.Length > MaxJsonChars)
        {
            problem = $"El documento es demasiado grande (máximo {MaxJsonChars} caracteres).";
            return false;
        }

        var state = new CleanState();
        var clean = Clean(JsonNode.Parse(raw), 0, state);
        if (state.Problem is not null || clean is null)
        {
            problem = state.Problem ?? "El contenido del documento no es válido.";
            return false;
        }

        json = clean.ToJsonString();
        return true;
    }

    /// <summary>¿Dos JSON dicen lo mismo? (PostgreSQL reordena las claves de un <c>jsonb</c>; compararlos como texto daría falsas diferencias.)</summary>
    public static bool SameJson(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
        {
            return string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(b);
        }

        try
        {
            return JsonNode.DeepEquals(JsonNode.Parse(a), JsonNode.Parse(b));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private sealed class CleanState
    {
        public int Nodes { get; set; }

        public string? Problem { get; set; }
    }

    private static JsonNode? Clean(JsonNode? node, int depth, CleanState state)
    {
        if (state.Problem is not null || node is null)
        {
            return null;
        }

        if (depth > MaxDepth || ++state.Nodes > MaxNodes)
        {
            state.Problem = "El documento tiene demasiados niveles o elementos.";
            return null;
        }

        switch (node)
        {
            case JsonObject obj:
                {
                    var result = new JsonObject();
                    foreach (var (key, child) in obj)
                    {
                        result[key] = Clean(child, depth + 1, state);
                    }

                    return result;
                }

            case JsonArray array:
                {
                    if (array.Count > MaxArrayItems)
                    {
                        state.Problem = $"Una lista tiene demasiados elementos (máximo {MaxArrayItems}).";
                        return null;
                    }

                    var result = new JsonArray();
                    foreach (var item in array)
                    {
                        result.Add(Clean(item, depth + 1, state));
                    }

                    return result;
                }

            case JsonValue scalar when scalar.TryGetValue<string>(out var text):
                {
                    var clean = TextInput.Clean(text);
                    if (clean.Length > MaxStringChars)
                    {
                        state.Problem = $"Un texto supera el máximo de {MaxStringChars} caracteres.";
                        return null;
                    }

                    return JsonValue.Create(clean);
                }

            default:
                return node.DeepClone();
        }
    }
}
