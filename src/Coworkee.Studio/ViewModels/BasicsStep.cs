using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Cli.Spec;
using Coworkee.Studio.Localization;

namespace Coworkee.Studio.ViewModels;

public sealed partial class BasicsStep(MainViewModel main) : StepViewModel(main)
{
    protected override string TitleText => "Basics";

    protected override string SubtitleText => "Name, title, folder and source control.";

    protected override string PitchText => "The name becomes the prefix of every project and namespace, the title is what your users read in the browser, the app bar and on the sign-in pages.";

    public override string Icon => "Icon.Card";

    public string DefaultLocation => Main.Settings.Location is { } location && Directory.Exists(location)
        ? location
        : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Output), nameof(NameError), nameof(ProjectsPreview), nameof(TitlePlaceholder))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Output))]
    public partial string Location { get; set; } = main.Settings.Location is { } location && Directory.Exists(location)
        ? location
        : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    /// <summary>The options of this page besides the title: where the code is versioned.</summary>
    public static readonly string[] OptionIds = ["git", "repository"];

    public OptionViewModel TitleOption => Main.Option("title");

    /// <summary>git init in the new folder.</summary>
    public OptionViewModel GitOption => Main.Option("git");

    /// <summary>owner/repo on GitHub, for the QuickRun badge in the README.</summary>
    public OptionViewModel RepositoryOption => Main.Option("repository");

    public string? Output => string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Location) ? null : Path.Combine(Location, Name.Trim());

    public bool OutputExists => Output is { } output && Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any();

    /// <summary>The folder of a new app is taken: shown as a warning, an existing app there is offered to open.</summary>
    public bool ShowOutputExists => !Main.IsExistingApp && OutputExists;

    /// <summary>The taken folder holds an app (a solution): it can be opened and changed instead.</summary>
    public bool OutputHoldsApp => ShowOutputExists && Directory.GetFiles(Output!, "*.slnx").Length > 0;

    public string? NameError => Name.Length == 0
        ? L.Get("The app needs a name.")
        : SpecValidator.IsSimpleName(Name.Trim()) ? null : L.Get("Start with a letter, then letters or digits only; no spaces, dots or dashes.");

    public string TitlePlaceholder => Name is { Length: > 0 } ? Name : "Acme Shop";

    public string ProjectsPreview => SpecValidator.IsSimpleName(Name.Trim())
        ? $"{Name.Trim()}.Api · {Name.Trim()}.Web · {Name.Trim()}.AppHost · namespace {Name.Trim()}.*"
        : "MyApp.Api · MyApp.Web · MyApp.AppHost";

    public override bool CanContinue => NameError is null && TitleError is null && Output is not null;

    public string? TitleError => TitleOption.Value is { } title && !SpecValidator.IsSafeTitle(title) ? L.Get("No quotes, backslashes, <, >, @ or control characters: the title goes into code and HTML.") : null;

    /// <summary>The problem with the GitHub repository (not owner/repo), null while there is none.</summary>
    public string? RepositoryError => Errors.FirstOrDefault(e => e.StartsWith("repository:", StringComparison.Ordinal)) is { } error ? error["repository:".Length..].Trim() : null;

    public override bool Owns(string error) =>
        OptionIds.Append("name").Append("title").Any(id => error.StartsWith(id + ":", StringComparison.Ordinal));

    [RelayCommand]
    public async Task BrowseLocationAsync()
    {
        if (await Main.Dialogs.PickFolder(L.Get("Folder for the new app")) is { } folder)
        {
            Location = folder;
        }
    }

    /// <summary>Opens the app in the taken folder in the wizard, to change it instead of creating it again.</summary>
    [RelayCommand]
    public void OpenExisting()
    {
        if (Output is { } output)
        {
            Main.OpenApp(output);
        }
    }

    public override void Refresh()
    {
        OnPropertyChanged(nameof(OutputExists));
        OnPropertyChanged(nameof(ShowOutputExists));
        OnPropertyChanged(nameof(OutputHoldsApp));
        OnPropertyChanged(nameof(TitleError));
        OnPropertyChanged(nameof(RepositoryError));
    }

    partial void OnNameChanged(string value)
    {
        Main.SpecChanged();
        Main.UpdateStates();
    }

    partial void OnLocationChanged(string value)
    {
        if (Directory.Exists(value))
        {
            Main.Settings.Location = value;
        }

        Main.SpecChanged();
        Main.UpdateStates();
    }
}
