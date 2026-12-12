using System.Diagnostics;
using System.IO.Compression;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.Cli;

/// <summary>
/// Installs and removes the Coworkee extension: VSIXInstaller for Visual Studio, the plugin folder of the card's own Rider version for Rider
/// (Rider's installPlugins would go through a launcher that returns at once and serves whichever Rider it starts).
/// </summary>
public static class IdeInstaller
{
    /// <summary>VSIXInstaller exits with 1001 when the same version is there already.</summary>
    public static bool Succeeded(int exitCode) => exitCode is 0 or 1001;

    public static ProcessStartInfo VsixInstall(IdeInstall vs, string vsixPath) =>
        Installer(vs, "/q", $"/instanceIds:{vs.Id}", vsixPath);

    public static ProcessStartInfo VsixUninstall(IdeInstall vs) =>
        Installer(vs, "/q", $"/instanceIds:{vs.Id}", $"/u:{IdeDetection.VsixIdentity}");

    /// <summary>
    /// Replaces <c>plugins/coworkee-ide</c> with the zip's folder: unpacked next to it first, the old plugin renamed aside and only deleted
    /// once the new one is in place, so a broken zip or a failing move leaves the old plugin.
    /// </summary>
    public static void UnzipPlugin(string zip, string pluginsFolder, Action<string, string>? move = null)
    {
        move ??= Directory.Move;
        Directory.CreateDirectory(pluginsFolder);
        var temp = Path.Combine(pluginsFolder, $".{IdeDetection.PluginFolder}-{Guid.NewGuid():n}");
        var target = Path.Combine(pluginsFolder, IdeDetection.PluginFolder);
        var backup = temp + ".old";
        try
        {
            ZipFile.ExtractToDirectory(zip, temp);
            var unpacked = Path.Combine(temp, IdeDetection.PluginFolder);
            if (Directory.Exists(target))
            {
                Directory.Move(target, backup);
            }

            try
            {
                move(Directory.Exists(unpacked) ? unpacked : temp, target);
            }
            catch when (Directory.Exists(backup))
            {
                Directory.Move(backup, target);
                throw;
            }
        }
        finally
        {
            foreach (var leftover in new[] { temp, backup }.Where(Directory.Exists))
            {
                Directory.Delete(leftover, recursive: true);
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
