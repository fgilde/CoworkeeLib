namespace Coworkee.Ide.Pages;

/// <summary>coworkee db: seed, backup, restore and reset of the local database; restore and reset ask first.</summary>
public partial class Database
{
    private string? _backupFile;
    private string? _restoreFile;
    private IReadOnlyList<string> _backups = [];

    private string BackupFolder => Path.Combine(Backend.Root, ".data", "backups");

    protected override void OnInitialized()
    {
        base.OnInitialized();
        LoadBackups();
    }

    // the newest backups of coworkee db backup, to restore with one click
    private void LoadBackups() => _backups = Directory.Exists(BackupFolder)
        ? [.. new DirectoryInfo(BackupFolder).EnumerateFiles().OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName)]
        : [];

    private Task SeedAsync() => RunAsync(L["Seed the database"], Backend.Cli("db", "seed"));

    private async Task BackupAsync()
    {
        await RunAsync(L["Back the database up"], Backend.Cli(["db", "backup", .. string.IsNullOrWhiteSpace(_backupFile) ? Array.Empty<string>() : [_backupFile.Trim()]]));
        LoadBackups();
    }

    private async Task RestoreAsync()
    {
        var file = _restoreFile!.Trim();
        if (await ConfirmAsync(L["Restore the database?"], L.Format("The data of the local database is overwritten with {0}.", file), [], L["Restore"], destructive: true))
        {
            await RunAsync(L["Restore the database"], Backend.Cli("db", "restore", file, "--yes"));
        }
    }

    private async Task ResetAsync()
    {
        if (await ConfirmAsync(L["Reset the database?"], L["All data of the local database is deleted. The next start migrates and seeds it again."], [], L["Reset"], destructive: true))
        {
            await RunAsync(L["Reset the database"], Backend.Cli("db", "reset", "--yes"));
        }
    }
}
