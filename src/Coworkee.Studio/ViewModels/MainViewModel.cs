using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Cli.Spec;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Localization;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly string? _settingsFile;
    private bool _loading = true;

    public MainViewModel(StudioSettings settings, Generator generator, Dialogs? dialogs = null, string? settingsFile = null)
    {
        Settings = settings;
        Generator = generator;
        Dialogs = dialogs ?? new Dialogs();
        _settingsFile = settingsFile;
        Options = OptionCatalog.All.ToDictionary(o => o.Id, o => new OptionViewModel(o) { Open = url => Dialogs.Open(url) });
        foreach (var option in Options.Values)
        {
            option.Changed += SpecChanged;
        }

        Welcome = new WelcomeStep(this);
        Basics = new BasicsStep(this);
        Branding = new BrandingStep(this);
        SignIn = new SignInStep(this);
        Architecture = new ArchitectureStep(this);
        Languages = new LanguagesStep(this);
        Entities = new EntitiesStep(this);
        Users = new UsersStep(this);
        Review = new ReviewStep(this);
        Generate = new GenerateStep(this);
        Update = new UpdateViewModel(this);
        Apps = new MyAppsViewModel(this);
        Gallery = new GalleryViewModel(this);
        Extensions = new ExtensionsViewModel(this, Processes.RunAsync, SharedHttp, IdeFolders.ForCurrentOs());
        Assistant = new AssistantViewModel(this);
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Page) or nameof(ExistingApp))
            {
                Assistant.ContextChanged();
            }
        };
        Steps = [Welcome, Basics, Branding, SignIn, Architecture, Languages, Entities, Users, Review, Generate];
        Current = Welcome;
        _loading = false;
        UpdateStates();
        SpecChanged();
    }

    public event Action? LanguageChanged;

    public StudioSettings Settings { get; }

    public Generator Generator { get; }

    public Dialogs Dialogs { get; }

    public IReadOnlyDictionary<string, OptionViewModel> Options { get; }

    /// <summary>The key of the AI provider: never in the spec or the settings, only written to the user secrets of the created app host.</summary>
    public string? AiApiKey { get; set; }

    public WelcomeStep Welcome { get; }

    public BasicsStep Basics { get; }

    public BrandingStep Branding { get; }

    public SignInStep SignIn { get; }

    public ArchitectureStep Architecture { get; }

    public LanguagesStep Languages { get; }

    public EntitiesStep Entities { get; }

    public UsersStep Users { get; }

    public ReviewStep Review { get; }

    public GenerateStep Generate { get; }

    public UpdateViewModel Update { get; }

    public MyAppsViewModel Apps { get; }

    public GalleryViewModel Gallery { get; }

    /// <summary>The assistant panel: an installed AI coding tool with coworkee mcp.</summary>
    public AssistantViewModel Assistant { get; }

    /// <summary>The IDE extensions page; tests put one with fake installs in.</summary>
    public ExtensionsViewModel Extensions { get; set; }

    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>My apps or the gallery over the wizard; null shows the wizard.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPage), nameof(WideHero))]
    public partial object? Page { get; set; }

    public bool HasPage => Page is not null;

    public bool WideHero => IsWelcome && !HasPage;

    public IReadOnlyList<StepViewModel> Steps { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentIndex), nameof(IsWelcome), nameof(CanGoBack), nameof(CanGoNext), nameof(NextText), nameof(ProgressText), nameof(Progress), nameof(ShowFooter), nameof(WideHero))]
    public partial StepViewModel Current { get; set; }

    [ObservableProperty]
    public partial bool IsForward { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrors), nameof(ErrorSummary))]
    public partial IReadOnlyList<string> Errors { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpecName), nameof(HasSpecPath))]
    public partial string? SpecPath { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    /// <summary>The folder of the existing app the wizard changes (Open existing app); null while it designs a new one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExistingApp), nameof(NextText))]
    public partial string? ExistingApp { get; set; }

    public bool IsExistingApp => ExistingApp is not null;

    partial void OnExistingAppChanged(string? value) => SpecChanged();

    // the existing app as it was opened (or created): the changes on Review are the difference to it
    private AppSpec? _opened;

    /// <summary>Options whose value in the app's .coworkee/app.json was out of date: the wizard took them from the app's packages.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Corrected { get; set; } = [];

    [ObservableProperty]
    public partial bool IsHelpOpen { get; set; }

    [ObservableProperty]
    public partial int HelpTab { get; set; }

    public int CurrentIndex => Steps.ToList().IndexOf(Current);

    public bool IsWelcome => Current == Welcome;

    public bool ShowFooter => Current != Welcome;

    public bool CanGoBack => CurrentIndex > 0 && !Generate.IsRunning;

    public bool CanGoNext => CurrentIndex < Steps.Count - 1 && Current.CanContinue && !Generate.IsRunning;

    public string NextText => L.Get(Current != Review ? "Next" : IsExistingApp ? "Show the changes" : "Create the app");

    public string ProgressText => L.Format("Step {0} of {1}", CurrentIndex + 1, Steps.Count);

    public double Progress => Steps.Count < 2 ? 0 : 100d * CurrentIndex / (Steps.Count - 1);

    public bool HasErrors => Errors.Count > 0;

    public string ErrorSummary => Errors.Count == 0 ? L.Get("Ready to create") : L.Format("{0} problems to fix", Errors.Count);

    public string AppTitle => Options["title"].Value is { Length: > 0 } title ? title : Basics.Name is { Length: > 0 } name ? name : L.Get("New app");

    public string? SpecName => SpecPath is null ? null : Path.GetFileName(SpecPath);

    public bool HasSpecPath => SpecPath is not null;

    /// <summary>The informational version without the git hash; static, so the splash shows it before the view model exists.</summary>
    public static string StudioVersion { get; } = typeof(MainViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.1.0";

    public string Version => StudioVersion;

    public string ThemeMode => Settings.Theme is { Length: > 0 } theme ? theme : "System";

    public string ThemeModeText => L.Get(ThemeMode switch { "Light" => "Light", "Dark" => "Dark", _ => "Follow the system" });

    public int LanguageIndex
    {
        get => L.Languages.Select(l => l.Code).ToList().IndexOf(Settings.Language ?? "") + 1;
        set => SetLanguage(value > 0 && value <= L.Languages.Count ? L.Languages[value - 1].Code : null);
    }

    public string LanguageCode => L.Language.ToUpperInvariant();

    /// <summary>The chosen language for the menu of the title bar: its code, or "system".</summary>
    public string LanguageSetting => Settings.Language is { Length: > 0 } code ? code : "system";

    public string? CliPath
    {
        get => Settings.CliPath;
        set => UpdateSetting(() => Settings.CliPath = Blank(value));
    }

    public string? TemplateSource
    {
        get => Settings.TemplateSource;
        set => UpdateSetting(() => Settings.TemplateSource = Blank(value));
    }

    public string? PackageFeed
    {
        get => Settings.PackageFeed;
        set => UpdateSetting(() => Settings.PackageFeed = Blank(value));
    }

    public bool ReduceMotion
    {
        get => Settings.ReduceMotion;
        set => UpdateSetting(() => Settings.ReduceMotion = value);
    }

    public OptionViewModel Option(string id) => Options[id];

    [RelayCommand]
    public void Next()
    {
        if (Current == Review)
        {
            Generate.IsReachable = true;
            GoTo(Generate);
            Generate.StartCommand.Execute(null);
        }
        else if (CanGoNext)
        {
            Steps[CurrentIndex + 1].IsReachable = true;
            GoTo(Steps[CurrentIndex + 1]);
        }
    }

    [RelayCommand]
    public void Back()
    {
        if (CanGoBack)
        {
            GoTo(Steps[CurrentIndex - 1]);
        }
    }

    [RelayCommand]
    public void GoTo(StepViewModel step)
    {
        if (!step.IsReachable || step == Current || Generate.IsRunning)
        {
            return;
        }

        IsForward = Steps.ToList().IndexOf(step) > CurrentIndex;
        Current = step;
        UpdateStates();
        step.OnShown();
    }

    [RelayCommand]
    public void ShowApps()
    {
        Apps.Scan();
        Apps.Refresh();
        Page = Apps;
    }

    [RelayCommand]
    public void ShowGallery() => Page = Gallery;

    [RelayCommand]
    public void ShowExtensions()
    {
        Page = Extensions;
        _ = Extensions.RefreshAsync();
    }

    [RelayCommand]
    public void ClosePage() => Page = null;

    [RelayCommand]
    public void NewApp()
    {
        Page = null;
        Load(new AppSpec(), null);
        SpecPath = null;
        ExistingApp = null;
        _opened = null;
        Corrected = [];
        AiApiKey = null;
        foreach (var step in Steps)
        {
            step.IsReachable = false;
        }

        Generate.Reset();
        Basics.IsReachable = true;
        GoTo(Basics);
    }

    [RelayCommand]
    public void Continue()
    {
        Page = null;
        Basics.IsReachable = true;
        GoTo(Basics);
    }

    [RelayCommand]
    public async Task OpenSpecAsync()
    {
        if (await Dialogs.OpenFile(L.Get("Open an app spec"), ["*.json"]) is { } path)
        {
            Open(path);
        }
    }

    [RelayCommand]
    public void Open(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            Load(SpecJson.Read(File.ReadAllText(full)), full);
            SpecPath = full;
            ExistingApp = null;
            _opened = null;
            Corrected = [];
            Settings.AddRecent(full);
            SaveSettings();
            Welcome.Refresh();
            Status = L.Format("Opened {0}", Path.GetFileName(full));
            foreach (var step in Steps.Take(Steps.Count - 1))
            {
                step.IsReachable = true;
            }

            Generate.Reset();
            Page = null;
            GoTo(Review);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Status = L.Format("Cannot open {0}: {1}", path, exception.Message);
        }
    }

    [RelayCommand]
    public async Task OpenAppAsync()
    {
        if (await Dialogs.PickFolder(L.Get("Open an existing app")) is { } folder)
        {
            ShowApp(folder);
        }
    }

    /// <summary>
    /// The overview of the app in <paramref name="folder"/>: run it, its deployments, deploy or update; the wizard stays as it is until
    /// "Edit in the wizard" (<see cref="OpenApp"/>).
    /// </summary>
    public void ShowApp(string folder)
    {
        if (Coworkee.Cli.Spec.ExistingApp.Root(folder) is not { } root)
        {
            Status = L.Format("No Coworkee app in {0}", folder);
            return;
        }

        Apps.Opened(root, Coworkee.Cli.Spec.ExistingApp.Read(root).Spec);
        Welcome.Refresh();
        Page = new AppOverviewViewModel(this, Apps.Apps.First(a => string.Equals(a.Path, root, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Shows the wizard with the state of the app in <paramref name="folder"/> (its .coworkee/app.json, or what its files show);
    /// on the last step the changes go to the app with coworkee add.
    /// </summary>
    public void OpenApp(string folder)
    {
        if (Coworkee.Cli.Spec.ExistingApp.Root(folder) is not { } root)
        {
            Status = L.Format("No Coworkee app in {0}", folder);
            return;
        }

        var (spec, inferred) = Coworkee.Cli.Spec.ExistingApp.Read(root, out var corrected);
        spec.Output = null;
        // logo and sign-in media of an app are files in the wwwroot of its web client (/media/... for media)
        Load(spec, null, Path.Combine(root, "src", spec.Name + ".Web.Client", "wwwroot"));
        Apps.Opened(root, spec);
        Welcome.Refresh();
        Basics.Location = Path.GetDirectoryName(root) ?? root;
        SpecPath = null;
        ExistingApp = root;
        MarkOpened();
        Corrected = [.. corrected.Select(id => L.Get(OptionCatalog.Find(id)!.Title))];
        Status = L.Format(inferred ? "Read the options of {0} from its files" : "Opened {0}", spec.Name);
        foreach (var step in Steps.Take(Steps.Count - 1))
        {
            step.IsReachable = true;
        }

        Generate.Reset();
        Page = null;
        GoTo(Review);
    }

    /// <summary>A spec (into the wizard) or an app (its overview) of the start page.</summary>
    [RelayCommand]
    public void OpenRecent(RecentItem item)
    {
        if (item.IsApp)
        {
            ShowApp(item.Path);
        }
        else
        {
            Open(item.Path);
        }
    }

    [RelayCommand]
    public async Task SaveSpecAsync()
    {
        if ((SpecPath ?? await Dialogs.SaveFile($"{(Basics.Name is { Length: > 0 } name ? name : "app")}.json")) is { } path)
        {
            Save(path);
        }
    }

    [RelayCommand]
    public async Task SaveSpecAsAsync()
    {
        if (await Dialogs.SaveFile(SpecName ?? $"{(Basics.Name is { Length: > 0 } name ? name : "app")}.json") is { } path)
        {
            Save(path);
        }
    }

    public void Save(string path)
    {
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full)!;
        CopyIntoFolder(folder);
        File.WriteAllText(full, SpecJson.Write(ToSpec(folder)));
        SpecPath = full;
        Settings.AddRecent(full);
        SaveSettings();
        Welcome.Refresh();
        Status = L.Format("Saved {0}", Path.GetFileName(full));
    }

    [RelayCommand]
    public void ToggleTheme()
    {
        Settings.Theme = ThemeMode switch { "System" => "Light", "Light" => "Dark", _ => null };
        SaveSettings();
        ApplyTheme();
        OnPropertyChanged(nameof(ThemeMode));
        OnPropertyChanged(nameof(ThemeModeText));
    }

    public void ApplyTheme() => ApplyTheme(Settings.Theme);

    /// <summary>Light, Dark or anything else for the system; static, so the splash shows in the theme before the view model exists.</summary>
    public static void ApplyTheme(string? theme)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = theme switch { "Light" => ThemeVariant.Light, "Dark" => ThemeVariant.Dark, _ => ThemeVariant.Default };
        }
    }

    [RelayCommand]
    public void ShowHelp(string? tab)
    {
        HelpTab = int.TryParse(tab, out var index) ? index : HelpTab;
        IsHelpOpen = true;
    }

    [RelayCommand]
    public void ToggleHelp() => IsHelpOpen = !IsHelpOpen;

    // help and assistant share the right side
    partial void OnIsHelpOpenChanged(bool value)
    {
        if (value)
        {
            Assistant.IsOpen = false;
        }
    }

    [RelayCommand]
    public async Task CopyAsync(string? text)
    {
        if (text is not null)
        {
            await Dialogs.Copy(text);
            Status = L.Get("Copied to the clipboard");
        }
    }

    [RelayCommand]
    public void OpenLink(string url) => Dialogs.Open(url);

    [RelayCommand]
    public async Task BrowseCliAsync()
    {
        if (await Dialogs.OpenFile(L.Get("Choose the coworkee CLI"), ["*"]) is { } path)
        {
            CliPath = path;
            OnPropertyChanged(nameof(CliPath));
        }
    }

    [RelayCommand]
    public async Task BrowseTemplateAsync()
    {
        if (await Dialogs.OpenFile(L.Get("Choose the Coworkee.Templates package"), ["*.nupkg"]) is { } path)
        {
            TemplateSource = path;
            OnPropertyChanged(nameof(TemplateSource));
        }
    }

    [RelayCommand]
    public async Task BrowseFeedAsync()
    {
        if (await Dialogs.PickFolder(L.Get("Folder with local packages")) is { } path)
        {
            PackageFeed = path;
            OnPropertyChanged(nameof(PackageFeed));
        }
    }

    /// <summary>The wizard's state is the app's state now (opened, created or changed): <see cref="Changes"/> starts empty.</summary>
    public void MarkOpened()
    {
        _opened = ToSpec();
        Corrected = [];
        SpecChanged();
    }

    /// <summary>The wizard holds an existing app with changes that are not in the app yet (any field, not only what coworkee add applies).</summary>
    public bool HasUnsavedChanges => _opened is not null && SpecJson.Write(ToSpec()) != SpecJson.Write(_opened);

    /// <summary>
    /// What coworkee add would change in the existing app: every option whose value differs from the opened app, and the new entities.
    /// Empty while the wizard designs a new app.
    /// </summary>
    public IReadOnlyList<string> Changes()
    {
        if (_opened is null)
        {
            return [];
        }

        var spec = ToSpec();
        var before = SpecOptions.Resolve(_opened);
        var after = SpecOptions.Resolve(spec);
        var known = _opened.Modules.SelectMany(m => m.Entities).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return
        [
            .. OptionCatalog.All.Where(o => before[o.Id] != after[o.Id]).Select(o => $"{L.Get(o.Title)}: {Shown(o, before[o.Id])} → {Shown(o, after[o.Id])}"),
            .. spec.Modules.SelectMany(m => m.Entities.Where(e => !known.Contains(e.Name)).Select(e => L.Format("New entity {0}", $"{m.Name}.{e.Name}"))),
        ];
    }

    private static string Shown(CliOption option, string? value) => value switch
    {
        null or "" => "-",
        _ when option.Kind == OptionKind.Bool => L.Get(value == "true" ? "On" : "Off"),
        _ when option.Kind == OptionKind.File => Path.GetFileName(value),
        _ => value,
    };

    /// <summary>The spec of everything entered; with <paramref name="relativeTo"/> paths below that folder become relative, like in a saved spec.</summary>
    public AppSpec ToSpec(string? relativeTo = null)
    {
        string? Relative(string? path)
        {
            if (relativeTo is null || path is null || !Path.IsPathRooted(path))
            {
                return path;
            }

            var relative = Path.GetRelativePath(relativeTo, path);
            return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative.Replace('\\', '/');
        }

        // a saved spec keeps the output folder only below its own folder; the Studio passes it as -o anyway
        var output = Relative(Basics.Output);
        var spec = new AppSpec { Name = Basics.Name.Trim(), Output = relativeTo is not null && output is not null && Path.IsPathRooted(output) ? null : output };
        // the branding carries the look; the sign-in providers and their buttons are options like the others
        foreach (var option in Options.Values.Where(o => !BrandingSpec.Ids.Contains(o.Id) && o.Id != "title" && o.IsRelevant))
        {
            if (option is { IsChanged: true, Value: not null })
            {
                spec.Options[option.Id] = option.IsBool ? JsonValue.Create(option.IsOn) : JsonValue.Create(option.Value);
            }
        }

        var branding = new BrandingSpec
        {
            Title = Changed("title"),
            Theme = Changed("theme"),
            PrimaryColor = Changed("primaryColor"),
            SecondaryColor = Changed("secondaryColor"),
            Logo = Relative(Changed("logo")),
            SignInLayout = Changed("signInLayout"),
            SignInMedia = Relative(Changed("signInMedia")),
            SignInMediaSide = Changed("signInMediaSide"),
            LoadingScreen = Changed("loadingScreen"),
            SignInPanelFill = SignInStyle.Parse(Changed("signInPanelFill")),
            SignInBackground = Relative(Changed("signInBackground")),
            SignInPageFill = SignInStyle.Parse(Changed("signInPageFill")),
            SignInBackgroundDim = Number(Changed("signInBackgroundDim")),
            SignInSurface = Changed("signInSurface"),
            SignInAnimation = Changed("signInAnimation"),
            SignInTilt = Number(Changed("signInTilt")),
            SignInLogoSize = Changed("signInLogoSize"),
            SignInBackgroundVideo = Relative(Changed("signInBackgroundVideo")),
            SignInFieldStyle = Changed("signInFieldStyle"),
            SignInFont = Changed("signInFont"),
            SignInCorners = Changed("signInCorners"),
            SignInLanguageSwitch = Changed("signInLanguageSwitch"),
        };
        spec.Branding = branding.IsEmpty() ? null : branding;
        spec.Modules = Entities.ToSpec();
        spec.Enums = Entities.EnumSpecs();
        spec.Roles = Users.RoleSpecs();
        spec.Users = Users.UserSpecs();
        ListModules(spec);
        return spec;
    }

    // a spec of the defaults would show no module at all: every module of the library is listed with its effective value, in catalog order
    private static void ListModules(AppSpec spec)
    {
        var values = SpecOptions.Resolve(spec);
        spec.Options = OptionCatalog.All
            .Where(o => spec.Options.ContainsKey(o.Id) || (o.Group == OptionCatalog.Modules && OptionCatalog.IsActive(o, values)))
            .ToDictionary(o => o.Id, o => spec.Options.TryGetValue(o.Id, out var set) ? set : o.Kind == OptionKind.Bool ? (JsonNode?)JsonValue.Create(values[o.Id] == "true") : JsonValue.Create(values[o.Id]));
    }

    /// <summary>
    /// Takes over a spec; relative paths are resolved against the folder of <paramref name="specFile"/>,
    /// files of the options (logo, media) against <paramref name="fileFolder"/> when given.
    /// </summary>
    public void Load(AppSpec spec, string? specFile, string? fileFolder = null)
    {
        _loading = true;
        var folder = specFile is null ? Environment.CurrentDirectory : Path.GetDirectoryName(Path.GetFullPath(specFile))!;
        var values = SpecOptions.Resolve(spec);
        foreach (var option in Options.Values)
        {
            var value = values[option.Id];
            option.Value = option.Option.Kind == OptionKind.File && value is not null && value != option.Option.Default && !SpecValidator.IsWebAddress(value)
                ? Path.GetFullPath(fileFolder is null ? Path.Combine(folder, value) : Path.Combine(fileFolder, value.TrimStart('/')))
                : value;
        }

        Basics.Name = spec.Name;
        Basics.Location = specFile is null && spec.Output is null
            ? Basics.DefaultLocation
            : Path.GetDirectoryName(Path.GetFullPath(Path.Combine(folder, string.IsNullOrEmpty(spec.Output) ? spec.Name : spec.Output))) ?? folder;
        Entities.Load(spec.Modules, spec.Enums);
        Users.Load(spec.Roles, spec.Users);
        _loading = false;
        Branding.Sync();
        SignIn.Sync();
        SpecChanged();
    }

    public void SpecChanged()
    {
        if (_loading)
        {
            return;
        }

        foreach (var option in Options.Values.Where(o => o.Option.DependsOn is not null))
        {
            option.Unmet = OptionCatalog.Unmet(option.Option, id => Options[id].Value);
        }

        Errors = Validate();
        foreach (var step in Steps)
        {
            step.Errors = [.. Errors.Where(step.Owns)];
            step.Refresh();
        }

        OnPropertyChanged(nameof(AppTitle));
        OnPropertyChanged(nameof(CanGoNext));
    }

    /// <summary>
    /// The problems of the spec as the CLI sees it when the Studio creates the app: output folder, logo and media go on the command line,
    /// so they are trusted wherever they are.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var spec = ToSpec();
        spec.Output = null;
        var trusted = Options.Values.Where(o => o.Option.Kind == OptionKind.File && o.IsChanged && o.Value is not null).Select(o => o.Value!).ToList();
        var errors = SpecValidator.Validate(spec, Environment.CurrentDirectory, trusted);
        // coworkee new refuses a folder with files; an app there is changed with Open existing app instead
        return !IsExistingApp && Basics.OutputExists
            ? [.. errors, L.Format("name: the folder {0} exists and is not empty; pick another name or folder, or open the app there.", Basics.Output!)]
            : errors;
    }

    public void SaveSettings()
    {
        try
        {
            Settings.Save(_settingsFile);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    [RelayCommand]
    public void SetLanguage(string? language)
    {
        Settings.Language = language;
        L.Use(language);
        SaveSettings();
        foreach (var step in Steps)
        {
            step.RefreshTexts();
        }

        Gallery.RefreshTexts();
        OnPropertyChanged(string.Empty);
        LanguageChanged?.Invoke();
    }

    public void UpdateStates()
    {
        var index = CurrentIndex;
        for (var i = 0; i < Steps.Count; i++)
        {
            var step = Steps[i];
            step.IsReachable |= i <= index;
            step.State = i == index ? StepState.Current : step.IsReachable && i < Steps.Count - 1 ? StepState.Done : StepState.Upcoming;
        }

        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoNext));
    }

    /// <summary>A spec takes logo and media only from its own folder: files from elsewhere are copied next to it.</summary>
    private void CopyIntoFolder(string folder)
    {
        foreach (var option in Options.Values.Where(o => o.Option.Kind == OptionKind.File && o.IsChanged))
        {
            if (option.Value is { } file && Path.IsPathRooted(file) && File.Exists(file) && !SpecValidator.IsUnder(folder, file))
            {
                var copy = Path.Combine(folder, Path.GetFileName(file));
                File.Copy(file, copy, overwrite: true);
                option.Value = copy;
            }
        }
    }

    private string? Changed(string id) => Options[id] is { IsChanged: true, IsRelevant: true, Value: { Length: > 0 } value } ? value : null;

    private static int? Number(string? value) => int.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null;

    private void UpdateSetting(Action change)
    {
        change();
        SaveSettings();
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
