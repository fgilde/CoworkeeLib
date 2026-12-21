using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>The words of the schema pages: one per type, mode and outcome, and what a refused request means in plain words.</summary>
public static class SchemaTexts
{
    /// <summary>Someone else changed the schema since it was loaded.</summary>
    public const string Conflict = "concurrency.conflict";

    public static string Type(DynamicPropertyType type) => type switch
    {
        DynamicPropertyType.Text => "Text",
        DynamicPropertyType.LongText => "Multiline text",
        DynamicPropertyType.Number => "Number",
        DynamicPropertyType.Integer => "Integer",
        DynamicPropertyType.Money => "Money",
        DynamicPropertyType.Date => "Date",
        DynamicPropertyType.DateTime => "Date and time",
        DynamicPropertyType.Boolean => "Yes or no",
        DynamicPropertyType.Choice => "Choice",
        DynamicPropertyType.ValueList => "Value list",
        DynamicPropertyType.Reference => "Reference",
        DynamicPropertyType.Files => "Files",
        DynamicPropertyType.Email => "Email",
        DynamicPropertyType.Url => "Web address",
        DynamicPropertyType.TimeSeries => "Time series",
        _ => "Phone",
    };

    public static string Icon(DynamicPropertyType type) => type switch
    {
        DynamicPropertyType.Text => Icons.Material.Outlined.ShortText,
        DynamicPropertyType.LongText => Icons.Material.Outlined.Notes,
        DynamicPropertyType.Number or DynamicPropertyType.Integer => Icons.Material.Outlined.Numbers,
        DynamicPropertyType.Money => Icons.Material.Outlined.Payments,
        DynamicPropertyType.Date or DynamicPropertyType.DateTime => Icons.Material.Outlined.Event,
        DynamicPropertyType.Boolean => Icons.Material.Outlined.ToggleOn,
        DynamicPropertyType.Choice or DynamicPropertyType.ValueList => Icons.Material.Outlined.List,
        DynamicPropertyType.Reference => Icons.Material.Outlined.Link,
        DynamicPropertyType.Files => Icons.Material.Outlined.AttachFile,
        DynamicPropertyType.Email => Icons.Material.Outlined.Email,
        DynamicPropertyType.Url => Icons.Material.Outlined.Language,
        DynamicPropertyType.TimeSeries => Icons.Material.Outlined.StackedLineChart,
        _ => Icons.Material.Outlined.Phone,
    };

    public static string Required(RequiredMode mode) => mode switch
    {
        RequiredMode.No => "Not required",
        RequiredMode.Warn => "Warn when empty",
        _ => "Required",
    };

    public static string Change(DynamicChange change) => change.Kind switch
    {
        DynamicChangeKind.Added => "Added",
        DynamicChangeKind.Removed => "Removed",
        DynamicChangeKind.Renamed => "Renamed",
        DynamicChangeKind.Retyped => "Type changed",
        _ => change.Cosmetic ? "Cosmetic change" : "Changed",
    };

    public static string Status(DynamicSchemaJobStatus status) => status switch
    {
        DynamicSchemaJobStatus.Queued => "Queued",
        DynamicSchemaJobStatus.Running => "Running",
        DynamicSchemaJobStatus.Completed => "Completed",
        _ => "Failed",
    };

    public static string Job(DynamicSchemaJobKind kind) => kind switch
    {
        DynamicSchemaJobKind.Convert => "Convert values",
        DynamicSchemaJobKind.RemoveColumns => "Remove unused columns",
        DynamicSchemaJobKind.Recompute => "Compute formulas again",
        DynamicSchemaJobKind.Delete => "Delete for good",
        _ => "Raise records to the current version",
    };

    public static string Outcome(DynamicSchemaImportOutcome outcome) => outcome switch
    {
        DynamicSchemaImportOutcome.Created => "Created",
        DynamicSchemaImportOutcome.Appended => "Versions added",
        DynamicSchemaImportOutcome.Draft => "Imported as draft",
        DynamicSchemaImportOutcome.Unchanged => "Unchanged",
        _ => "Failed",
    };

    /// <summary>What a refused request means, in the user's language: the codes with a text of their own, else the server's messages.</summary>
    /// <summary>A refused change of a value list, a value or a constant in plain words.</summary>
    public static string DescribeList(ApiException exception, CoworkeeLocalizer l) => exception.Code switch
    {
        Conflict => l["Someone else changed this in the meantime. Close the dialog and open it again."],
        "dynamic.in_use" => l["Schemas use it. Remove it from their properties and formulas first."],
        _ => l[exception.Message],
    };

    public static string Describe(ApiException exception, CoworkeeLocalizer l) => exception.Code switch
    {
        Conflict or "dynamic.stale" => l["Another administrator changed this schema in the meantime. Reload it and repeat your change."],
        "dynamic.busy" => l["The table of this schema is being changed right now. Try again in a moment."],
        "dynamic.duplicate_values" => l["Records have the same value in a property that is to be unique. Change these values first."],
        "dynamic.ddl_failed" => l["The database refused the change of the table. Nothing was published."],
        _ => l[exception.Message],
    };

    /// <summary>Whether the request was refused because the schema changed since it was loaded.</summary>
    public static bool IsConflict(ApiException exception) => exception.Code is Conflict or "dynamic.stale";
}
