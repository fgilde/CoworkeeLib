using Coworkee.Contracts.Identity;

namespace Coworkee.Identity.Users.Fields;

/// <summary>A field with what it came from.</summary>
/// <param name="Default">The built-in or code definition before the admin's changes; null for fields added on the admin page.</param>
/// <param name="Overridden">The property names the admin changed.</param>
public sealed record UserFieldEntry(UserFieldDefinition Field, UserFieldDefinition? Default, IReadOnlyList<string> Overridden, bool Archived)
{
    public UserFieldAdminDto ToDto() => new(Field, Default, Overridden, Archived);
}

/// <summary>Every user field in force: built-ins, the code's, the admin page's.</summary>
public sealed class UserFieldSet(IReadOnlyList<UserFieldEntry> entries)
{
    public static UserFieldSet Empty { get; } = new([]);

    public IReadOnlyList<UserFieldEntry> Entries { get; } = entries;

    /// <summary>The fields not deleted, by order and key.</summary>
    public IReadOnlyList<UserFieldDefinition> Active { get; } =
        [.. entries.Where(e => !e.Archived).Select(e => e.Field).OrderBy(f => f.Order).ThenBy(f => f.Key, StringComparer.Ordinal)];

    /// <summary>The field of exactly <paramref name="key"/>: a case variant is no field, so it can never skip the rules of one.</summary>
    public UserFieldDefinition? Find(string key) => Active.FirstOrDefault(f => f.Key == key);
}
