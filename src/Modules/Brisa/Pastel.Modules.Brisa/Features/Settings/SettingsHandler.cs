using Pastel.Modules.Brisa.Common;
using Pastel.Modules.Brisa.Domain;
using Pastel.SharedKernel;

namespace Pastel.Modules.Brisa.Features.Settings;

/// <summary>
/// La zona vigente de la persona (la de «Mi cuenta»; ver <see cref="PersonContext"/>) y su «hoy» en ella. Brisa ya no la edita:
/// se cambia en «Mi cuenta» y solo cambia «hoy», no hay nada que reescribir (ficha §3).
/// </summary>
internal sealed record SettingsResponse(string TimeZoneId, string Today);

internal sealed class SettingsHandler(PersonContext people)
{
    public async Task<Result<SettingsResponse>> GetAsync(CancellationToken cancellationToken)
    {
        var person = await people.GetAsync(cancellationToken);
        return person.Map(p => new SettingsResponse(p.TimeZoneId, TaskRules.FormatDate(p.Today)));
    }
}
