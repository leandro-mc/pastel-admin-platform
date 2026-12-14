namespace Pastel.Modules.Asistente.Features.Settings;

internal sealed record ProviderDto(string Id, string Label, string DefaultModel);

/// <summary>Configuración de la persona. Nunca lleva la clave ni su cola: solo si hay una guardada.</summary>
internal sealed record SettingsDto(bool Configured, string? Provider, string? Model, bool HasKey, IReadOnlyList<ProviderDto> Providers);

internal sealed record UpdateSettingsRequest(string? Provider, string? Model, string? ApiKey);

internal sealed record ListModelsRequest(string? Provider, string? ApiKey);

internal sealed record ModelDto(string Id, string Label);

internal sealed record ModelsDto(IReadOnlyList<ModelDto> Models);

internal sealed record ScopeAppDto(string Code, string Name);

internal sealed record ScopesDto(IReadOnlyList<ScopeAppDto> Apps);
