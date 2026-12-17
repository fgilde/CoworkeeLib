namespace Coworkee.Cli.Spec;

/// <summary>Which files an operation or an assistant run wrote: a snapshot (length, write time) before and after, compared.</summary>
public static class ChangedFiles
{
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", ".git", ".vs", ".idea", "node_modules" };

    public static IReadOnlyDictionary<string, (long Length, DateTime Written)> Snapshot(string root)
    {
        var files = new Dictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);
        var folders = new Stack<DirectoryInfo>([new DirectoryInfo(root)]);
        while (folders.TryPop(out var folder))
        {
            try
            {
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    if (entry is DirectoryInfo sub)
                    {
                        if (!Skipped.Contains(sub.Name) && !sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        {
                            folders.Push(sub);
                        }
                    }
                    else if (entry is FileInfo file)
                    {
                        files[file.FullName] = (file.Length, file.LastWriteTimeUtc);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // a folder that went away or is locked: its files count as unchanged
            }
        }

        return files;
    }

    /// <summary>New, changed and deleted files, ordered by path.</summary>
    public static IReadOnlyList<string> Diff(IReadOnlyDictionary<string, (long Length, DateTime Written)> before, IReadOnlyDictionary<string, (long Length, DateTime Written)> after) =>
    [
        .. after.Where(f => !before.TryGetValue(f.Key, out var old) || old != f.Value).Select(f => f.Key)
            .Concat(before.Keys.Where(k => !after.ContainsKey(k)))
            .Order(StringComparer.OrdinalIgnoreCase),
    ];
}
