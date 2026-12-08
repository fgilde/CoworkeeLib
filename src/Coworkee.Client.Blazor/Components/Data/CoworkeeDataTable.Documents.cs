using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Components.Data;

public partial class CoworkeeDataTable<T>
{
    private Contracts.Pdf.DocumentOptionsDto? _documents;

    /// <summary>
    /// "Download as…" per row and for the selected rows: documents from the set's templates (Coworkee.Pdf). Shown while the set has templates (the record
    /// sheet counts) and the user may view it; off for this table only. A set switches it off for every table with <c>WithoutDocuments()</c>.
    /// </summary>
    [Parameter] public bool Documents { get; set; } = true;

    private Pdf.PdfExports? DocumentExports => Documents && DataSource is null ? Services.GetService<Pdf.PdfExports>() : null;

    private bool HasDocuments => _documents is { Templates.Count: > 0, Formats.Count: > 0 };

    /// <summary>The key a document of the row is asked for: <see cref="ItemId"/>, else the row's Id property.</summary>
    private string? DocumentKey(T item) =>
        ItemId is not null ? ItemId(item).ToString() : typeof(T).GetProperty("Id")?.GetValue(item) is { } id ? Convert.ToString(id, System.Globalization.CultureInfo.InvariantCulture) : null;

    private IReadOnlyCollection<string> SelectedDocumentKeys => [.. _selected.Select(DocumentKey).OfType<string>()];

    private async Task LoadDocumentsAsync()
    {
        if (DocumentExports is { } exports)
        {
            exports.Changed += DocumentsChanged;
            _documents = await exports.DocumentsAsync(EntitySet);
        }
    }

    // templates added or all deleted elsewhere: the row action shows or hides
    private void DocumentsChanged() => _ = InvokeAsync(async () =>
    {
        _documents = DocumentExports is { } exports ? await exports.DocumentsAsync(EntitySet) : null;
        StateHasChanged();
    });

    private void DisposeDocuments()
    {
        if (DocumentExports is { } exports)
        {
            exports.Changed -= DocumentsChanged;
        }
    }
}
