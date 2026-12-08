using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Cli.Spec;
using Coworkee.Studio.Localization;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.ViewModels;

public sealed partial class ArchitectureStep : StepViewModel
{
    // in the order of the page, under the AI assistant
    private static readonly (string Group, string Description, string Icon)[] GroupInfo =
    [
        (OptionCatalog.Infrastructure, "Containers and services the Aspire app host starts next to your app.", "Icon.Server"),
        (OptionCatalog.General, "What the solution starts with.", "Icon.Cube"),
        (OptionCatalog.Modules, "Feature modules: each is a NuGet package with its pages, permissions and tables.", "Icon.Puzzle"),
        (OptionCatalog.Code, "How the CLI generates the code of your entities.", "Icon.Code"),
        (OptionCatalog.Tooling, "Files next to the code: a CI workflow and a dev container.", "Icon.Console"),
    ];

    /// <summary>Database, Redis and the monitoring tools: the choices that decide how the app runs, first of the infrastructure.</summary>
    public static readonly string[] Highlighted = ["database", "redis", "grafana", "signoz", "webDataStudio", "aspireUI"];

    // the AI assistant module with its provider, model and endpoint: the section on top of the page
    private static readonly string[] AiOptions = ["ai", "aiProvider", "aiModel", "aiEndpoint"];

    // on the Basics page: the title, the git repository and the GitHub repository
    private static readonly string[] Elsewhere = ["title", .. BasicsStep.OptionIds];

    public ArchitectureStep(MainViewModel main)
        : base(main)
    {
        Presets = [.. Preset.All.Select(p => new PresetViewModel(p))];
        Ai = new AiSetupViewModel(main);
        var cards = main.Options.Values.Where(o => !Elsewhere.Contains(o.Id) && !LanguagesStep.Ids.Contains(o.Id) && !AiOptions.Contains(o.Id)).ToList();
        Groups = [.. GroupInfo.Select(g => new OptionGroupViewModel(g.Group, g.Description, g.Icon,
            [.. cards.Where(o => GroupOf(o.Option) == g.Group).SelectMany(o => Follow(o, cards)).OrderBy(o => Highlighted.Contains(o.Id) ? Array.IndexOf(Highlighted, o.Id) : Highlighted.Length)]))];
        IsList = main.Settings.ArchitectureList;
    }

    // a switch that only works with one of another group (Kibana with the search) is shown right after it, so it is seen when it becomes usable
    private static string GroupOf(CliOption option) =>
        option.DependsOn is { Values.Length: 0 } need && OptionCatalog.Find(need.Option) is { } parent ? GroupOf(parent) : option.Group;

    private static IEnumerable<OptionViewModel> Follow(OptionViewModel option, List<OptionViewModel> cards) =>
        option.Option.DependsOn is { Values.Length: 0 } need && OptionCatalog.Find(need.Option)!.Group != option.Option.Group ? []
            : [option, .. cards.Where(c => c.Option.DependsOn is { Values.Length: 0 } d && d.Option == option.Id && c.Option.Group != option.Option.Group)];

    protected override string TitleText => "Architecture";

    protected override string SubtitleText => "App type, modules and infrastructure, with what each choice brings and costs.";

    protected override string PitchText => "Start from a preset, then fine-tune. Every module is a package of its own; the Aspire app host starts exactly the containers your choices need.";

    public override string Icon => "Icon.Layers";

    public IReadOnlyList<PresetViewModel> Presets { get; }

    /// <summary>Infrastructure, general, modules, code and tooling, in the order of the page.</summary>
    public IReadOnlyList<OptionGroupViewModel> Groups { get; }

    /// <summary>Keycloak, the storage and the other services, after the <see cref="Highlighted"/> ones.</summary>
    public OptionGroupViewModel InfrastructureGroup => Groups.Single(g => g.Name == OptionCatalog.Infrastructure);

    /// <summary>Provider, model, endpoint and key of the AI assistant.</summary>
    public AiSetupViewModel Ai { get; }

    /// <summary>The switch of the AI assistant module, in the head of its section.</summary>
    public OptionViewModel AiModule => Main.Option("ai");

    /// <summary>Narrows the cards to those whose texts contain it and marks it in them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilter))]
    public partial string? Filter { get; set; }

