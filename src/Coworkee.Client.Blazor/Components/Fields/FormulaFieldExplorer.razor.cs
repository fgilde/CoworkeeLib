using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Fields;

/// <summary>
/// The names a formula may read as a searchable tree: references and collections open to their members. A click hands over what a formula writes for
/// the name (<see cref="FormulaAssist.Reference"/>), e.g. to <see cref="FormulaField.InsertAsync"/> of the formula last focused.
/// </summary>
public partial class FormulaFieldExplorer
{
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private string? _search;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public IReadOnlyList<FormulaFieldDto> Fields { get; set; } = [];

    /// <summary>What a formula writes for the clicked name.</summary>
    [Parameter] public EventCallback<string> OnPick { get; set; }

    [Parameter] public string Height { get; set; } = "420px";

    [Parameter] public string TestId { get; set; } = "formula-explorer";

    private sealed record Node(FormulaFieldDto Field, int Depth, bool HasChildren);

    // searching: every path that contains the text, flat; else the tree with what is opened
    private IEnumerable<Node> Visible => string.IsNullOrWhiteSpace(_search)
        ? Fields.Where(f => Shown(f.Path)).Select(f => new Node(f, f.Path.Count(c => c == '.'), f.Kind != FormulaFieldKind.Value))
        : Fields.Where(f => f.Path.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase)).Take(200).Select(f => new Node(f, 0, false));

    private bool Expanded(FormulaFieldDto field) => _expanded.Contains(field.Path);

    private void Toggle(FormulaFieldDto field)
    {
        if (!_expanded.Remove(field.Path))
        {
            _expanded.Add(field.Path);
        }
    }

    // a path shows when each of its parents is opened
    private bool Shown(string path)
    {
        for (var dot = path.IndexOf('.'); dot > 0; dot = path.IndexOf('.', dot + 1))
        {
            if (!_expanded.Contains(path[..dot]))
            {
                return false;
            }
        }

        return true;
    }

    private static string Leaf(string path) => path[(path.LastIndexOf('.') + 1)..];

    private Task PickAsync(FormulaFieldDto field) => OnPick.InvokeAsync(FormulaAssist.Reference(field, Fields));
}
