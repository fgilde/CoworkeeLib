using System.Reflection;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;

namespace Coworkee.Identity.Users.Fields;

public static class UserFieldKeys
{
    /// <summary>
    /// Keys no user field may take: the columns of the users and of the user import (email, userName, isActive, roles, groups, properties, ...),
    /// so export and import columns never clash; case-insensitive. The built-in fields are not in it, they are taken by themselves.
    /// </summary>
    public static IReadOnlySet<string> Reserved { get; } = new HashSet<string>(
        typeof(User).GetProperties(BindingFlags.Public | BindingFlags.Instance).Concat(typeof(UserImportRow).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Select(p => p.Name).Where(name => !BuiltInUserFields.IsBuiltIn(name)),
        StringComparer.OrdinalIgnoreCase);

    public const string ReservedMessage = "'{0}' is a column of the users already; choose another key.";
}
