using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>The record a detail page shows (<see cref="AssistantSurface.ShowRecord"/>), for "this one".</summary>
public sealed record AssistantRecord(string EntitySet, string Id);

/// <summary>A tab of a tab host the assistant can open: its key (<c>tab:&lt;host&gt;:&lt;key&gt;</c>) and its label in the user's language.</summary>
public sealed record AssistantTab(string Key, string Label);

/// <summary>A page's tabs, registered by the page (<see cref="AssistantSurface.Register(AssistantTabs)"/>): which one is open and how to open another.</summary>
public sealed record AssistantTabs(string Host, IReadOnlyList<AssistantTab> Tabs, Func<string?> Active, Func<string, Task> OpenAsync)
{
    /// <summary>The tabs of a <see cref="MudBlazor.MudTabs"/> whose panels are <paramref name="tabs"/> in this order.</summary>
    public static AssistantTabs Of(string host, IReadOnlyList<AssistantTab> tabs, Func<MudBlazor.MudTabs?> mudTabs) => new(
        host, tabs,
        () => mudTabs()?.GetState(t => t.ActivePanelIndex) is >= 0 and var index && index < tabs.Count ? tabs[index].Key : null,
        key => mudTabs() is { } t && tabs.ToList().FindIndex(x => x.Key == key) is >= 0 and var index ? t.ActivatePanelAsync(index) : Task.CompletedTask);
}

/// <summary>
/// A page's own create dialog, for a "New" button outside a <c>CoworkeeDataTable</c> (registered with <see cref="AssistantSurface.Register(AssistantCreate)"/>):
/// the assistant's <c>open_create</c> opens it prefilled and the user saves. <see cref="OpenAsync"/> completes when the dialog closes; the assistant does not wait.
/// </summary>
public sealed record AssistantCreate(string Key, string Title, Func<IReadOnlyDictionary<string, string>, Task> OpenAsync)
{
    internal const int MaxValue = 500;

    /// <summary>
    /// A create dialog over a form of <typeparamref name="TForm"/>: the values fill its writable properties by name in any case (text, numbers, yes/no,
    /// enum members by name; never <c>Id</c>, at most 500 characters), e.g.
    /// <c>Surface.Register(AssistantCreate.For&lt;Form&gt;("orders", L["Orders"], form =&gt; InvokeAsync(() =&gt; CreateAsync(form))))</c>.
    /// </summary>
    public static AssistantCreate For<TForm>(string key, string title, Func<TForm, Task> open) where TForm : new() =>
        new(key, title, values => open(Fill(new TForm(), values)));

    internal static TForm Fill<TForm>(TForm form, IReadOnlyDictionary<string, string> values)
    {
        foreach (var (name, text) in values)
        {
            var property = typeof(TForm).GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase);
            if (text.Length > MaxValue || property is not { CanWrite: true } || property.GetIndexParameters().Length > 0 || property.Name == "Id")
            {
                continue;
            }

            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (Value(type, text) is { } value)
            {
                property.SetValue(form, value);
            }
        }

        return form;
    }

    private static object? Value(Type type, string text)
    {
        if (type == typeof(string))
        {
            return text;
        }

        if (type.IsEnum)
        {
            return Enum.TryParse(type, text, ignoreCase: true, out var member) && Enum.IsDefined(type, member!) ? member : null;
        }

        try
        {
            return System.ComponentModel.TypeDescriptor.GetConverter(type).ConvertFromInvariantString(text);
        }
        catch (Exception exception) when (exception is NotSupportedException or FormatException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// What the open page shows the assistant, registered by the components themselves: its lists (<see cref="IAssistantTable"/>, every
/// <c>CoworkeeDataTable</c>) and the record a detail page declares. Scoped: one per user and tab.
/// </summary>
public sealed class AssistantSurface
{
    private readonly List<IAssistantTable> _tables = [];
    private readonly List<Func<AssistantRecord?>> _records = [];
    private readonly List<AssistantTabs> _tabs = [];
    private readonly List<AssistantCreate> _creates = [];

    public IReadOnlyList<IAssistantTable> Tables => [.. _tables];

    /// <summary>The record of the open detail page, if it declared one.</summary>
    public AssistantRecord? Record => _records.Select(record => record()).LastOrDefault(record => record is not null);

    public IReadOnlyList<AssistantTabs> Tabs => [.. _tabs];

    /// <summary>The create dialogs of the page outside its lists.</summary>
    public IReadOnlyList<AssistantCreate> Creates => [.. _creates];

    /// <summary>Lists the page's own create dialog while it is open; dispose when it leaves.</summary>
    public IDisposable Register(AssistantCreate create) => Add(_creates, create);

    /// <summary>
    /// Before the assistant shows a place (<c>highlight</c>): the layout opens the drawer for <c>nav:</c> and <c>navgroup:</c>, the menu
    /// expands the groups above it. Tabs are opened by <see cref="RevealAsync"/> itself.
    /// </summary>
    public event Func<string, Task>? Revealing;

    /// <summary>Lists the page's tabs while it is open; dispose when it leaves.</summary>
    public IDisposable Register(AssistantTabs tabs) => Add(_tabs, tabs);

    /// <summary>Makes the place of the anchor visible: opens its tab (<c>tab:&lt;host&gt;:&lt;tab&gt;</c>, <c>setting:&lt;tab&gt;:…</c>) and runs <see cref="Revealing"/>.</summary>
    public async Task RevealAsync(string anchor)
    {
        if (TabOf(anchor) is var (host, tab) && _tabs.LastOrDefault(t => t.Host == host) is { } tabs
            && tabs.Tabs.Any(t => t.Key == tab) && tabs.Active() != tab)
        {
            await tabs.OpenAsync(tab);
        }

        foreach (var handler in Revealing?.GetInvocationList().Cast<Func<string, Task>>() ?? [])
        {
            await handler(anchor);
        }
    }

    // the user's own settings are the Settings tab of the profile; system, tenant and the app sections are tabs of the settings page
    private static (string Host, string Tab)? TabOf(string anchor) => anchor.Split(':', 3) switch
    {
        ["tab", var host, var tab] => (host, tab),
        ["setting", "user", _] => ("profile", "settings"),
        ["setting", var tab, _] => ("settings", tab),
        _ => null,
    };

    /// <summary>Lists the table while it is on the page; dispose when it leaves.</summary>
    public IDisposable Register(IAssistantTable table) => Add(_tables, table);

    /// <summary>A detail page says which record it shows, e.g. <c>Surface.ShowRecord("Orders", id.ToString())</c> in OnParametersSet; dispose when it leaves.</summary>
    public IDisposable ShowRecord(string entitySet, string id)
    {
        var record = new AssistantRecord(entitySet, id);
        return Add(_records, () => record);
    }

    /// <summary>
    /// The record a page shows, read when the assistant asks (null: none right now), e.g. <c>Surface.ShowRecord("Orders", () => Id.ToString())</c> once in
    /// OnInitialized: it follows the page's parameters. Dispose when the page leaves.
    /// </summary>
    public IDisposable ShowRecord(string entitySet, Func<string?> id) =>
        Add(_records, () => id() is { Length: > 0 } current ? new AssistantRecord(entitySet, current) : null);

    private static Removal<TItem> Add<TItem>(List<TItem> list, TItem item)
    {
        list.Add(item);
        return new Removal<TItem>(list, item);
    }

    private sealed class Removal<TItem>(List<TItem> list, TItem item) : IDisposable
    {
        public void Dispose() => list.Remove(item);
    }
}
