using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.DynamicEntities.Records;

// No [RequiresPermission]: the permission is the one of the set (Dynamic.<Key>.Create, .Edit, .Delete, .View, of the schema itself or of the
// schema it takes its permissions from), so each handler asks IPermissionChecker. Set: the entity set or the key of the schema.
// Values: by property name, in the JSON form of a value (a text, a number, true/false, a date as ISO text, a reference as the key of its record;
// money as its amount, the currency under NameCurrency). The writes are not offered to the assistant, like the writes of the schemas.

/// <summary>A new record on the current version of the schema. Properties that are not named get their default.</summary>
/// <param name="OwnerId">The record the new one belongs to, for a schema with a "belongs to" property that <paramref name="Values"/> does not name.</param>
[NoPermissionRequired("The permission depends on the set: the handler asks for Create of the schema, or of the schema it takes its permissions from.")]
[AiTool(Exclude = true)]
public sealed record CreateDynamicRecordCommand(string Set, IReadOnlyDictionary<string, JsonElement> Values, Guid? OwnerId = null) : ICommand<Result<Guid>>
{
    /// <summary>Sent by the import of the set: the Import permission is needed as well.</summary>
    public bool Import { get; init; }
}

/// <summary>Changes the named properties, by the names and rules of the version the record has; the others stay.</summary>
/// <param name="ConcurrencyToken">The <see cref="DynamicRecordDto.ConcurrencyToken"/> the caller read; a record changed since is a conflict. Null: not asked.</param>
[NoPermissionRequired("The permission depends on the set: the handler asks for Edit of the schema, or of the schema it takes its permissions from.")]
[AiTool(Exclude = true)]
public sealed record UpdateDynamicRecordCommand(string Set, Guid Id, IReadOnlyDictionary<string, JsonElement> Values, uint? ConcurrencyToken = null) : ICommand<Result>
{
    /// <inheritdoc cref="CreateDynamicRecordCommand.Import"/>
    public bool Import { get; init; }
}

/// <summary>Deletes softly: the record leaves the set, its row stays.</summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for Delete of the schema, or of the schema it takes its permissions from.")]
[AiTool(Exclude = true)]
public sealed record DeleteDynamicRecordCommand(string Set, Guid Id) : ICommand<Result>;

/// <summary>What the formulas of a new record (no <c>Id</c>) or of a stored one give with the values sent; nothing is saved.</summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for Create of the schema for a new record, Edit for a stored one.")]
[AiTool(Exclude = true)]
public sealed record ComputeDynamicRecordQuery(string Set, DynamicComputeRequest Request) : IQuery<Result<DynamicComputeDto>>;

[NoPermissionRequired("The permission depends on the set: the handler asks for View of the schema, or of the schema it takes its permissions from.")]
public sealed record GetDynamicRecordQuery(string Set, Guid Id) : IQuery<Result<DynamicRecordDto>>;

// sizes only: what a value may be is the answer of the record's version (RecordValidation), with a code of its own

internal sealed class CreateDynamicRecordValidator : AbstractValidator<CreateDynamicRecordCommand>
{
    public CreateDynamicRecordValidator()
    {
        RuleFor(c => c.Set).NotEmpty();
        RuleFor(c => c.Values).NotNull().Must(v => v is null || v.Count <= RecordValues.Most).WithMessage($"A record has at most {RecordValues.Most} values.");
    }
}

internal sealed class UpdateDynamicRecordValidator : AbstractValidator<UpdateDynamicRecordCommand>
{
    public UpdateDynamicRecordValidator()
    {
        RuleFor(c => c.Set).NotEmpty();
        RuleFor(c => c.Values).NotNull().Must(v => v is null || v.Count <= RecordValues.Most).WithMessage($"A record has at most {RecordValues.Most} values.");
    }
}

internal sealed class ComputeDynamicRecordValidator : AbstractValidator<ComputeDynamicRecordQuery>
{
    public ComputeDynamicRecordValidator()
    {
        RuleFor(c => c.Set).NotEmpty();
        RuleFor(c => c.Request).NotNull();
        RuleFor(c => c.Request.Values).NotNull().Must(v => v is null || v.Count <= RecordValues.Most).When(c => c.Request is not null)
            .WithMessage($"A record has at most {RecordValues.Most} values.");
    }
}
