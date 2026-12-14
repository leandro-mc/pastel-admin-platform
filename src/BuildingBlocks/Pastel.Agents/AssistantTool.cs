using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;

namespace Pastel.Agents;

/// <summary>Un parámetro que sale de los argumentos de la llamada (no de la inyección de dependencias), con su tipo para validarlo.</summary>
internal sealed record ToolParameter(string Name, bool Required, JsonTypeInfo TypeInfo);

/// <summary>Lo que no cuadra en unos argumentos: parámetros obligatorios ausentes y parámetros cuyo valor no se puede convertir a su tipo.</summary>
internal sealed record ArgumentProblems(IReadOnlyList<string> Missing, IReadOnlyList<string> Invalid)
{
    public static ArgumentProblems None { get; } = new([], []);

    public bool Any => Missing.Count > 0 || Invalid.Count > 0;

    /// <summary>Mensaje seguro para el modelo: solo nombra parámetros declarados por la herramienta, nunca valores recibidos.</summary>
    public string Describe(string tool)
    {
        var parts = new List<string>();
        if (Missing.Count > 0)
        {
            parts.Add((Missing.Count == 1 ? "falta el parámetro " : "faltan los parámetros ") + string.Join(", ", Missing.Select(n => $"«{n}»")));
        }

        if (Invalid.Count > 0)
        {
            parts.Add((Invalid.Count == 1 ? "el valor de " : "los valores de ") + string.Join(", ", Invalid.Select(n => $"«{n}»")) + " no es válido");
        }

        return $"Argumentos no válidos para «{tool}»: {string.Join("; ", parts)}. Corrígelos y vuelve a intentar.";
    }
}

/// <summary>Una herramienta lista para ejecutarse dentro del proceso: sus metadatos, su declaración y la función que la invoca.</summary>
internal sealed record AssistantTool(
    AssistantToolInfo Info,
    AgentToolAttribute Declaration,
    AgentModuleDefinition Module,
    AIFunction Function,
    IReadOnlyList<ToolParameter> Parameters)
{
    /// <summary>
    /// Comprueba los argumentos antes de ejecutar nada, para distinguir un error de quien llama (parámetros que faltan o con un valor
    /// que no cabe en su tipo) de un fallo de la herramienta. Los argumentos que la herramienta no declara se ignoran, como en MCP.
    /// </summary>
    public ArgumentProblems Check(JsonElement arguments)
    {
        List<string>? missing = null;
        List<string>? invalid = null;
        foreach (var parameter in Parameters)
        {
            if (!arguments.TryGetProperty(parameter.Name, out var value))
            {
                if (parameter.Required)
                {
                    (missing ??= []).Add(parameter.Name);
                }
            }
            else if (!Converts(value, parameter.TypeInfo))
            {
                (invalid ??= []).Add(parameter.Name);
            }
        }

        return missing is null && invalid is null ? ArgumentProblems.None : new ArgumentProblems(missing ?? [], invalid ?? []);
    }

    private static bool Converts(JsonElement value, JsonTypeInfo typeInfo)
    {
        try
        {
            _ = value.Deserialize(typeInfo);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }
}
