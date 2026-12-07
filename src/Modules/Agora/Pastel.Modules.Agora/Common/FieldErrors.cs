using Pastel.SharedKernel;

namespace Pastel.Modules.Agora.Common;

/// <summary>Acumula errores por campo para devolver un único <c>problem+json</c> de validación (400).</summary>
internal sealed class FieldErrors
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public bool Any => _errors.Count > 0;

    /// <summary>¿Ya hay un error en este campo? Evita decir dos veces lo mismo.</summary>
    public bool Has(string field) => _errors.ContainsKey(field);

    public FieldErrors Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list))
        {
            _errors[field] = list = [];
        }

        list.Add(message);
        return this;
    }

    /// <summary>Copia de los errores por campo (para devolverlos dentro de otra respuesta, como el resultado de una importación).</summary>
    public IReadOnlyDictionary<string, string[]> ToDictionary() => _errors.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.Ordinal);

    public Error ToError(string code, string message = "Revise los datos e intente de nuevo.") =>
        Error.Validation(code, message, _errors.ToDictionary(x => x.Key, x => x.Value.ToArray()));
}
