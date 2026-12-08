using System.Globalization;
using Coworkee.Contracts.Data;
using Coworkee.OData.Transfer;

namespace Coworkee.Pdf;

/// <summary>
/// The model of a document template bound to a set: <c>title</c> (the record's first text, else its key), <c>set</c> (the set's name in words), <c>key</c>,
/// <c>generated</c> (when, as text), <c>fields</c> (each with <c>name</c>, <c>label</c> and <c>value</c>, in the order of the set's export columns) and
/// <c>record</c>, the values by field (<c>record.house_bill</c> for <c>HouseBill</c>). Values are texts as people read them: numbers and dates in the
/// reader's language, ✓ for true. Only fields the user may read are in it.
/// </summary>
public sealed record RecordModel(string Title, string Set, string Key, string Generated, IReadOnlyList<RecordField> Fields)
{
    public IReadOnlyDictionary<string, object?> Record => Fields.GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (object?)g.First().Value);

    internal static RecordModel From(string entitySet, DataRecord record, DateTimeOffset now) =>
        new(record.Fields.FirstOrDefault(f => f.Type == typeof(string) && !string.IsNullOrWhiteSpace(f.Text))?.Text ?? record.Key, EnumLabels.Humanize(entitySet), record.Key,
            Stamp(now), [.. record.Fields.Select(f => new RecordField(f.Name, EnumLabels.Humanize(f.Name), f.Text))]);

    /// <summary>A record of the set with a sample value per field, for the editor's test data.</summary>
    internal static RecordModel Sample(string entitySet, IReadOnlyList<DataRecordField> fields, DateTimeOffset now) =>
        From(entitySet, new DataRecord("1", [.. fields.Select(f => f with { Text = SampleText(f) })]), now);

    /// <summary>A sample record (a product) for the <c>SampleModel</c> of a template bound to a set; a template of one set previews a record of that set instead.</summary>
    public static RecordModel Sample() => new("Espresso machine", "Products", "1", "2026-12-08 09:30 UTC",
    [
        new("Name", "Name", "Espresso machine"), new("Brand", "Brand", "Brewster"), new("Price", "Price", "349.00"), new("InStock", "In stock", "✓"),
    ]);

    internal static string Stamp(DateTimeOffset now) => now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";

    private static string SampleText(DataRecordField field)
    {
        var type = Nullable.GetUnderlyingType(field.Type) ?? field.Type;
        return type == typeof(bool) ? "✓"
            : type == typeof(DateTime) || type == typeof(DateTimeOffset) ? new DateTime(2026, 12, 8, 9, 30, 0).ToString("g", CultureInfo.CurrentCulture)
            : type == typeof(DateOnly) ? new DateOnly(2026, 12, 8).ToString("d", CultureInfo.CurrentCulture)
            : type == typeof(Guid) ? Guid.Empty.ToString()
            : type.IsEnum ? Enum.GetNames(type).FirstOrDefault() ?? string.Empty
            : type.IsPrimitive || type == typeof(decimal) ? 42.ToString(CultureInfo.CurrentCulture)
            : EnumLabels.Humanize(field.Name);
    }
}

/// <param name="Label">The field's name in words (<c>HouseBill</c>: House bill).</param>
public sealed record RecordField(string Name, string Label, string? Value);
