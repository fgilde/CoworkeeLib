using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli;

/// <summary>Logo, sign-in media and background of <c>coworkee new</c>: local files go into the wwwroot of the web client, the template gets their address there.</summary>
internal static class Assets
{
    public static string TemplateValue(string id, string value) => id switch
    {
        "logo" => Path.GetFileName(value),
        "signInMedia" or "signInBackground" or "signInBackgroundVideo" when !SpecValidator.IsWebAddress(value) => "/media/" + Path.GetFileName(value),
        _ => value,
    };

    /// <summary>The files of the spec's options into the web client; <paramref name="include"/> narrows them (coworkee add: the changed ones), default: the ones the spec sets.</summary>
    public static void Copy(NewSettings settings, IReadOnlyDictionary<string, string?> values, Func<string, bool>? include = null, bool replace = true)
    {
        foreach (var (source, target) in Check(settings, values, include, replace))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
    }

    /// <summary>
    /// The files <see cref="Copy"/> writes, checked: a CliException for a file that may not be served or that would replace a different file of its name,
    /// one of this call or, without <paramref name="replace"/> (coworkee add), one the app has already. <c>coworkee new</c> replaces the template's own
    /// (a logo named like the default).
    /// </summary>
    public static IReadOnlyList<(string Source, string Target)> Check(NewSettings settings, IReadOnlyDictionary<string, string?> values, Func<string, bool>? include = null,
        bool replace = true)
    {
        include ??= id => SpecOptions.IsSet(settings.Spec, id);
        var wwwroot = Path.Combine(settings.Output, "src", $"{settings.Spec.Name}.Web.Client", "wwwroot");
        var files = new List<(string Source, string Target)>();
        if (include("logo") && values["logo"] is { } logo)
        {
            files.Add(Checked(settings, "logo", logo, wwwroot, replace, files));
        }

        foreach (var id in new[] { "signInMedia", "signInBackground", "signInBackgroundVideo" })
        {
            if (include(id) && OptionCatalog.IsActive(OptionCatalog.Find(id)!, values) && values[id] is { } media && !SpecValidator.IsWebAddress(media))
            {
                files.Add(Checked(settings, id, media, Path.Combine(wwwroot, "media"), replace, files));
            }
        }

        return files;
    }

    // checked again here: whatever lands in wwwroot is served to everyone
    private static (string Source, string Target) Checked(NewSettings settings, string id, string value, string folder, bool replace, List<(string Source, string Target)> files)
    {
        if (SpecValidator.FileProblem(id, value, settings.BaseDirectory, settings.TrustedFiles?.Contains(value) == true) is { } problem)
        {
            throw new CliException($"{id}: '{value}' {problem}.");
        }

        var source = Path.Combine(settings.BaseDirectory, value);
        var target = Path.Combine(folder, Path.GetFileName(source));
        var other = files.FirstOrDefault(f => string.Equals(f.Target, target, StringComparison.OrdinalIgnoreCase)).Source
            ?? (!replace && File.Exists(target) ? target : null);
        if (other is not null && !File.ReadAllBytes(other).AsSpan().SequenceEqual(File.ReadAllBytes(source)))
        {
            throw new CliException($"{id}: {Path.GetRelativePath(settings.Output, target).Replace('\\', '/')} would be a different file; give '{value}' another name.");
        }

        return (source, target);
    }
}
