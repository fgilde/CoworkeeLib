using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.Components.Data.Import;

/// <summary>What the steps of the import wizard decided so far; the steps share one instance.</summary>
public sealed class ImportWizardState(ImportTargetDto target)
{
    public ImportTargetDto Target { get; } = target;

    public ImportSheetDto? Sheet { get; private set; }

    /// <summary>The field of each column of <see cref="Sheet"/>, null to ignore it.</summary>
    public List<string?> Columns { get; private set; } = [];

    /// <summary>Fields computed from the cells of a row (<see cref="ImportSettings.Expressions"/>); a field is filled by a column or by a formula.</summary>
    public List<MappingRule> Expressions { get; private set; } = [];

    public ImportMode Mode { get; set; }

    public string? KeyField { get; set; }

    public string? Culture { get; set; }

    public ImportParseOptions Parse { get; private set; } = new();

    public ImportPreviewDto? Preview { get; set; }

    public DataTransferJobDto? Job { get; set; }

    public bool IsText => Sheet?.Delimiter is not null;

    /// <summary>A PDF or picture whose records the AI read: it has no header row to switch.</summary>
    public bool IsDocument => Sheet is { } sheet && Target.DocumentExtensions?.Contains(Path.GetExtension(sheet.FileName), StringComparer.OrdinalIgnoreCase) == true;

    public IEnumerable<ImportFieldDto> MissingRequired => Target.Fields.Where(f => f.Required && !Columns.Contains(f.Name) && Computed.All(e => e.Target != f.Name));

    /// <summary>The computed fields with a field and a formula.</summary>
    public IReadOnlyList<MappingRule> Computed => [.. Expressions.Where(e => e.Target.Length > 0 && !string.IsNullOrWhiteSpace(e.Formula)).Select(e => e with { Formula = e.Formula.Trim() })];

    public ImportSettings Settings(bool dryRun = false) =>
        new(Columns, Mode, Mode == ImportMode.Create ? null : KeyField, string.IsNullOrWhiteSpace(Culture) ? null : Culture.Trim(), Parse, dryRun)
        {
            Expressions = Computed is { Count: > 0 } computed ? computed : null,
        };

    /// <summary>Adds (index -1) or changes a computed field; a field computed is no longer the field of a column.</summary>
    public void SetExpression(int index, MappingRule expression)
    {
        if (index < 0)
        {
            Expressions.Add(expression);
        }
        else
        {
            Expressions[index] = expression;
        }

        if (expression.Target.Length > 0 && Columns.IndexOf(expression.Target) is >= 0 and var column)
        {
            Columns[column] = null;
        }

        Preview = null;
    }

    public void RemoveExpression(int index)
    {
        Expressions.RemoveAt(index);
        Preview = null;
    }

    /// <summary>A newly read file: its suggested fields, unless the columns of the same headers were mapped already.</summary>
    public void Apply(ImportSheetDto sheet)
    {
        var previous = Mapped();
        Sheet = sheet;
        Parse = new ImportParseOptions(sheet.Delimiter, sheet.Encoding, sheet.HasHeader);
        Columns = [.. sheet.Columns.Select(c => previous.TryGetValue(c.Header, out var field) ? field : c.SuggestedField)];
        Preview = null;
    }

    public void SetColumn(int index, string? field)
    {
        for (var i = 0; i < Columns.Count; i++)
        {
            if (field is not null && Columns[i] == field)
            {
                Columns[i] = null;
            }
        }

        Columns[index] = field;
        // a field mapped from a column is not computed as well
        Expressions = [.. Expressions.Where(e => field is null || e.Target != field)];
        Preview = null;
    }

    /// <summary>Maps the columns whose header the profile knows and takes its mode, key and language.</summary>
    public void Apply(ImportProfileDto profile)
    {
        if (Sheet is null)
        {
            return;
        }

        Columns = [.. Sheet.Columns.Select(c => profile.Columns.TryGetValue(c.Header, out var field) && Target.Fields.Any(f => f.Name == field) ? field : null)];
        Expressions = [.. profile.Expressions.Where(e => Target.Fields.Any(f => f.Name == e.Target && !f.KeyOnly) && !Columns.Contains(e.Target))];
        (Mode, KeyField, Culture) = (Target.CanUpdate ? profile.Mode : ImportMode.Create, profile.KeyField, profile.Culture);
        Preview = null;
    }

    public SaveImportProfileRequest Profile(string name) => new(name, Mapped(), Mode, KeyField, Culture) { Expressions = Computed };

    private Dictionary<string, string> Mapped() =>
        Sheet is null
            ? []
            : Sheet.Columns.Where(c => c.Index < Columns.Count && Columns[c.Index] is not null).GroupBy(c => c.Header).ToDictionary(g => g.Key, g => Columns[g.First().Index]!);
}
