using Pastel.Modules.Cosecha.Domain.Rules;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Cosecha.Common;

/// <summary>
/// El «hoy» de la persona que consulta: su zona de «Mi cuenta» (<see cref="ICurrentUser.TimeZoneId"/>) o, si no eligió una, no se
/// reconoce en este sistema o la petición no trae sesión de persona (agentes MCP, rutas anónimas), Costa Rica. Solo para lo que
/// cambia lo que ella ve (pantalla «Hoy», nombre de un archivo descargado); las fechas guardadas o que deciden algo compartido
/// usan <see cref="CostaRicaTime"/> para que no dependan de quién las mire.
/// </summary>
internal sealed class PersonTime(ICurrentUser currentUser, IClock clock)
{
    private TimeZoneInfo? _zone;

    public TimeZoneInfo Zone => _zone ??= ZonedTime.Resolve(currentUser.TimeZoneId);

    public DateOnly Today => ZonedTime.Today(clock.UtcNow, Zone);
}
