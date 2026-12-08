using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Cli.Spec;
using Coworkee.Studio.Localization;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.ViewModels;

/// <summary>One option of the catalog with its value as the CLI spells it ("true", a choice, a color, a path or null).</summary>
public sealed partial class OptionViewModel : ObservableObject
{
    public OptionViewModel(CliOption option)
    {
        Option = option;
        Choices = option.Choices?.Select(c => new ChoiceViewModel(c.Value, c.Description, c.InfoUrl)).ToList() ?? [];
        MultiChoices = option.Kind == OptionKind.Multi ? [.. Choices.Select(c => new MultiChoiceViewModel(this, c))] : [];
        Value = option.Default;
    }

    public event Action? Changed;

    public CliOption Option { get; }

    [ObservableProperty]
    public partial string? Value { get; set; }

    /// <summary>False while another choice rules the option out (backups off Postgres, a provider without the AI assistant).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUsable))]
    public partial bool IsAvailable { get; set; } = true;

    /// <summary>The dependency that rules the option out (the AirWorks packages without AirWorks), null while it matters.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRelevant), nameof(IsUsable), nameof(UnmetText))]
    public partial OptionDependency? Unmet { get; set; }

    /// <summary>False while <see cref="Unmet"/> rules the option out: the card is disabled, its tooltip says why, and the option stays out of the spec.</summary>
    public bool IsRelevant => Unmet is null;

    public bool IsUsable => IsAvailable && IsRelevant;

    public string? UnmetText => Unmet is not { } need ? null
        : need.Values.Length == 0 ? L.Format("Only used with {0}: switch it on first.", L.Get(OptionCatalog.Find(need.Option)!.Title))
        : L.Format("Only used with {0}: {1}.", L.Get(OptionCatalog.Find(need.Option)!.Title), string.Join(" / ", need.Values.Select(v => new ChoiceViewModel(v, string.Empty).Label)));

    /// <summary>What the current value means for the solution (English, the key of <see cref="NoteText"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(NoteText))]
    public partial string? Note { get; set; }

    public bool HasNote => Note is not null;

    public string? NoteText => Note is null ? null : L.Get(Note);

    public string Id => Option.Id;

    public string Title => L.Get(Option.Title);

    public string Description => L.Get(Option.Description);

    public string WhenToUse => L.Get(Option.WhenToUse);

    public IReadOnlyList<string> Pros => [.. Option.Pros.Where(p => p != "None").Select(L.Get)];

    public IReadOnlyList<string> Cons => [.. Option.Cons.Where(c => c != "None").Select(L.Get)];

    public bool HasPros => Pros.Count > 0;

    public bool HasCons => Cons.Count > 0;

    public string Flag => Option.Flag;

    /// <summary>Opens an address in the browser (the info link of the option).</summary>
    public Action<string>? Open { get; init; }

    public string Icon => OptionLooks.Icon(Id);

    /// <summary>The logo of the chosen product (PostgreSQL, RabbitMQ) or of the option's own (Grafana, SigNoz); null shows <see cref="Icon"/>.</summary>
    public Brand? Brand => (IsChoice ? Choice?.Brand : null) ?? Brand.For(Id);

    public bool HasBrand => Brand is not null;

    /// <summary>A brand drawn as a white logo on its color.</summary>
    public bool HasBrandLogo => Brand is { HasLogo: true };

    /// <summary>A brand shown with its colored app icon (WebDataStudio, AspireUI, AirWorks, Midway).</summary>
    public bool HasBrandImage => Brand is { HasImage: true };

    /// <summary>The text of the filter box of the architecture page, highlighted in the card.</summary>
    [ObservableProperty]
    public partial string? Query { get; set; }

    /// <summary>True when the query is empty or in one of the texts of the card (title, switch, package, description, when to use, pros, cons, choices).</summary>
    public bool Matches(string? query) =>
        string.IsNullOrWhiteSpace(query)
        || new[] { Title, Flag, Id, Package, Description, WhenToUse }.Concat(Pros).Concat(Cons).Any(t => t?.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase) == true)
        || Choices.Any(c => c.Matches(query.Trim()));

    /// <summary>The website of the option, or of the product of the chosen choice (PostgreSQL, RabbitMQ).</summary>
    public string? InfoUrl => (IsChoice ? Choice?.InfoUrl : null) ?? Option.InfoUrl;

    public bool HasInfo => InfoUrl is not null;

    public string InfoText => L.Format("More about {0}", IsChoice && Choice is { InfoUrl: not null } choice ? choice.Label : Title);

    [RelayCommand]
    public void OpenInfo()
    {
        if (InfoUrl is { } url)
        {
            Open?.Invoke(url);
        }
    }

    public string? Package => Option.Package;

    public bool HasPackage => Option.Package is not null;

    public string DefaultText => L.Format("Default: {0}", Option.Default ?? "-");

    public bool IsBool => Option.Kind == OptionKind.Bool;

    public bool IsChoice => Option.Kind == OptionKind.Choice;

    public bool IsMulti => Option.Kind == OptionKind.Multi;

    public bool IsText => Option.Kind == OptionKind.Text;

    /// <summary>The value of a text option; empty means none.</summary>
    public string? Text
    {
        get => Value;
        set => Value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public IReadOnlyList<ChoiceViewModel> Choices { get; }

    public IReadOnlyList<MultiChoiceViewModel> MultiChoices { get; }

    /// <summary>Checks or unchecks a choice of a multi option, keeping the catalog order.</summary>
    public void Toggle(string choice, bool on)
    {
        var selected = (Value is { } value ? SpecOptions.List(value) : []).Where(c => c != choice).Concat(on ? [choice] : []).ToHashSet();
        var ordered = Choices.Select(c => c.Value).Where(selected.Contains).ToList();
        Value = ordered.Count == 0 ? null : string.Join(",", ordered);
    }

    public bool IsOn
    {
        get => Value == "true";
        set => Value = value ? "true" : "false";
    }

    public ChoiceViewModel? Choice
    {
        get => Choices.FirstOrDefault(c => c.Value == Value);
        set
        {
            if (value is not null)
            {
                Value = value.Value;
            }
        }
    }

    public bool IsChanged => Value != Option.Default;

    public void Reset() => Value = Option.Default;

    partial void OnValueChanged(string? value)
    {
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Choice));
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(InfoUrl));
        OnPropertyChanged(nameof(HasInfo));
        OnPropertyChanged(nameof(InfoText));
        OnPropertyChanged(nameof(Brand));
        OnPropertyChanged(nameof(HasBrand));
        OnPropertyChanged(nameof(HasBrandLogo));
        OnPropertyChanged(nameof(HasBrandImage));
        foreach (var choice in MultiChoices)
        {
            choice.Refresh();
        }

        Changed?.Invoke();
    }
}
