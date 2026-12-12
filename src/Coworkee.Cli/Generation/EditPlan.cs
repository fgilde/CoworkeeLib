namespace Coworkee.Cli.Generation;

/// <summary>
/// One edit of a source file at a named place (site): <see cref="Text"/> is the new file text, or null with the <see cref="Reason"/> the site
/// was left alone ("not found", "found 2 times", "file is missing").
/// </summary>
internal sealed record SiteEdit(string Path, string Site, string? Text, string? Reason)
{
    public static SiteEdit Changed(string path, string site, string text) => new(path, site, text, null);

    public static SiteEdit NotChanged(string path, string site, string reason) => new(path, site, null, reason);
}

/// <summary>
/// Changes of an app computed in memory first: created, edited and deleted files. <see cref="Lines"/> says what would change (dry run) or did;
/// <see cref="WriteAsync"/> writes all of it or, when a write fails, restores what it had written. Edits work on LF line ends; every file keeps its own
/// line ends and encoding (a BOM stays); the originals are kept as bytes, so a restore brings back binary files of a deleted folder unchanged.
/// </summary>
internal sealed class EditPlan(Solution solution)
{
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<string, (byte[]? Original, string? Text)> _files = new(StringComparer.OrdinalIgnoreCase);

    private enum Kind
    {
        Create,
        Change,
        NotChanged,
        Delete,
        DeleteFolder,
    }

    private sealed record Entry(Kind Kind, string Path, string? Site = null, string? Reason = null);

    public bool HasChanges => _entries.Any(e => e.Kind != Kind.NotChanged);

    /// <summary>Paths of the files that would be created or changed, relative to the root.</summary>
    public IEnumerable<string> Written => _entries.Where(e => e.Kind is Kind.Create or Kind.Change).Select(e => Relative(e.Path)).Distinct();

    /// <summary>The current text of a file with LF line ends: as the plan has it so far, or from disk; null when it does not exist (or is deleted).</summary>
    public string? Text(string path)
    {
        var full = Full(path);
        if (_files.TryGetValue(full, out var staged))
        {
            return staged.Text;
        }

        return File.Exists(full) && !IsDeleted(full) ? AppEdits.Normalize(File.ReadAllText(full)) : null;
    }

    public bool Exists(string path) => Text(path) is not null;

    public void Add(SiteEdit edit)
    {
        var full = Full(edit.Path);
        if (edit.Text is null)
        {
            _entries.Add(new Entry(Kind.NotChanged, full, edit.Site, edit.Reason));
            return;
        }

        var current = Text(full) ?? throw new CliException($"{Relative(full)} does not exist.");
        if (current == edit.Text)
        {
            return;
        }

        Stage(full, edit.Text);
        _entries.Add(new Entry(Kind.Change, full, edit.Site));
    }

    /// <summary>An edit that has to work: the <paramref name="edit"/> throws <see cref="CliException"/> when it cannot (module and entity add).</summary>
    public async Task EditAsync(string path, Func<string, string> edit, string site, CancellationToken cancellationToken)
    {
        var full = Full(path);
        if (!_files.ContainsKey(full))
        {
            var original = await File.ReadAllBytesAsync(full, cancellationToken);
            _files[full] = (original, AppEdits.Normalize(Decode(original).Text));
        }

        Add(SiteEdit.Changed(full, site, edit(_files[full].Text!)));
    }

    public void Create(string path, string text)
    {
        var full = Full(path);
        if (Exists(full))
        {
            throw new CliException($"{full} exists already.");
        }

        _files[full] = (null, AppEdits.Normalize(text));
        _entries.Add(new Entry(Kind.Create, full));
    }

    public void Delete(string path)
    {
        var full = Full(path);
        if (File.Exists(full) && !IsDeleted(full))
        {
            _files[full] = (File.ReadAllBytes(full), null);
            _entries.Add(new Entry(Kind.Delete, full));
        }
    }

