using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.Ai;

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

    /// <summary>Applies the state as a saved view does and answers the total of the rows it shows then.</summary>
    Task<long> ApplyAsync(DataTableState state);

    Task SetColumnsAsync(IReadOnlyList<string> visible);
}
