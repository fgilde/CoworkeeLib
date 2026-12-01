using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Groups;

/// <summary>
/// A field to choose groups: the searchable <see cref="GroupTree"/> in a popup, a summary in the field and a removable chip per group below it.
/// Without <see cref="Nodes"/> the tree loads from the API, so any number of groups works; chips then show the groups checked in this session and those of <see cref="KnownNames"/> (sub-groups taken along and preset groups without a known name count in the summary and against <see cref="Max"/>, but get no chip).
/// </summary>
public partial class GroupPickerField
{
    private List<Guid> _value = [];
    private IReadOnlySet<Guid> _checked = new HashSet<Guid>();
    private bool _includeSubgroups = true;
    // lazy mode: the names of the groups checked so far
    private readonly Dictionary<Guid, string> _names = [];

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The chosen group ids.</summary>
    [Parameter] public IEnumerable<Guid>? Value { get; set; }

    [Parameter] public EventCallback<IEnumerable<Guid>> ValueChanged { get; set; }

    [Parameter] public string? Label { get; set; }

    /// <summary>Shows the "Include sub-groups" switch (checking a group checks its sub-groups too).</summary>
    [Parameter] public bool ShowIncludeSubgroups { get; set; }

    /// <summary>At most this many groups: more shows an error and sets <see cref="HasError"/>.</summary>
    [Parameter] public int? Max { get; set; }

    /// <summary>A fixed set of groups shown and searched without the API; <c>null</c> loads the tree lazily from the server.</summary>
    [Parameter] public IReadOnlyList<GroupNodeDto>? Nodes { get; set; }

    [Parameter] public bool Disabled { get; set; }

    /// <summary>Lazy mode: names of groups the tree has not loaded yet, e.g. of the preset <see cref="Value"/>, so they get a chip and a name in the summary.</summary>
    [Parameter] public IReadOnlyDictionary<Guid, string>? KnownNames { get; set; }

    /// <summary>Prefix of the <c>data-testid</c> values (<c>-groups</c>, <c>-include-subgroups</c>, <c>-count</c>).</summary>
    [Parameter] public string TestId { get; set; } = "group-picker";

    /// <summary>More groups chosen than <see cref="Max"/> allows.</summary>
    public bool HasError => Max is { } max && _value.Count > max;

    private IReadOnlySet<Guid> Checked => _checked;

    // the picker is a form component: a MudForm (and so a MudEx edit dialog) is invalid above the maximum
    private Func<object, string?> Validation => _ => HasError ? L["At most {0} groups.", Max!] : null;

    protected override void OnParametersSet()
    {
        _value = [.. Value ?? []];
        _checked = _value.ToHashSet();
    }

    private string? NameOf(Guid id) =>
        Nodes is not null ? Nodes.FirstOrDefault(n => n.Id == id)?.Name ?? id.ToString() : _names.GetValueOrDefault(id) ?? KnownNames?.GetValueOrDefault(id);

    private string Summary => _value.Count switch
    {
        0 => string.Empty,
        1 => NameOf(_value[0]) ?? L["Group"],
        var n => L["{0} groups", n],
    };

    private void Remember(GroupNodeDto node) => _names[node.Id] = node.Name;

    // the choice keeps the order it was made in: groups still chosen first, new ones after them
    private Task ChangedAsync(IReadOnlySet<Guid> now) =>
        SetAsync([.. _value.Where(now.Contains), .. now.Where(id => !_value.Contains(id))]);

    private Task RemoveAsync(Guid id) => SetAsync([.. _value.Where(g => g != id)]);

    private async Task SetAsync(List<Guid> value)
    {
        _value = value;
        _checked = value.ToHashSet();
        await ValueChanged.InvokeAsync(value);
    }
}
