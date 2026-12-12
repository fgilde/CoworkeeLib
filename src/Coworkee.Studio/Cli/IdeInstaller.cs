using System.Diagnostics;
using System.IO.Compression;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.Cli;

/// <summary>Installs and removes the Coworkee extension: VSIXInstaller for Visual Studio, the plugin folder (or Rider's installPlugins) for Rider.</summary>
public static class IdeInstaller
{
    public const string PluginId = "de.coworkee.ide";

    public const string Marketplace = "https://plugins.jetbrains.com/api/plugins/intellij/" + PluginId;

    /// <summary>VSIXInstaller exits with 1001 when the same version is there already.</summary>
    public static bool Succeeded(int exitCode) => exitCode is 0 or 1001;

    public static ProcessStartInfo VsixInstall(IdeInstall vs, string vsixPath) =>
        Installer(vs, "/q", $"/instanceIds:{vs.Id}", vsixPath);

    public static ProcessStartInfo VsixUninstall(IdeInstall vs) =>
        Installer(vs, "/q", $"/instanceIds:{vs.Id}", $"/u:{IdeDetection.VsixIdentity}");

    public static ProcessStartInfo RiderInstallPlugins(IdeInstall rider) =>
        new(rider.Launcher ?? throw new InvalidOperationException("Rider has no launcher.")) { ArgumentList = { "installPlugins", PluginId } };

    /// <summary>Replaces <c>plugins/coworkee-ide</c> with the zip's folder: unpacked next to it first, so a broken zip leaves the old plugin in place.</summary>
    public static void UnzipPlugin(string zip, string pluginsFolder)
    {
        Directory.CreateDirectory(pluginsFolder);
        var temp = Path.Combine(pluginsFolder, $".{IdeDetection.PluginFolder}-{Guid.NewGuid():n}");
        try
        {
            ZipFile.ExtractToDirectory(zip, temp);
            var unpacked = Path.Combine(temp, IdeDetection.PluginFolder);
            RemovePlugin(pluginsFolder);
            Directory.Move(Directory.Exists(unpacked) ? unpacked : temp, Path.Combine(pluginsFolder, IdeDetection.PluginFolder));
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }

    public static void RemovePlugin(string pluginsFolder)
    {
        var folder = Path.Combine(pluginsFolder, IdeDetection.PluginFolder);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Visual Studio: a devenv of this install; Rider: any Rider (the versions share no process name).</summary>
    public static bool IsRunning(IdeInstall install)
    {
        string[] names = install.Kind == IdeKind.VisualStudio ? ["devenv"] : ["rider64", "rider", "Rider"];
        foreach (var process in names.SelectMany(Process.GetProcessesByName))
        {
            using (process)
            {
                if (install.Kind == IdeKind.Rider)
                {
                    return true;
                }

                try
                {
                    if (process.MainModule?.FileName.StartsWith(install.InstallPath, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        return true;
                    }
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // another user's or an elevated devenv: count it, the installer would fail on it anyway
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether JetBrains lists the plugin, so Rider's installPlugins finds it.</summary>
    public static async Task<bool> ListedInMarketplaceAsync(HttpClient http, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(Marketplace, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private static ProcessStartInfo Installer(IdeInstall vs, params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(vs.InstallPath, "Common7", "IDE", "VSIXInstaller.exe"));
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        return start;
    }
}
