using System.ComponentModel;
using System.Text.Json;

namespace Coworkee.Widgets.Library;

/// <summary>A row of <c>cw-data-table</c> was clicked (DOM event <c>row-selected</c>); <c>cw-record</c> of the same group and set shows it.</summary>
public sealed record RowSelected(
    [property: Description("The OData set of the table")] string Set,
    [property: Description("The key of the row (its Id)")] string Id,
    [property: Description("The row as the table read it")] JsonElement Row);

/// <summary><c>cw-sign-in</c> signed the visitor in (DOM event <c>signed-in</c>).</summary>
public sealed record SignedIn([property: Description("The signed-in user's name")] string Name);

/// <summary><c>cw-language-switch</c>: the visitor chose another language (DOM event <c>culture-changed</c>); every widget switches to it.</summary>
public sealed record CultureChanged([property: Description("The chosen culture, e.g. de")] string Culture);
