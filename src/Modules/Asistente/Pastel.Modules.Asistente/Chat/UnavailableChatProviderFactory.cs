using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Providers;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// Valor por omisión de <see cref="IChatProviderFactory"/> (se registra con <c>TryAdd</c> después de <c>AddAssistantProviders</c>): sin
/// proveedores. Permite que el host arranque aunque el paquete de proveedores no esté; todo uso responde «proveedor no disponible».
/// </summary>
internal sealed class UnavailableChatProviderFactory : IChatProviderFactory
{
    private const string Message = "No pudimos conectar con el proveedor de IA. Inténtalo de nuevo en un momento.";

    public IReadOnlyList<ChatProviderInfo> Providers { get; } = [];

    public bool IsValidProvider(string? providerId) => false;

    public bool IsValidModel(string? model) =>
        !string.IsNullOrEmpty(model) && model.Length <= 100 && model.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    public IChatClient Create(string providerId, string model, string apiKey) =>
        throw new ProviderException("asistente.provider.unreachable", Message);

    public Task<Result<IReadOnlyList<ChatModelInfo>>> ListModelsAsync(string providerId, string apiKey, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<ChatModelInfo>>.Failure(Error.Unavailable("asistente.provider.unreachable", Message)));
}
