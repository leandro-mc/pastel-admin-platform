using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Modules.Asistente.Persistence;
using Pastel.Modules.Asistente.Providers;
using Pastel.Modules.Asistente.Security;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Settings;

/// <summary>
/// Proveedor, modelo y clave de la persona. La clave es de solo escritura: se cifra al guardarla (atada a la persona y al proveedor) y
/// ninguna respuesta, registro ni error la incluye. Sin <c>apiKey</c> se conserva la guardada si el proveedor no cambió.
/// </summary>
internal sealed class SettingsHandler(
    AsistenteDbContext db,
    ICurrentUser currentUser,
    IChatProviderFactory factory,
    AiKeyProtector protector,
    AssistantLimiter limiter,
    IClock clock,
    IOptions<AsistenteOptions> options)
{
    private const int MinKeyChars = 8;
    private const int MaxKeyChars = 512;

    public async Task<Result<SettingsDto>> GetAsync(CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var stored = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerId == owner.Value, cancellationToken);
        return ToDto(stored);
    }

    public async Task<Result<SettingsDto>> UpdateAsync(UpdateSettingsRequest request, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var provider = (request.Provider ?? string.Empty).Trim();
        if (!factory.IsValidProvider(provider))
        {
            return AsistenteErrors.ProviderInvalid;
        }

        var model = (request.Model ?? string.Empty).Trim();
        if (!factory.IsValidModel(model))
        {
            return AsistenteErrors.ModelInvalid;
        }

        var apiKey = (request.ApiKey ?? string.Empty).Trim();
        if (apiKey.Length > 0 && !IsPlausibleKey(apiKey))
        {
            return AsistenteErrors.KeyRequired;
        }

        for (var attempt = 0; ; attempt++)
        {
            var stored = await db.Settings.FirstOrDefaultAsync(s => s.OwnerId == owner.Value, cancellationToken);
            string? protectedKey;
            if (apiKey.Length > 0)
            {
                protectedKey = protector.Protect(apiKey, owner.Value, provider);
            }
            else if (stored?.ProtectedKey is { } kept && string.Equals(stored.Provider, provider, StringComparison.Ordinal))
            {
                protectedKey = kept;
            }
            else
            {
                return AsistenteErrors.KeyRequired;
            }

            var isNew = stored is null;
            stored ??= db.Settings.Add(new AssistantSettings { OwnerId = owner.Value }).Entity;
            stored.Provider = provider;
            stored.Model = model;
            stored.ProtectedKey = protectedKey;
            stored.UpdatedAt = clock.UtcNow;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return ToDto(stored);
            }
            catch (DbUpdateException) when (isNew && attempt == 0)
            {
                // Dos guardados simultáneos de la primera configuración: el segundo reintenta sobre la fila que ya existe.
                db.ChangeTracker.Clear();
            }
        }
    }

    public async Task<Result> DeleteKeyAsync(CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        await db.Settings.Where(s => s.OwnerId == owner.Value)
            .ExecuteUpdateAsync(
                set => set.SetProperty(s => s.ProtectedKey, (string?)null).SetProperty(s => s.UpdatedAt, clock.UtcNow),
                cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ModelsDto>> ListModelsAsync(ListModelsRequest request, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var provider = (request.Provider ?? string.Empty).Trim();
        if (!factory.IsValidProvider(provider))
        {
            return AsistenteErrors.ProviderInvalid;
        }

        var apiKey = (request.ApiKey ?? string.Empty).Trim();
        if (apiKey.Length > 0)
        {
            if (!IsPlausibleKey(apiKey))
            {
                return AsistenteErrors.KeyRequired;
            }
        }
        else
        {
            var stored = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerId == owner.Value, cancellationToken);
            if (stored?.ProtectedKey is null || !string.Equals(stored.Provider, provider, StringComparison.Ordinal))
            {
                return AsistenteErrors.KeyRequired;
            }

            if (!protector.TryUnprotect(stored.ProtectedKey, owner.Value, provider, out apiKey))
            {
                return AsistenteErrors.KeyUnreadable;
            }
        }

        if (!limiter.TryAcquire(owner.Value, LimitKind.ProviderCall, options.Value.HeavyCallsPerMinute, clock.UtcNow))
        {
            return AsistenteErrors.RateLimited;
        }

        Result<IReadOnlyList<ChatModelInfo>> models;
        try
        {
            models = await factory.ListModelsAsync(provider, apiKey, cancellationToken);
        }
        catch (ProviderException ex)
        {
            return Error.Unavailable(ex.Code, ex.Message, ex.RetryAfterSeconds);
        }

        return models.IsFailure
            ? models.Error
            : new ModelsDto(models.Value.Select(m => new ModelDto(m.Id, m.Label)).ToList());
    }

    private SettingsDto ToDto(AssistantSettings? stored)
    {
        var providers = factory.Providers.Select(p => new ProviderDto(p.Id, p.Label, p.DefaultModel)).ToList();
        var hasKey = stored?.ProtectedKey is not null;
        var configured = stored is not null && hasKey && factory.IsValidProvider(stored.Provider) && stored.Model.Length > 0;
        return new SettingsDto(configured, stored?.Provider, stored?.Model, hasKey, providers);
    }

    /// <summary>Una clave pegada con espacios, saltos de línea o caracteres raros rompería la cabecera HTTP: se rechaza antes de guardarla.</summary>
    private static bool IsPlausibleKey(string key) =>
        key.Length is >= MinKeyChars and <= MaxKeyChars && key.All(c => c is > ' ' and < '\u007f');
}
