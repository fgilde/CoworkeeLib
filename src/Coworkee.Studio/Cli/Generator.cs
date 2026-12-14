using System.ComponentModel;
using Coworkee.Cli.Spec;
using Coworkee.Studio.Model;

namespace Coworkee.Studio.Cli;

/// <summary>Creates the app through the CLI: writes the spec, coworkee spec validate, then coworkee new --spec.</summary>
public sealed class Generator(ProcessRunner run)
{
    /// <summary>A folder per run, so two Studios (or tests) never write the same file.</summary>
    public static string SpecFile(AppSpec spec) => Path.Combine(Path.GetTempPath(), "coworkee-studio", Guid.NewGuid().ToString("n")[..12], $"{spec.Name}.json");

    public async Task<GenerationOutcome> RunAsync(AppSpec spec, StudioSettings settings, Action<CliLine> onLine, CancellationToken cancellationToken)
    {
        // the spec holds no paths, they go on the command line, so the file can live anywhere
        var file = SpecFile(spec);
        var (fileSpec, newArgs) = CommandLine.New(spec, file, settings.TemplateSource);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, SpecJson.Write(fileSpec), cancellationToken);
        var cli = CliInvocation.Resolve(settings.CliPath);
        try
        {
            if (await RunCliAsync(cli, CommandLine.Validate(file), settings, onLine, cancellationToken) != 0)
            {
                return GenerationOutcome.Invalid;
            }

            return await RunCliAsync(cli, newArgs, settings, onLine, cancellationToken) == 0
                ? GenerationOutcome.Succeeded
                : GenerationOutcome.Failed;
        }
        catch (Win32Exception)
        {
            return GenerationOutcome.CliNotFound;
        }
        catch (OperationCanceledException)
        {
            return GenerationOutcome.Canceled;
        }
    }

    /// <summary>
    /// Brings an existing app to the spec with coworkee add --spec in the app's folder: new options are merged into its files,
    /// new modules and entities generated; <paramref name="dryRun"/> only prints the plan.
    /// </summary>
    public async Task<GenerationOutcome> ApplyAsync(string appRoot, AppSpec spec, bool dryRun, StudioSettings settings, Action<CliLine> onLine, CancellationToken cancellationToken)
    {
        var file = SpecFile(spec);
        var folder = Directory.CreateDirectory(Path.GetDirectoryName(file)!).FullName;
        // coworkee add takes the files of a spec only from its folder: logo and media go next to it
        if (spec.Branding is { } branding)
        {
            var copied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            branding.Logo = NextTo(folder, branding.Logo, copied);
            branding.SignInMedia = NextTo(folder, branding.SignInMedia, copied);
            branding.SignInBackground = NextTo(folder, branding.SignInBackground, copied);
        }

        await File.WriteAllTextAsync(file, SpecJson.Write(spec), cancellationToken);
        try
        {
            return await RunCliAsync(CliInvocation.Resolve(settings.CliPath), CommandLine.Add(file, dryRun, settings.TemplateSource), settings, onLine, cancellationToken, appRoot) == 0
                ? GenerationOutcome.Succeeded
                : GenerationOutcome.Failed;
        }
        catch (Win32Exception)
        {
            return GenerationOutcome.CliNotFound;
        }
        catch (OperationCanceledException)
        {
            return GenerationOutcome.Canceled;
        }
    }

    // another file of the same name (from another folder) gets a number, brand-2.png, instead of replacing the first
    private static string? NextTo(string folder, string? path, Dictionary<string, string> copied)
    {
        if (path is null || !Path.IsPathRooted(path) || !File.Exists(path))
        {
            return path;
        }

        var name = Path.GetFileName(path);
        for (var number = 2; copied.TryGetValue(name, out var other) && !string.Equals(Path.GetFullPath(other), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase); number++)
        {
            name = $"{Path.GetFileNameWithoutExtension(path)}-{number}{Path.GetExtension(path)}";
        }

        copied[name] = path;
        File.Copy(path, Path.Combine(folder, name), overwrite: true);
        return name;
    }

    public async Task<bool> InstallCliAsync(StudioSettings settings, Action<CliLine> onLine, CancellationToken cancellationToken)
    {
        var args = CommandLine.InstallCli(settings.PackageFeed);
        onLine(new CliLine(CliLineKind.Command, "dotnet " + CommandLine.Format(args)));
        try
        {
            return await run(new CliInvocation("dotnet", []).Start(args), (line, error) => onLine(CliLine.Parse(line, error)), cancellationToken) == 0;
        }
        catch (Win32Exception exception)
        {
            onLine(new CliLine(CliLineKind.Error, exception.Message));
            return false;
        }
    }

    /// <summary>
    /// Writes a secret into the user secrets of the created app host (dotnet user-secrets set); the value shows in no log line.
    /// </summary>
    public async Task<bool> StoreSecretAsync(string appHostProject, string name, string value, Action<CliLine> onLine, CancellationToken cancellationToken)
    {
        const string Mask = "********";
        onLine(new CliLine(CliLineKind.Command, CommandLine.Format(["dotnet", "user-secrets", "set", name, Mask, "--project", appHostProject])));
        var start = new System.Diagnostics.ProcessStartInfo("dotnet");
        foreach (var arg in new[] { "user-secrets", "set", name, value, "--project", appHostProject })
        {
            start.ArgumentList.Add(arg);
        }

        try
        {
            return await run(start, (line, error) => onLine(CliLine.Parse(line.Replace(value, Mask, StringComparison.Ordinal), error)), cancellationToken) == 0;
        }
        catch (Win32Exception exception)
        {
            onLine(new CliLine(CliLineKind.Error, exception.Message));
            return false;
        }
    }

    /// <summary>
    /// coworkee deploy &lt;target&gt; [options] in the app's folder: the deployment artifacts, the images (compose), the Azure deployment (azure --apply)
    /// and the addresses and sign-in at the end. Its input is closed, so it asks nothing and takes the defaults.
    /// </summary>
    public Task<int> DeployAsync(string appRoot, IReadOnlyList<string> args, StudioSettings settings, Action<CliLine> onLine, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment = null) =>
        RunCliAsync(CliInvocation.Resolve(settings.CliPath), ["deploy", .. args], settings, onLine, cancellationToken, appRoot, closeInput: true, environment);

    /// <summary>
    /// A program whose output the Studio reads (the Azure CLI): its exit code, stdout and stderr; throws Win32Exception when it is missing.
    /// <paramref name="environment"/> goes to the process only (AZURE_CONFIG_DIR of an app's own sign-in), never into a log.
    /// </summary>
    public async Task<(int ExitCode, string Output, string Error)> CaptureAsync(string program, IEnumerable<string> args, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardInput = true };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        var output = new System.Text.StringBuilder();
        var error = new System.Text.StringBuilder();
        var exit = await run(start, (line, isError) =>
        {
            lock (output)
            {
                (isError ? error : output).AppendLine(line);
            }
        }, cancellationToken);
        return (exit, output.ToString().Trim(), error.ToString().Trim());
    }

    /// <summary>coworkee with <paramref name="args"/> (deploy azure --github ...) in the app's folder.</summary>
    public Task<int> DeployWorkflowAsync(string appRoot, string[] args, StudioSettings settings, Action<CliLine> onLine, CancellationToken cancellationToken) =>
        RunCliAsync(CliInvocation.Resolve(settings.CliPath), args, settings, onLine, cancellationToken, appRoot);

    /// <summary>dotnet run of the app host, with every line of its output; canceling stops the app host and what it started.</summary>
    public Task<int> RunAppAsync(string appHostProject, StudioSettings settings, Action<string, bool> output, CancellationToken cancellationToken)
    {
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { ArgumentList = { "run", "--project", appHostProject }, WorkingDirectory = Path.GetDirectoryName(appHostProject) };
        // since Aspire 17 dotnet run hands over to aspire run, whose screen has neither the dashboard login line nor the started line AspireOutput reads
        start.Environment["ASPIRE_SUPPRESS_CLI_RUN_HOOK"] = "1";
        if (!string.IsNullOrWhiteSpace(settings.PackageFeed))
        {
            start.Environment["RestoreAdditionalProjectSources"] = settings.PackageFeed;
        }

        return run(start, output, cancellationToken);
    }

    private Task<int> RunCliAsync(CliInvocation cli, string[] args, StudioSettings settings, Action<CliLine> onLine, CancellationToken cancellationToken, string? workingDirectory = null,
        bool closeInput = false, IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = cli.Start(args, workingDirectory);
        start.RedirectStandardInput = closeInput;
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        if (!string.IsNullOrWhiteSpace(settings.PackageFeed))
        {
            // MSBuild reads environment variables as properties: every restore of the new app also uses the feed
            start.Environment["RestoreAdditionalProjectSources"] = settings.PackageFeed;
        }

        onLine(new CliLine(CliLineKind.Command, CommandLine.Format([cli.FileName, .. cli.Prefix, .. args])));
        return run(start, (line, error) => onLine(CliLine.Parse(line, error)), cancellationToken);
    }
}
