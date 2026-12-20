using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// The groups of a definition with their properties as cards. A card is dragged inside its group and into another; groups are added, renamed,
/// moved and removed. Every change is told as the new definition (<see cref="OnChanged"/>): the page saves it.
/// </summary>
public partial class GroupBoard
{
    private bool _busy;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Parameter, EditorRequired] public DynamicSchemaDefinition Definition { get; set; } = DynamicSchemaDefinition.Empty;

    /// <summary>Nothing can be changed: an archived schema, or one of a newer library.</summary>
    [Parameter] public bool Disabled { get; set; }

    /// <summary>A property that is shown, not removed or changed (one the code of the app declares).</summary>
    [Parameter] public Func<DynamicPropertyDefinition, bool> Locked { get; set; } = _ => false;

    [Parameter] public EventCallback<DynamicSchemaDefinition> OnChanged { get; set; }

    /// <summary>A new property is asked for, in the named group (null: outside the groups).</summary>
    [Parameter] public EventCallback<string?> OnAdd { get; set; }

    [Parameter] public EventCallback<DynamicPropertyDefinition> OnEdit { get; set; }

    private List<DynamicPropertyDefinition> Ordered => [.. Definition.Properties.OrderBy(p => p.Order)];

    private List<DynamicGroupDefinition> Groups => [.. Definition.Groups.OrderBy(g => g.Order)];

    // the properties outside the groups first; the zone shows while it has any, or while there is no group to put a property in
    private IEnumerable<(string Name, DynamicGroupDefinition? Group)> Zones =>
        (Definition.Groups.Count == 0 || Definition.Properties.Any(p => p.Group is null) ? new (string, DynamicGroupDefinition?)[] { (string.Empty, null) } : [])
        .Concat(Groups.Select(g => (g.Name, (DynamicGroupDefinition?)g)));

    /// <summary>The property in <paramref name="group"/> at <paramref name="index"/>; the properties of that group are numbered again from 0.</summary>
    public static DynamicSchemaDefinition Move(DynamicSchemaDefinition definition, Guid propertyId, string? group, int index)
    {
        var target = definition.Properties.Where(p => p.Id != propertyId && p.Group == group).OrderBy(p => p.Order).Select(p => p.Id).ToList();
        target.Insert(Math.Clamp(index, 0, target.Count), propertyId);
        return definition with
        {
            Properties = [.. definition.Properties.Select(p => target.IndexOf(p.Id) is var order and >= 0 ? p with { Group = group, Order = order } : p)],
        };
    }

    /// <summary>The group one place up (-1) or down (1).</summary>
    public static DynamicSchemaDefinition MoveGroup(DynamicSchemaDefinition definition, string name, int by)
    {
        var order = definition.Groups.OrderBy(g => g.Order).Select(g => g.Name).ToList();
        var index = order.IndexOf(name);
        order.RemoveAt(index);
        order.Insert(Math.Clamp(index + by, 0, order.Count), name);
        return definition with { Groups = [.. definition.Groups.Select(g => g with { Order = order.IndexOf(g.Name) })] };
    }

    /// <summary>Without the group; its properties go behind those of <paramref name="target"/> (null: outside the groups).</summary>
    public static DynamicSchemaDefinition RemoveGroup(DynamicSchemaDefinition definition, string name, string? target)
    {
        var next = definition.Properties.Where(p => p.Group == target).Select(p => p.Order + 1).DefaultIfEmpty().Max();
        var moved = definition.Properties.Where(p => p.Group == name).OrderBy(p => p.Order).Select(p => p.Id).ToList();
        return definition with
        {
            Groups = [.. definition.Groups.Where(g => g.Name != name)],
            Properties = [.. definition.Properties.Select(p => p.Group == name ? p with { Group = target, Order = next + moved.IndexOf(p.Id) } : p)],
        };
    }

    private Task DroppedAsync(MudItemDropInfo<DynamicPropertyDefinition> drop) =>
        ChangeAsync(Move(Definition, drop.Item!.Id, drop.DropzoneIdentifier is { Length: > 0 } group ? group : null, drop.IndexInZone));

    /// <summary>
    /// Tells a change, one at a time: until the page saved it nothing is dragged and a second change is not told (it would be made from the
    /// definition the first one replaces). <paramref name="save"/> is the callback of the render the definition came from, for a change that was
    /// made in a dialog: the page pairs each render's callback with the token of its definition.
    /// </summary>
    private async Task ChangeAsync(DynamicSchemaDefinition changed, EventCallback<DynamicSchemaDefinition>? save = null)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            await (save ?? OnChanged).InvokeAsync(changed);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task EditGroupAsync(DynamicGroupDefinition? group, bool remove)
    {
        // the dialog changes the definition it opened with: its change is saved with the token of that one
        var save = OnChanged;
        if (await GroupDialog.ShowAsync(Dialogs, L, Definition, group, remove) is { } changed)
        {
            await ChangeAsync(changed, save);
        }
    }

    // the places a property can go from the menu of its card: one up or down in its group, and behind the properties of another group
    private int Place(DynamicPropertyDefinition property) => Ordered.Where(p => p.Group == property.Group).ToList().FindIndex(p => p.Id == property.Id);

    private int Count(string? group) => Definition.Properties.Count(p => p.Group == group);

    // a group with properties asks where they go; an empty one just goes (the draft can be discarded)
    private async Task RemoveGroupAsync(DynamicGroupDefinition group)
    {
        if (Definition.Properties.Any(p => p.Group == group.Name))
        {
            await EditGroupAsync(group, true);
        }
        else
        {
            await ChangeAsync(RemoveGroup(Definition, group.Name, null));
        }
    }

    private async Task RemovePropertyAsync(DynamicPropertyDefinition property)
    {
        if (await Dialogs.ConfirmAsync(L["Remove {0}", DynamicTexts.Title(property, L)],
                L["The property is removed from the draft. Records keep its values in their version; the column stays until it is removed as unused."], L["Remove"], L["Cancel"],
                Icons.Material.Outlined.Delete))
        {
            await ChangeAsync(Definition with { Properties = [.. Definition.Properties.Where(p => p.Id != property.Id)] });
        }
    }
}
