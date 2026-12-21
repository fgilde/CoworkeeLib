using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Core.Results;

namespace Coworkee.OData.Mapping;

/// <summary>What a formula over the records of <paramref name="EntitySet"/> may name, as the current user (<see cref="MappingEvaluator.FieldsAsync"/>): for formula editors.</summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("Says only what the user may read himself: a set he may not read is refused.")]
public sealed record GetFormulaFieldsQuery(string EntitySet) : IQuery<Result<IReadOnlyList<FormulaFieldDto>>>;

internal sealed class FormulaFieldsHandler(MappingEvaluator evaluator) : IHandler<GetFormulaFieldsQuery, Result<IReadOnlyList<FormulaFieldDto>>>
{
    public Task<Result<IReadOnlyList<FormulaFieldDto>>> HandleAsync(GetFormulaFieldsQuery query, CancellationToken cancellationToken) => evaluator.FieldsAsync(query.EntitySet, cancellationToken);
}
