using Coworkee.Contracts.Identity;

namespace Coworkee.Identity.Users.Fields;

/// <summary>The user fields of the app's code (<c>services.AddUserFields(...)</c>), which both hosts load.</summary>
public sealed class UserFieldOptions
{
    /// <summary>The app's own fields, in the order they were declared.</summary>
    public List<UserFieldDefinition> Fields { get; } = [];

    /// <summary>Changes to the built-in fields, by key.</summary>
    public Dictionary<string, Func<UserFieldDefinition, UserFieldDefinition>> BuiltIns { get; } = new(StringComparer.OrdinalIgnoreCase);
}
