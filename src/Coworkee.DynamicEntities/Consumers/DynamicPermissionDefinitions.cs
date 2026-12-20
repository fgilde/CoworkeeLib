using Coworkee.Application.Authorization;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>
/// The permissions of the schemas that are served and hold permissions of their own: a group <c>Dynamic.&lt;Key&gt;</c> named by the schema with
/// View and, each implying it, Create, Edit, Delete, Import, Export. They come and go with the schemas while the app runs; a name that is not
/// defined is granted to nobody.
/// </summary>
internal sealed class DynamicPermissionDefinitions : IStoredPermissionDefinitions
{
    private volatile State _state = new([], [], "");

    // the same instance until the definitions change: the manager builds its lists again for another one
    public IReadOnlyList<PermissionDefinition> Current => _state.Definitions;

    public IReadOnlyList<(string Name, string DisplayName)> Groups => _state.Groups;

    /// <param name="holders">Key and English title of every schema whose permissions a served set asks for.</param>
    /// <returns>Whether the definitions changed: what is cached of anyone's permissions was worked out with the definitions before.</returns>
    internal bool Use(IEnumerable<(string Key, string? Title)> holders)
    {
        var definitions = new List<PermissionDefinition>();
        var groups = new List<(string Name, string DisplayName)>();
        foreach (var (key, title) in holders.DistinctBy(h => h.Key).OrderBy(h => h.Key, StringComparer.Ordinal))
        {
            var (group, view) = (DynamicEntitiesPermissions.Group(key), DynamicEntitiesPermissions.View(key));
            groups.Add((group, title ?? key));
            definitions.Add(new(view, group, "View", []));
            definitions.Add(new(DynamicEntitiesPermissions.Create(key), group, "Create", [view]));
            definitions.Add(new(DynamicEntitiesPermissions.Edit(key), group, "Edit", [view]));
            definitions.Add(new(DynamicEntitiesPermissions.Delete(key), group, "Delete", [view]));
            definitions.Add(new(DynamicEntitiesPermissions.Import(key), group, "Import", [view]));
            definitions.Add(new(DynamicEntitiesPermissions.Export(key), group, "Export", [view]));
        }

        var text = string.Join('|', groups);
        if (text == _state.Text)
        {
            return false;
        }

        _state = new(definitions, groups, text);
        return true;
    }

    private sealed record State(IReadOnlyList<PermissionDefinition> Definitions, IReadOnlyList<(string Name, string DisplayName)> Groups, string Text);
}
