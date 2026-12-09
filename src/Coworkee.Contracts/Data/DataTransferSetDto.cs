namespace Coworkee.Contracts.Data;

/// <summary>
/// An entity set the user may export, as the import and export page lists it. <see cref="System"/>: a set of the library (users, groups, ...), not of the
/// app. <see cref="CanImport"/>: it has an import the user may run. <see cref="Fields"/> are the columns an export can choose.
/// </summary>
public sealed record DataTransferSetDto(string EntitySet, bool System, bool CanImport, IReadOnlyList<string> Fields)
{
    /// <summary>The set's title for people ("CMS pages"), an English text the client translates; null: the client puts the set's name in words.</summary>
    public string? Title { get; init; }
}
