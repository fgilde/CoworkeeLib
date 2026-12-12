using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Localization;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.ViewModels;

/// <summary>
/// The Coworkee extension for every Visual Studio and Rider of this machine: found through vswhere and the JetBrains folders,
/// installed from the newest <c>ide-v*</c> release (Rider: from the marketplace when it lists the plugin).
/// </summary>
public sealed partial class ExtensionsViewModel(
    MainViewModel main,
    ProcessRunner runner,
    HttpClient http,
    IdeFolders folders,
    Func<IdeInstall, bool>? isRunning = null,
    Func<string, string, CancellationToken, Task>? download = null) : ObservableObject
{
    private readonly Func<IdeInstall, bool> _isRunning = isRunning ?? IdeInstaller.IsRunning;

    private IdeRelease? _release;

    public MainViewModel Main { get; } = main;

    public ObservableCollection<ExtensionCardViewModel> Cards { get; } = [];

    /// <summary>The download folder of the release assets.</summary>
    public string DownloadFolder { get; init; } = Path.Combine(Path.GetTempPath(), "coworkee-ide");

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LatestText), nameof(HasNoRelease))]
    public partial string? Latest { get; set; }

    public string LatestText => Latest is null ? string.Empty : L.Format("Newest extension {0}", Latest);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(HasNoRelease))]
    public partial bool IsLoading { get; set; }

    public bool IsEmpty => !IsLoading && Cards.Count == 0;

    public bool HasNoRelease => !IsLoading && Latest is null;

    public bool IsRunning(IdeInstall install) => _isRunning(install);

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            var installs = IdeDetection.FindAsync(runner, folders, CancellationToken.None);
            _release = await IdeReleases.LatestAsync(http, CancellationToken.None);
            Latest = _release?.Version;
            Cards.Clear();
            foreach (var install in await installs)
            {
                Cards.Add(new ExtensionCardViewModel(this, install));
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Shows installs without asking the machine (screenshots).</summary>
    public void Show(IReadOnlyList<IdeInstall> installs, IdeRelease? release)
    {
        _release = release;
        Latest = release?.Version;
        Cards.Clear();
        foreach (var install in installs)
        {
            Cards.Add(new ExtensionCardViewModel(this, install));
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    public async Task InstallAsync(ExtensionCardViewModel card, CancellationToken cancellationToken)
    {
        if (_release is not { } release)
        {
            return;
        }

        try
        {
            if (card.IsVisualStudio)
            {
                var vsix = await DownloadAsync(release.VsixUrl, $"Coworkee.VisualStudio-{release.Version}.vsix", cancellationToken);
                if (await RunAsync(card, IdeInstaller.VsixInstall(card.Install, vsix), cancellationToken))
                {
                    Installed(card, release.Version);
                }

                return;
            }

            if (card.Install.Launcher is not null && await IdeInstaller.ListedInMarketplaceAsync(http, cancellationToken))
            {
                if (await RunAsync(card, IdeInstaller.RiderInstallPlugins(card.Install), cancellationToken))
                {
                    Installed(card, release.Version);
                }

                return;
            }

            var zip = await DownloadAsync(release.JetBrainsZipUrl, $"coworkee-ide-{release.Version}.zip", cancellationToken);
            IdeInstaller.UnzipPlugin(zip, card.Install.ExtensionsFolder);
            Installed(card, release.Version);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception)
        {
            card.Message = L.Format("The extension could not be installed: {0}", exception.Message);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task RemoveAsync(ExtensionCardViewModel card, CancellationToken cancellationToken)
    {
        try
        {
            if (card.IsVisualStudio)
            {
                if (!await RunAsync(card, IdeInstaller.VsixUninstall(card.Install), cancellationToken))
                {
                    return;
                }
            }
            else
            {
                IdeInstaller.RemovePlugin(card.Install.ExtensionsFolder);
            }

            card.Install = card.Install with { InstalledVersion = null };
            card.Message = L.Get("Removed. The IDE drops it at its next start.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            card.Message = L.Format("The extension could not be removed: {0}", exception.Message);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static void Installed(ExtensionCardViewModel card, string version)
    {
        card.Install = card.Install with { InstalledVersion = version };
        card.Message = L.Get("Installed. Start the IDE again to load it.");
    }

    private async Task<bool> RunAsync(ExtensionCardViewModel card, System.Diagnostics.ProcessStartInfo start, CancellationToken cancellationToken)
    {
        var exit = await runner(start, (line, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => card.Add(line)), cancellationToken);
        if (IdeInstaller.Succeeded(exit))
        {
            return true;
        }

        card.Message = L.Format("The installer ended with exit code {0}.", exit);
        return false;
    }

    private async Task<string> DownloadAsync(string url, string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(DownloadFolder, Latest ?? "latest", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await (download ?? HttpDownload)(url, path, cancellationToken);
        return path;
    }

    private async Task HttpDownload(string url, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Coworkee-Studio");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var file = File.Create(path);
        await response.Content.CopyToAsync(file, cancellationToken);
    }
}
