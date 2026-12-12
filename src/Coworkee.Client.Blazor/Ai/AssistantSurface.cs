namespace Coworkee.Client.Blazor.Ai;

/// <summary>The record a detail page shows (<see cref="AssistantSurface.ShowRecord"/>), for "this one".</summary>
public sealed record AssistantRecord(string EntitySet, string Id);

/// <summary>
/// What the open page shows the assistant, registered by the components themselves: its lists (<see cref="IAssistantTable"/>, every
/// <c>CoworkeeDataTable</c>) and the record a detail page declares. Scoped: one per user and tab.
/// </summary>
public sealed class AssistantSurface
{
    private readonly List<IAssistantTable> _tables = [];
    private readonly List<AssistantRecord> _records = [];

    public IReadOnlyList<IAssistantTable> Tables => [.. _tables];

    /// <summary>The record of the open detail page, if it declared one.</summary>
    public AssistantRecord? Record => _records.LastOrDefault();

    /// <summary>Lists the table while it is on the page; dispose when it leaves.</summary>
    public IDisposable Register(IAssistantTable table) => Add(_tables, table);

    /// <summary>A detail page says which record it shows, e.g. <c>Surface.ShowRecord("Orders", id.ToString())</c> in OnParametersSet; dispose when it leaves.</summary>
    public IDisposable ShowRecord(string entitySet, string id) => Add(_records, new AssistantRecord(entitySet, id));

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
