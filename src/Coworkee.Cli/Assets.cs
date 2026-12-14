using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli;

/// <summary>Logo, sign-in media and background of <c>coworkee new</c>: local files go into the wwwroot of the web client, the template gets their address there.</summary>
internal static class Assets
{
    public static string TemplateValue(string id, string value) => id switch
    {
        "logo" => Path.GetFileName(value),
        "signInMedia" or "signInBackground" when !SpecValidator.IsWebAddress(value) => "/media/" + Path.GetFileName(value),
        _ => value,
    };

    /// <summary>The files of the spec's options into the web client; <paramref name="include"/> narrows them (coworkee add: the changed ones), default: the ones the spec sets.</summary>
    public static void Copy(NewSettings settings, IReadOnlyDictionary<string, string?> values, Func<string, bool>? include = null)
    {
        include ??= id => SpecOptions.IsSet(settings.Spec, id);
        var wwwroot = Path.Combine(settings.Output, "src", $"{settings.Spec.Name}.Web.Client", "wwwroot");
        if (include("logo") && values["logo"] is { } logo)
        {
            Copy(settings, "logo", logo, wwwroot);
        }

        foreach (var id in new[] { "signInMedia", "signInBackground" })
        {
            if (include(id) && OptionCatalog.IsActive(OptionCatalog.Find(id)!, values) && values[id] is { } media && !SpecValidator.IsWebAddress(media))
            {
                Copy(settings, id, media, Path.Combine(wwwroot, "media"));
            }
        }
    }

    // checked again here: whatever lands in wwwroot is served to everyone
    private static void Copy(NewSettings settings, string id, string value, string folder)
    {
        if (SpecValidator.FileProblem(id, value, settings.BaseDirectory, settings.TrustedFiles?.Contains(value) == true) is { } problem)
        {
            throw new CliException($"{id}: '{value}' {problem}.");
        }

        var file = Path.Combine(settings.BaseDirectory, value);
        Directory.CreateDirectory(folder);
        File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
    }
}
