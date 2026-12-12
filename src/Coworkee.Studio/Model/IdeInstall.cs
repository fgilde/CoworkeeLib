namespace Coworkee.Studio.Model;

public enum IdeKind
{
    VisualStudio,
    Rider,
}

/// <summary>
/// One installed IDE: <paramref name="Launcher"/> starts it (devenv.exe, rider64.exe, the Toolbox script), <paramref name="ExtensionsFolder"/>
/// holds its extensions (Rider: the plugins folder), <paramref name="InstalledVersion"/> is the Coworkee extension's, null when it is not there.
/// </summary>
public sealed record IdeInstall(IdeKind Kind, string Id, string Name, string Edition, string Version, string InstallPath, string? Launcher, string ExtensionsFolder, string? InstalledVersion);
