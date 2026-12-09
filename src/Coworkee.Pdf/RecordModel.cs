using System.Globalization;
using Coworkee.Contracts.Data;
using Coworkee.OData.Transfer;

namespace Coworkee.Pdf;

/// <summary>
/// The model of a document template bound to a set: <c>title</c> (the record's display property such as its name, else its key), <c>set</c> (the set's title
/// in the reader's language), <c>key</c>, <c>generated</c> (when, in UTC, as text), <c>fields</c> (each with <c>name</c>, <c>label</c>, <c>value</c> and
/// <c>raw</c>, in the order of the set's export columns), <c>record</c>, the values for people by field (<c>record.house_bill</c> for <c>HouseBill</c>) and
/// <c>raw</c>, the values as they are stored by field (<c>raw.weight</c> is a number, <c>raw.created_at</c> a date to format with Scriban's
/// <c>date.to_string</c>). Values for people are in the reader's language (<see cref="ReadableValues"/>): numbers without trailing zeros (money with two
/// places), times in UTC with "UTC", Yes and No. Only fields the user may read are in it.
/// </summary>
public sealed record RecordModel(string Title, string Set, string Key, string Generated, IReadOnlyList<RecordField> Fields)
{
    public IReadOnlyDictionary<string, object?> Record => Fields.GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (object?)g.First().Value);

    public IReadOnlyDictionary<string, object?> Raw => Fields.GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Raw);

    /// <param name="set">The set's title in the reader's language.</param>
    internal static RecordModel From(string set, DataRecord record, DateTimeOffset now) =>
        new(record.Title ?? record.Key, set, record.Key, Stamp(now),
            [.. record.Fields.Select(f => new RecordField(f.Name, f.Label ?? EnumLabels.Humanize(f.Name), f.Text) { Raw = f.Value })]);

    /// <summary>A record of the set with a sample value per field, for the editor's test data.</summary>
    internal static RecordModel Sample(string set, IReadOnlyList<DataRecordField> fields, DateTimeOffset now) =>
        From(set, new DataRecord("1", [.. fields.Select(f => f.With(SampleValue(f)))]) { Title = fields.FirstOrDefault(f => f.Type == typeof(string)) is { } text ? Words(text) : null },
            now);

    /// <summary>A sample record (a product) for the <c>SampleModel</c> of a template bound to a set; a template of one set previews a record of that set instead.</summary>
    public static RecordModel Sample() => new("Espresso machine", "Products", "1", "2026-12-08 09:30 UTC",
    [
        new("Name", "Name", "Espresso machine") { Raw = "Espresso machine" }, new("Brand", "Brand", "Brewster") { Raw = "Brewster" },
        new("Price", "Price", "349.00") { Raw = 349.00m }, new("InStock", "In stock", "Yes") { Raw = true },
    ]);

    internal static string Stamp(DateTimeOffset now) => now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";

    private static object SampleValue(DataRecordField field)
    {
        var type = Nullable.GetUnderlyingType(field.Type) ?? field.Type;
        return type == typeof(bool) ? true
            : type == typeof(DateTimeOffset) ? new DateTimeOffset(2026, 12, 8, 9, 30, 0, TimeSpan.Zero)
            : type == typeof(DateTime) ? new DateTime(2026, 12, 8, 9, 30, 0, DateTimeKind.Utc)
            : type == typeof(DateOnly) ? new DateOnly(2026, 12, 8)
            : type == typeof(TimeOnly) ? new TimeOnly(9, 30)
            : type == typeof(Guid) ? Guid.Empty
            : type.IsEnum ? Enum.GetValues(type).Cast<object>().FirstOrDefault() ?? 0
            : type == typeof(decimal) ? 42m
            : type.IsPrimitive ? Convert.ChangeType(42, type, CultureInfo.InvariantCulture)
            : Words(field);
    }

    private static string Words(DataRecordField field) => field.Label ?? EnumLabels.Humanize(field.Name);
}

/// <param name="Label">The field's name for people in the reader's language: its [Display] name, else its name in words (<c>HouseBill</c>: House bill).</param>
/// <param name="Value">The value for people, in the reader's language.</param>
public sealed record RecordField(string Name, string Label, string? Value)
{
    /// <summary>The value as it is stored: a number, date, flag or text.</summary>
    public object? Raw { get; init; }
}
