using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Localization;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.ViewModels;

/// <summary>One Visual Studio or Rider install: which extension version it has, install/update/remove, blocked while the IDE runs.</summary>
public sealed partial class ExtensionCardViewModel(ExtensionsViewModel page, IdeInstall install) : ObservableObject
{
    private Func<CancellationToken, Task>? _pending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(ActionText), nameof(HasAction), nameof(CanRemove), nameof(IsCurrent))]
    public partial IdeInstall Install { get; set; } = install;

    public bool IsVisualStudio => Install.Kind == IdeKind.VisualStudio;

    public string Title => Install.Name;

    public string Details => Install.Kind == IdeKind.VisualStudio ? $"{Install.Version} · {Install.InstallPath}" : Install.InstallPath;

    private string? Latest => page.Latest;

    public bool IsCurrent => Install.InstalledVersion is { } installed && (Latest is null || !IsNewer(Latest, installed));

    public string StateText => Install.InstalledVersion switch
    {
        null => L.Get("Not installed"),
        { } installed when Latest is { } latest && IsNewer(latest, installed) => L.Format("Update to {0}", latest),
        { } installed when Latest is not null => L.Get("Up to date"),
        { } installed => L.Format("Installed {0}", installed),
    };

    public bool HasAction => Latest is not null && !IsCurrent;

    public string ActionText => Install.InstalledVersion is null ? L.Get("Install") : L.Get("Update");

    public bool CanRemove => Install.InstalledVersion is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBlocked))]
    public partial string? BlockedText { get; set; }

    public bool IsBlocked => BlockedText is not null;

    [ObservableProperty]
    public partial string? Message { get; set; }

    public ObservableCollection<string> Output { get; } = [];

    /// <summary>Install or update to the newest release.</summary>
    [RelayCommand]
    public Task Action(CancellationToken cancellationToken) => Guarded(page.InstallAsync, cancellationToken);

    [RelayCommand]
    public Task Remove(CancellationToken cancellationToken) => Guarded(page.RemoveAsync, cancellationToken);

    /// <summary>Waits until the IDE is closed (checked every 2 s), then runs what it blocked.</summary>
    [RelayCommand(IncludeCancelCommand = true)]
    public async Task Wait(CancellationToken cancellationToken)
    {
        if (_pending is not { } pending)
        {
            return;
        }

        while (page.IsRunning(Install))
        {
            await Task.Delay(page.PollInterval, cancellationToken);
        }

        _pending = null;
        BlockedText = null;
        await Run(pending, cancellationToken);
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Install));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(ActionText));
        OnPropertyChanged(nameof(HasAction));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(IsCurrent));
    }

    public void Add(string line) => Output.Add(line);

    /// <summary>Numbers only: 0.10.0 is newer than 0.9.0; a suffix (-preview) counts as the same version.</summary>
    public static bool IsNewer(string candidate, string current) =>
        Version.TryParse(candidate.Split('-', '+')[0], out var a) && Version.TryParse(current.Split('-', '+')[0], out var b) && a > b;

    private Task Guarded(Func<ExtensionCardViewModel, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        Func<CancellationToken, Task> run = token => action(this, token);
        if (page.IsRunning(Install))
        {
            _pending = run;
            BlockedText = L.Get(IsVisualStudio ? "Close Visual Studio first" : "Close Rider first");
            return Task.CompletedTask;
        }

        _pending = null;
        BlockedText = null;
        return Run(run, cancellationToken);
    }

    private async Task Run(Func<CancellationToken, Task> run, CancellationToken cancellationToken)
    {
        IsBusy = true;
        Message = null;
        Output.Clear();
        try
        {
            await run(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