    public void DeleteFolder(string path)
    {
        var full = Full(path);
        if (!Directory.Exists(full) || IsDeleted(full))
        {
            return;
        }

        // build output is not kept for a restore: it is written again by the next build
        foreach (var file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(full, f).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")))
        {
            _files[file] = (_files.TryGetValue(file, out var staged) ? staged.Original : File.ReadAllBytes(file), null);
        }

        _entries.Add(new Entry(Kind.DeleteFolder, full));
    }

    public IReadOnlyList<string> Lines(bool dryRun) => [.. _entries.Select(e => (e.Kind, dryRun) switch
    {
        (Kind.NotChanged, _) => $"not changed {Relative(e.Path)}: {e.Site}: {e.Reason}",
        (Kind.Change, true) => $"would change {Relative(e.Path)}: {e.Site}",
        (Kind.Change, false) => $"changed {Relative(e.Path)}: {e.Site}",
        (Kind.Create, true) => $"would create {Relative(e.Path)}",
        (Kind.Create, false) => $"created {Relative(e.Path)}",
        (_, true) => $"would delete {Relative(e.Path)}",
        _ => $"deleted {Relative(e.Path)}",
    })];

    public async Task WriteAsync(CancellationToken cancellationToken)
    {
        var done = new List<(string Path, byte[]? Original)>();
        var folders = new List<string>();
        try
        {
            foreach (var (path, (original, text)) in _files.Where(f => f.Value.Text is not null && f.Value.Text != Normalized(f.Value.Original)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var directory = Path.GetDirectoryName(path); directory is not null && !Directory.Exists(directory); directory = Path.GetDirectoryName(directory))
                {
                    folders.Add(directory);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (original is null)
                {
                    await File.WriteAllTextAsync(path, text!.ReplaceLineEndings(), cancellationToken);
                }
                else
                {
                    var (old, encoding) = Decode(original);
                    await File.WriteAllTextAsync(path, old.Contains('\r') ? text!.ReplaceLineEndings("\r\n") : text, encoding, cancellationToken);
                }

                done.Add((path, original));
            }

            foreach (var (path, original) in _files.Where(f => f.Value.Text is null).Select(f => (f.Key, f.Value.Original)))
            {
                File.Delete(path);
                done.Add((path, original));
            }

            foreach (var entry in _entries.Where(e => e.Kind == Kind.DeleteFolder))
            {
                Directory.Delete(entry.Path, recursive: true);
            }
        }
        catch
        {
            foreach (var (path, original) in Enumerable.Reverse(done))
            {
                if (original is null)
                {
                    File.Delete(path);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllBytesAsync(path, original, CancellationToken.None);
                }
            }

            // the folders this write created, deepest first
            foreach (var folder in folders.OrderByDescending(f => f.Length).Where(f => Directory.Exists(f) && !Directory.EnumerateFileSystemEntries(f).Any()))
            {
                Directory.Delete(folder);
            }

            throw;
        }
    }

    public string Relative(string path) => Path.GetRelativePath(solution.Root, Full(path)).Replace('\\', '/');

    private string Full(string path) => Path.GetFullPath(Path.Combine(solution.Root, path));

    private void Stage(string full, string text) => _files[full] = (_files.TryGetValue(full, out var staged) ? staged.Original : File.ReadAllBytes(full), text);

    private bool IsDeleted(string full) =>
        (_files.TryGetValue(full, out var staged) && staged.Text is null)
        || _entries.Any(e => e.Kind == Kind.DeleteFolder && full.StartsWith(e.Path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    private static string? Normalized(byte[]? original) => original is null ? null : AppEdits.Normalize(Decode(original).Text);

    /// <summary>
    /// The text and the encoding to write it back with: a BOM (UTF-8, UTF-16, UTF-32) is detected and kept, else UTF-8 without one.
    /// ponytail: other encodings without a BOM (Latin-1) read as UTF-8 like everywhere in the CLI; generated apps are UTF-8.
    /// </summary>
    private static (string Text, System.Text.Encoding Encoding) Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), new System.Text.UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        return (text, reader.CurrentEncoding);
    }
}
