using System.Globalization;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData.Mapping;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.ValueLists;

/// <summary>The constants of the installation for what reads them outside a formula (external API addresses): the value of the period that holds.</summary>
internal sealed class FormulaConstants(CoworkeeDbContext db) : IFormulaConstants
{
    public async Task<(bool Found, string? Value)> ValueAsync(string name, DateOnly at, CancellationToken cancellationToken)
    {
        var lower = name.ToLowerInvariant();
        if (await db.Set<DynamicConstant>().AsNoTracking().FirstOrDefaultAsync(c => c.Name.ToLower() == lower, cancellationToken) is not { } constant)
        {
            return (false, null);
        }

        var periods = ValueListHandlers.Json<List<DynamicPeriodValue>>(constant.Values) ?? [];
        return (true, PeriodValues.At(periods, at) is { } element ? Convert.ToString(PeriodValues.Read(element, null), CultureInfo.InvariantCulture) : null);
    }
}
