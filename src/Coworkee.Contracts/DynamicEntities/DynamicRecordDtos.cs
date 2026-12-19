using System.Text.Json;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>A record of a schema as <c>/api/v1/dynamic/{set}</c> answers it.</summary>
/// <param name="SchemaVersion">The version of the schema the record has: its values are named and checked by that version.</param>
/// <param name="ConcurrencyToken">Sent back with a change (<c>?concurrencyToken=</c>): a record changed since is a conflict.</param>
/// <param name="Values">
/// By the names of the properties of the record's version, without those the reader may not see: a reference its key, money its amount and
/// <c>NameCurrency</c> its currency.
/// </param>
/// <param name="Warnings">What the record lacks without being refused (a property that is required with a warning).</param>
/// <param name="ChildVersions">
/// Key of each schema whose records belong to this one and the reader may see, to the version a new record under it gets; null: none.
/// </param>
/// <param name="Behind">
/// Raising would change something: the record, or a record under it at any level (also one the reader does not see), is on a version before
/// the current one of its schema, or the record pins older versions of what belongs to it. A record that belongs to another one is raised
/// with that one.
/// </param>
public sealed record DynamicRecordDto(
    Guid Id, int SchemaVersion, uint ConcurrencyToken, string? Display, Guid? OwnerId, IReadOnlyDictionary<string, JsonElement> Values, IReadOnlyList<DynamicProblemDto> Warnings,
    IReadOnlyDictionary<string, int>? ChildVersions = null, bool Behind = false);

/// <summary>The body of a save of a record.</summary>
/// <param name="Values">
/// By property name, in the JSON form of a value: a text, a number, true/false, a date as ISO text, a reference as the key of its record, money
/// as its amount with the currency under <c>NameCurrency</c>. A change names only what changes.
/// </param>
/// <param name="OwnerId">A new record: the record it belongs to, unless <paramref name="Values"/> names it.</param>
public sealed record DynamicRecordRequest(IReadOnlyDictionary<string, JsonElement> Values, Guid? OwnerId = null);

/// <summary>A record a reference can name, with the text that stands for it.</summary>
public sealed record ReferenceTitleDto(Guid Id, string Title);

/// <summary>The records of a set that refer to one record through <paramref name="Property"/>, as far as the reader may see them.</summary>
/// <param name="BelongsTo">They belong to the record: its children.</param>
public sealed record RelatedSetDto(string Set, string Property, bool BelongsTo, int Count);

/// <summary>What raising a record to a newer version changes, by the names of the properties.</summary>
/// <param name="Computed">
/// The properties a formula computes in the new version and not before. A value stored in them stays as it is; it cannot be changed by hand
/// any more.
/// </param>
/// <param name="Problems">What the new version refuses of the record as it is; the record is not raised while there is one.</param>
/// <param name="Children">
/// Per schema whose records belong to the record and the reader may see: the version they have and the one they get with it. Everything that
/// belongs to the record is raised with it, also records of sets the reader may not see; those are not listed.
/// </param>
public sealed record RaisePreviewDto(
    int From, int To, IReadOnlyList<string> Appear, IReadOnlyList<string> Disappear, IReadOnlyList<string> Computed, IReadOnlyList<DynamicProblemDto> Problems,
    IReadOnlyList<RaiseChildDto> Children);

/// <param name="From">The lowest version among those records (the pinned one when the reader sees none).</param>
/// <param name="Count">The records of the set directly under the record the reader sees.</param>
public sealed record RaiseChildDto(string Set, int From, int To, int Count);
