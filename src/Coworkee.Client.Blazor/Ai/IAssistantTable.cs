using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>What <see cref="IAssistantTable.OpenCreateAsync"/> did.</summary>
public enum AssistantCreateStatus
{
    /// <summary>The create dialog opened with the values (<c>OnCreateWith</c>).</summary>
    Opened,

    /// <summary>The create dialog opened empty: the list has only <c>OnCreate</c>.</summary>
    OpenedWithoutValues,

    /// <summary>The list creates nothing here, or the user may not.</summary>
    NoCreate,
}

/// <summary>An open list the assistant reads and changes (<c>read_page</c>, <c>set_table_state</c>); every <c>CoworkeeDataTable</c> registers as one in <see cref="AssistantSurface"/>.</summary>
public interface IAssistantTable
{
    string EntitySet { get; }

    /// <summary>The key of its state in the address (<c>StateKey</c>, else the entity set in lower case).</summary>
    string Key { get; }

    DataTableState State { get; }

    long Total { get; }

    /// <summary>How many rows the user ticked.</summary>
    int Selected { get; }

    IReadOnlyList<FacetGroupDto> Facets { get; }

    IReadOnlyList<DataTableColumn> Columns { get; }

    /// <summary>Applies the state as a saved view does and answers the total of the rows it shows then, or null when it is not counted yet.</summary>
    Task<long?> ApplyAsync(DataTableState state);

    Task SetColumnsAsync(IReadOnlyList<string> visible);

    /// <summary>
    /// Opens the list's create dialog for the user to check and save (the assistant's <c>open_create</c>); the values (writable properties of the row
    /// type, at most 500 characters each) only reach <c>OnCreateWith</c>. Does not wait for the dialog.
    /// </summary>
    Task<AssistantCreateStatus> OpenCreateAsync(IReadOnlyDictionary<string, string>? values);
}
