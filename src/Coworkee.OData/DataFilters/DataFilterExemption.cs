using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DataFilters;
using Coworkee.Core.Results;

namespace Coworkee.OData.DataFilters;

/// <summary>Whether the data filters of <paramref name="EntitySet"/> do not apply to the user (<see cref="DataFilterExemptionDto"/>); false for a set he may not read.</summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("Every user asks about himself, and only for a set he may read.")]
public sealed record GetDataFilterExemptionQuery(string EntitySet) : IQuery<Result<DataFilterExemptionDto>>;

internal sealed class DataFilterExemptionHandler(IServiceProvider services, DataFilterResolver resolver, ODataEntityRegistry registry)
    : IHandler<GetDataFilterExemptionQuery, Result<DataFilterExemptionDto>>
{
    public async Task<Result<DataFilterExemptionDto>> HandleAsync(GetDataFilterExemptionQuery query, CancellationToken cancellationToken) =>
        new DataFilterExemptionDto(registry.Find(query.EntitySet) is { } entity && await ODataEntityAccess.IsGrantedAsync(services, entity.EntityType, cancellationToken)
            && await resolver.IsExemptAsync(entity.EntitySet, cancellationToken));
}
