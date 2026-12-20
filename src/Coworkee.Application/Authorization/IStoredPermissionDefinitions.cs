namespace Coworkee.Application.Authorization;

/// <summary>
/// Permissions defined at runtime, such as the custom permissions administrators create. <see cref="IPermissionDefinitionManager"/> reads
/// <see cref="Current"/> on every use and rebuilds only when it gets another instance, so return the same list until the definitions change.
/// A stored name a contributor defines in code is ignored.
/// </summary>
public interface IStoredPermissionDefinitions
{
    IReadOnlyList<PermissionDefinition> Current { get; }

    /// <summary>
    /// What the groups of <see cref="Current"/> are called (group name to an English text the clients translate); a group without an entry shows
    /// its name, a group the code defines keeps the code's. Read when <see cref="Current"/> is another instance, so change both together.
    /// </summary>
    IReadOnlyList<(string Name, string DisplayName)> Groups => [];
}
