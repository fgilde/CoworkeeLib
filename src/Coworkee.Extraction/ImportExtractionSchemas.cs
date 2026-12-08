using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Extraction;
using Coworkee.OData;
using Coworkee.OData.Transfer;
using Coworkee.OData.Transfer.Import;

namespace Coworkee.Extraction;

/// <summary>Schemas of import targets: <c>ExtractionSchema.Of(import, registry)</c>, with the names of lookups as allowed values <c>ExtractionSchema.OfAsync(import, services)</c>.</summary>
public static class ImportExtractionSchemas
{
    /// <summary>The list field of an import schema; every entry is one row.</summary>
    public const string RowsField = "records";

    /// <summary>The most names of a lookup put into the schema as allowed values; with more, the AI writes the name as it finds it.</summary>
    public const int MaxLookupTexts = 200;

    extension(ExtractionSchema)
    {
        /// <summary>
        /// The writable fields of the import as one list of records: a document with one record (an invoice) gives one entry, a list (a price list) one
        /// per line. Labels are the import's, so the column matcher maps the read rows; a lookup (BrandId) is the name of the brand.
        /// </summary>
        public static ExtractionSchema Of(ODataImportRegistration import, ODataEntityRegistry registry) => Build(import, registry, new Dictionary<string, IReadOnlyList<string>?>());

        /// <summary><see cref="Of"/> with the names of each lookup the current user reads (at most <see cref="MaxLookupTexts"/>) as its allowed values.</summary>
        public static async Task<ExtractionSchema> OfAsync(ODataImportRegistration import, IServiceProvider services, CancellationToken cancellationToken = default)
        {
            var registry = (ODataEntityRegistry)services.GetService(typeof(ODataEntityRegistry))!;
            var texts = new Dictionary<string, IReadOnlyList<string>?>();
            foreach (var field in ImportField.Of(import, registry).Where(f => f.Lookup is not null))
            {
                texts[field.Name] = await field.Lookup!.TextsAsync(services, MaxLookupTexts, cancellationToken);
            }

            return Build(import, registry, texts);
        }
    }

    private static ExtractionSchema Build(ODataImportRegistration import, ODataEntityRegistry registry, Dictionary<string, IReadOnlyList<string>?> lookups)
    {
        var fields = ImportField.Of(import, registry).Where(f => !f.KeyOnly).Select(f => Field(f, lookups.GetValueOrDefault(f.Name))).ToList();
        var title = EnumLabels.Humanize(import.EntitySet);
        return new ExtractionSchema
        {
            Key = $"import-{import.EntitySet.ToLowerInvariant()}",
            Title = $"Records of {title}",
            Fields =
            [
                new ExtractionField
                {
                    Name = RowsField,
                    Label = title,
                    Type = ExtractionFieldType.Items,
                    Description = "Every record the document holds: a document about one record gives one entry, a list one entry per line.",
                    Fields = fields,
                },
            ],
        };
    }

    private static ExtractionField Field(ImportField field, IReadOnlyList<string>? lookupTexts)
    {
        var property = field.Property;
        var hint = property?.GetCustomAttribute<ExtractionHintAttribute>();
        var type = field.Underlying;
        var dataType = property?.GetCustomAttribute<DataTypeAttribute>()?.DataType;
        var kind = field.Lookup is not null ? ExtractionFieldType.Text
            : type.IsEnum ? ExtractionFieldType.Enum
            : type == typeof(bool) ? ExtractionFieldType.Boolean
            : type == typeof(decimal) && dataType == DataType.Currency ? ExtractionFieldType.Money
            : type == typeof(DateOnly) || (type == typeof(DateTime) && dataType == DataType.Date) ? ExtractionFieldType.Date
            : type == typeof(DateTime) || type == typeof(DateTimeOffset) ? ExtractionFieldType.DateTime
            : type.IsPrimitive || type == typeof(decimal) ? ExtractionFieldType.Number
            : ExtractionFieldType.Text;
        return new ExtractionField
        {
            Name = field.Name,
            Label = field.Label,
            Type = kind,
            Description = field.Lookup is not null ? $"The name of the {field.Label.ToLowerInvariant()}." : property?.GetCustomAttribute<DescriptionAttribute>()?.Description,
            Required = field.Required,
            AllowedValues = type.IsEnum && field.Lookup is null ? Enum.GetNames(type) : lookupTexts,
            Aliases = hint?.Aliases is { Length: > 0 } aliases ? aliases : null,
            Examples = hint?.Examples is { Length: > 0 } examples ? examples : null,
            FormatHint = hint?.Format ?? (type == typeof(TimeSpan) || type == typeof(TimeOnly) ? "hh:mm:ss" : null),
        };
    }
}
