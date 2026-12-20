using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.DynamicEntities.Records;

// A record keeps the version it was saved with until someone raises it. A record that belongs to another one is raised with its owner: the
// owner pins the versions of what is under it. No [RequiresPermission]: both ask for Edit of the set in the handler.

/// <summary>What raising the record would change, and what the new version refuses of it. Changes nothing.</summary>
/// <param name="ToVersion">Null: the current version of the schema.</param>
[NoPermissionRequired("The permission depends on the set: the handler asks for Edit of the schema, or of the schema it takes its permissions from.")]
public sealed record PreviewRaiseQuery(string Set, Guid Id, int? ToVersion = null) : IQuery<Result<RaisePreviewDto>>;

/// <summary>
/// Raises the record, and everything that belongs to it at every level, in a job the caller follows (<see cref="DynamicSchemaJobDto"/>): the
/// answer is the key of the job. A record the new version refuses stays as it is, with what is under it, and is counted as failed.
/// </summary>
/// <param name="ToVersion">Null: the current version of the schema. What belongs to the record always gets the current version of its schema.</param>
[NoPermissionRequired("The permission depends on the set: the handler asks for Edit of the schema, or of the schema it takes its permissions from.")]
[AiTool(Exclude = true)]
public sealed record RaiseRecordVersionCommand(string Set, Guid Id, int? ToVersion = null) : ICommand<Result<Guid>>;

internal sealed class PreviewRaiseValidator : AbstractValidator<PreviewRaiseQuery>
{
    public PreviewRaiseValidator() => RuleFor(q => q.Set).NotEmpty();
}

internal sealed class RaiseRecordVersionValidator : AbstractValidator<RaiseRecordVersionCommand>
{
    public RaiseRecordVersionValidator() => RuleFor(c => c.Set).NotEmpty();
}
