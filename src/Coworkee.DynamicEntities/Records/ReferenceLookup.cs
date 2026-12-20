using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.OData;
using FluentValidation;

namespace Coworkee.DynamicEntities.Records;

/// <summary>
/// The records a reference can name, or the titles of those it names: of a schema (its display) or of an entity set of the app's code (the
/// first of its search fields with a value), as far as the user may see the records and read the text.
/// </summary>
/// <param name="Target">What a reference names: the key of a schema, else an entity set.</param>
/// <param name="Ids">Only these records; null or empty: the first <paramref name="Top"/> that contain <paramref name="Search"/>.</param>
[NoPermissionRequired("The permission is the one of the target set: without it the answer is empty, as it is for records the user may not see.")]
public sealed record LookupReferenceQuery(string Target, IReadOnlyList<Guid>? Ids = null, string? Search = null, int Top = LookupReferenceQuery.DefaultTop)
    : IQuery<Result<IReadOnlyList<ReferenceTitleDto>>>
{
    public const int DefaultTop = 20;

    public const int Most = 200;
}

internal sealed class LookupReferenceValidator : AbstractValidator<LookupReferenceQuery>
{
    public LookupReferenceValidator()
    {
        RuleFor(q => q.Target).NotEmpty();
        RuleFor(q => q.Top).InclusiveBetween(1, LookupReferenceQuery.Most);
        RuleFor(q => q.Ids).Must(ids => ids is null || ids.Count <= LookupReferenceQuery.Most).WithMessage($"At most {LookupReferenceQuery.Most} records are looked up at once.");
        RuleFor(q => q.Search).MaximumLength(200);
    }
}

internal sealed class LookupReferenceHandler(IServiceProvider services, DynamicRuntime runtime, ODataEntityRegistry registry)
    : IHandler<LookupReferenceQuery, Result<IReadOnlyList<ReferenceTitleDto>>>
{
    public async Task<Result<IReadOnlyList<ReferenceTitleDto>>> HandleAsync(LookupReferenceQuery query, CancellationToken cancellationToken)
    {
        var snapshot = runtime.Current;
        if (((snapshot.ByKey(query.Target) ?? snapshot.Find(query.Target))?.ClrType ?? registry.Find(query.Target)?.EntityType) is not { } type)
        {
            return RecordHandlers.SetNotFound;
        }

        // a named record is found whatever its place in the list
        var top = query.Ids is { Count: > 0 } ids ? ids.Count : query.Top;
        var titles = await (Task<IReadOnlyList<KeyValuePair<Guid, string>>>)typeof(ODataEntityAccess).GetMethod(nameof(ODataEntityAccess.TitlesAsync))!.MakeGenericMethod(type)
            .Invoke(null, [services, query.Ids, query.Search, top, cancellationToken])!;
        return titles.Select(t => new ReferenceTitleDto(t.Key, t.Value)).ToList();
    }
}
