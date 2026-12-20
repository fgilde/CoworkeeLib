using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Documents;

/// <summary>
/// The <see cref="ExtractionSchema"/> of a schema version: one list field <see cref="RecordsField"/> (a document can hold several records) with
/// a field per property marked <see cref="DynamicPropertyAi.FromDocuments"/> and its hints, the labels of a value list as known values and the
/// reference pictures of the property.
/// </summary>
public static class DocumentImportSchema
{
    /// <summary>The list field of the extracted records.</summary>
    public const string RecordsField = "records";

    public const string Instructions =
        "Each record the document holds is one entry of \"records\". Most documents hold one record; give several only when the document clearly lists several of them (e.g. one per row of a table of shipments).";

    /// <summary>The key the extraction of a version is stored under, next to the document.</summary>
    public static string Key(string schemaKey, int version) => $"dynamic-{schemaKey}-{version}";

    /// <summary>The extracted field that holds the currency of a money property.</summary>
    public static string CurrencyField(DynamicPropertyDefinition property) => property.Name + "Currency";

    /// <summary>Whether the import reads the property from documents: marked so, a type a document can hold, not computed.</summary>
    public static bool Extracts(DynamicPropertyDefinition property) =>
        property.Ai is { FromDocuments: true } && property.Formula is null && Type(property) is not null;

    public static IReadOnlyList<DynamicPropertyDefinition> Properties(DynamicSchemaDefinition definition) => [.. definition.Properties.Where(Extracts).OrderBy(p => p.Order)];

    /// <summary>The extraction schema of <paramref name="version"/> of the set, with the labels of its value lists and its reference pictures.</summary>
    public static async Task<ExtractionSchema> BuildAsync(CoworkeeDbContext db, DynamicSetModel set, int version, CancellationToken cancellationToken)
    {
        var properties = Properties(set.Definition(version));
        var lists = await CandidatesAsync(db, properties, cancellationToken);
        var ids = properties.Select(p => p.Id).ToList();
        var pictures = await db.Set<DynamicReferenceImage>().AsNoTracking().Where(i => i.SchemaKey == set.Schema.Key && ids.Contains(i.PropertyId))
            .OrderBy(i => i.CreatedAt).Select(i => new { i.Id, i.PropertyId, i.RegionX, i.RegionY, i.RegionWidth, i.RegionHeight, i.Hint }).ToListAsync(cancellationToken);
        var fields = new List<ExtractionField>();
        foreach (var property in properties)
        {
            var references = pictures.Where(p => p.PropertyId == property.Id).Take(ExtractionField.MaxReferences)
                .Select(p => new ExtractionReference(DocumentImportSources.ReferenceKind, p.Id.ToString(), Region(p.RegionX, p.RegionY, p.RegionWidth, p.RegionHeight), p.Hint))
                .ToList();
            fields.Add(new ExtractionField
            {
                Name = property.Name,
                Label = Text(property.Titles) ?? property.Name,
                Type = Type(property)!.Value,
                Description = property.Ai?.Description ?? Text(property.Descriptions),
                Required = property.Required == RequiredMode.Block,
                AllowedValues = property.Type switch
                {
                    DynamicPropertyType.Choice => property.Choices?.Select(c => c.Value).ToList(),
                    DynamicPropertyType.ValueList => lists[property.ValueList!].Select(c => c.Label).ToList(),
                    _ => null,
                },
                OpenValues = property.Type == DynamicPropertyType.ValueList,
                Aliases = property.Ai?.Aliases,
                Examples = property.Ai?.Examples,
                FormatHint = property.Ai?.FormatHint,
                References = references.Count > 0 ? references : null,
            });
            if (property.Type == DynamicPropertyType.Money)
            {
                fields.Add(new ExtractionField { Name = CurrencyField(property), Label = $"{Text(property.Titles) ?? property.Name} (currency)", FormatHint = "ISO 4217 code, e.g. EUR" });
            }
        }

        return new ExtractionSchema
        {
            Key = Key(set.Schema.Key, version),
            Title = Text(JsonSerializer.Deserialize<Dictionary<string, string>>(set.Schema.Titles, DynamicDefinitionJson.Options)) ?? set.Schema.Key,
            Instructions = Instructions,
            Fields = [new ExtractionField { Name = RecordsField, Label = "Records", Type = ExtractionFieldType.Items, Fields = fields }],
        };
    }

