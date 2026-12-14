using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Balance.Common;
using Pastel.Modules.Balance.Domain;
using Pastel.Modules.Balance.Persistence;

namespace Pastel.Modules.Balance.Features.Reference;

/// <summary>Catálogos de solo lectura (monedas y categorías de gasto): una sola fuente para la API web y para los agentes.</summary>
internal sealed class ReferenceHandler(BalanceDbContext db)
{
    private static readonly IReadOnlyList<CurrencyDto> Currencies =
    [
        .. CurrencyCatalog.All.Select(c => new CurrencyDto(c.Code, c.Name, c.Symbol, c.Decimals, c.SortOrder <= CurrencyCatalog.FeaturedCount)),
    ];

    public IReadOnlyList<CurrencyDto> ListCurrencies() => Currencies;

    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(CancellationToken cancellationToken) =>
        await db.ExpenseCategories.AsNoTracking().OrderBy(x => x.SortOrder).Select(x => new CategoryDto(x.Code, x.Name)).ToListAsync(cancellationToken);
}
