using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers.Http;

namespace Pastel.Modules.Asistente.Providers;

/// <summary>
/// Un proveedor de IA soportado: identidad, <c>HttpClient</c> con dirección fija, autenticación por cabecera, lista de modelos y cliente de chat.
/// La dirección base y las rutas son constantes del código; nada de la persona (clave, modelo) forma parte de la URL salvo el modelo de Gemini,
/// que <see cref="IChatProviderFactory.IsValidModel"/> restringe a letras, dígitos y <c>.-_</c>.
/// </summary>
internal abstract class ProviderDefinition
{
    public abstract string Id { get; }

    public abstract string Label { get; }

    public abstract string DefaultModel { get; }

    /// <summary>Nombre del <c>HttpClient</c> registrado con su <see cref="BaseAddress"/> fija.</summary>
    public string HttpClientName => "asistente-" + Id;

    public abstract Uri BaseAddress { get; }

    /// <summary>Agrega la clave en la cabecera del proveedor (nunca en la URL ni en el cuerpo).</summary>
    public abstract void ApplyAuth(HttpRequestHeaders headers, string apiKey);

    /// <summary>Ruta relativa de la lista de modelos (solicitud GET).</summary>
    public abstract string ModelsPath { get; }

    /// <summary>Modelos de chat que el proveedor ofrece, a partir de la respuesta de <see cref="ModelsPath"/>.</summary>
    public abstract IReadOnlyList<ChatModelInfo> ParseModels(JsonElement root);

    public abstract IChatClient CreateClient(ProviderTransport transport, string model, string apiKey);

    public ChatProviderInfo Info => new(Id, Label, DefaultModel);
}