    /// <summary>The values of the lists the properties name, as the matcher compares them (label, aliases, texts of the match-key attributes).</summary>
    internal static async Task<Dictionary<string, List<MatchCandidate>>> CandidatesAsync(CoworkeeDbContext db, IEnumerable<DynamicPropertyDefinition> properties, CancellationToken cancellationToken)
    {
        var keys = properties.Where(p => p.Type == DynamicPropertyType.ValueList && p.ValueList is not null).Select(p => p.ValueList!).Distinct().ToList();
        var result = keys.ToDictionary(k => k, _ => new List<MatchCandidate>(), StringComparer.Ordinal);
        if (keys.Count == 0)
        {
            return result;
        }

        var lists = await db.Set<DynamicValueList>().AsNoTracking().Where(l => keys.Contains(l.Key)).ToListAsync(cancellationToken);
        var listIds = lists.Select(l => l.Id).ToList();
        var values = await db.Set<DynamicListValue>().AsNoTracking().Where(v => listIds.Contains(v.ListId)).OrderBy(v => v.Order).ThenBy(v => v.Label).ToListAsync(cancellationToken);
        foreach (var list in lists)
        {
            var matchKeys = (JsonSerializer.Deserialize<List<DynamicListAttribute>>(list.Attributes, DynamicDefinitionJson.Options) ?? []).Where(a => a.MatchKey).Select(a => a.Name).ToList();
            result[list.Key].AddRange(values.Where(v => v.ListId == list.Id).Select(v => new MatchCandidate(
                v.Id, v.Label, JsonSerializer.Deserialize<List<string>>(v.Aliases, DynamicDefinitionJson.Options) ?? [], KeysOf(v.Attributes, matchKeys))));
        }

        return result;
    }

    private static List<string> KeysOf(string attributes, List<string> matchKeys)
    {
        if (matchKeys.Count == 0)
        {
            return [];
        }

        using var json = JsonDocument.Parse(attributes);
        return [.. matchKeys.Select(k => json.RootElement.TryGetProperty(k, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : null).OfType<string>()];
    }

    private static ExtractionFieldType? Type(DynamicPropertyDefinition property) => property.Type switch
    {
        DynamicPropertyType.Text or DynamicPropertyType.LongText or DynamicPropertyType.Email or DynamicPropertyType.Url or DynamicPropertyType.Phone
            or DynamicPropertyType.ValueList => ExtractionFieldType.Text,
        DynamicPropertyType.Number or DynamicPropertyType.Integer => ExtractionFieldType.Number,
        DynamicPropertyType.Money => ExtractionFieldType.Money,
        DynamicPropertyType.Date => ExtractionFieldType.Date,
        DynamicPropertyType.DateTime => ExtractionFieldType.DateTime,
        DynamicPropertyType.Boolean => ExtractionFieldType.Boolean,
        DynamicPropertyType.Choice when property.Choices is { Count: > 0 } => ExtractionFieldType.Enum,
        _ => null,
    };

    private static ExtractionRegion? Region(double? x, double? y, double? width, double? height) =>
        x is { } left && y is { } top && width is { } w && height is { } h ? new ExtractionRegion(left, top, w, h) : null;

    // English first: the AI reads it best; else any language the schema has
    private static string? Text(IReadOnlyDictionary<string, string>? texts) =>
        texts is null ? null : texts.GetValueOrDefault("en") ?? texts.Values.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
}