    public bool HasFilter => !string.IsNullOrWhiteSpace(Filter);

    /// <summary>False while the filter matches nothing of the AI assistant (its texts, the providers, model and endpoint).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NothingFound))]
    public partial bool AiShown { get; set; } = true;

    public bool NothingFound => !AiShown && Groups.All(g => !g.IsShown);

    public string NothingFoundText => L.Format("No option matches “{0}”.", Filter?.Trim() ?? string.Empty);

    /// <summary>Rows instead of cards: one line per option with its switch, the description shortened. Remembered in the settings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ViewIndex))]
    public partial bool IsList { get; set; }

    /// <summary>The switch between cards (0) and rows (1).</summary>
    public int ViewIndex
    {
        get => IsList ? 1 : 0;
        set => IsList = value == 1;
    }

    [ObservableProperty]
    public partial SolutionSummary Summary { get; set; } = new([], [], []);

    public string SummaryHeadline => L.Format("{0} projects · {1} containers · {2} packages", Summary.Projects.Count, Summary.Containers.Count, Summary.Packages.Count);

    public override bool Owns(string error) =>
        error.StartsWith("options.", StringComparison.Ordinal)
        || Groups.SelectMany(g => g.Options).Select(o => o.Id).Concat(AiOptions).Any(id => error.StartsWith(id + ":", StringComparison.Ordinal));

    [RelayCommand]
    public void ClearFilter() => Filter = null;

    partial void OnFilterChanged(string? value)
    {
        foreach (var group in Groups)
        {
            group.Filter(value);
        }

        var query = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        AiModule.Query = query;
        AiShown = query is null
            || AiOptions.Any(id => Main.Option(id).Matches(query))
            || Ai.Providers.Any(p => p.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        OnPropertyChanged(nameof(NothingFound));
        OnPropertyChanged(nameof(NothingFoundText));
    }

    partial void OnIsListChanged(bool value)
    {
        if (Main.Settings.ArchitectureList != value)
        {
            Main.Settings.ArchitectureList = value;
            Main.SaveSettings();
        }
    }

    [RelayCommand]
    public void ApplyPreset(PresetViewModel preset)
    {
        foreach (var (id, value) in preset.Preset.Values)
        {
            Main.Option(id).Value = value;
        }
    }

    [RelayCommand]
    public void ResetOptions()
    {
        foreach (var option in Groups.SelectMany(g => g.Options))
        {
            option.Reset();
        }
    }

    public override void Refresh()
    {
        Summary = SolutionSummary.For(Main.ToSpec());
        OnPropertyChanged(nameof(SummaryHeadline));
        ExplainInfrastructure();
        Ai.Refresh();
        foreach (var preset in Presets)
        {
            preset.IsActive = preset.Preset.Values.All(v => Main.Option(v.Key).Value == v.Value);
        }
    }

    private void ExplainInfrastructure()
    {
        var database = Main.Option("database").Value;
        Main.Option("database").Note = database switch
        {
            "sqlServer" => "SQL Server container (about 2 GB of RAM). No backups from the admin pages: use those of SQL Server or Azure SQL.",
            "sqlite" => "No container: one file under .data. One writer at a time, background jobs kept in memory and no backups. For demos and one machine.",
            _ => "PostgreSQL container. Every module works, backups and restore from the admin pages included.",
        };

        var provider = Main.Option("aiProvider");
        provider.IsAvailable = Main.Option("ai").IsOn;
        provider.Note = !provider.IsAvailable ? "Only used with the AI assistant module; switch it on above."
            : provider.Value switch
            {
                "ollama" => "Adds an Ollama container that pulls the model (several GB) on the first start; no key needed.",
                "lmStudio" => "LM Studio runs on this machine: start its server and load a model; no key needed.",
                "azureOpenAI" or "openAICompatible" => "Endpoint and model here or in the user secrets of the app host (Parameters:ai-endpoint, ai-model); the key in Parameters:ai-apikey.",
                _ => "Key in the user secrets of the app host (Parameters:ai-apikey) or later on the AI page of the app.",
            };

        Main.Option("redis").Note = Main.Option("redis").IsOn
            ? "Ready to scale out: several api and web instances share realtime messages, presence, caches and sessions."
            : "Each process keeps its own state: fine for one instance, but realtime messages and sessions do not cross instances.";
    }
}
