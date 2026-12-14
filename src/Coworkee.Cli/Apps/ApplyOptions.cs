namespace Coworkee.Cli.Apps;

/// <summary>
/// How <c>coworkee add</c>/<c>remove</c> runs: the template from <see cref="TemplateSource"/> or nuget.org, or one already installed in <see cref="Hive"/>;
/// <see cref="SpecFolder"/> is the folder of the spec of <c>add --spec</c>, where a changed logo or sign-in media is taken from.
/// </summary>
internal sealed record ApplyOptions(bool DryRun, bool RequireClean, string? TemplateSource = null, string? Hive = null, bool Migration = true, string? SpecFolder = null);
