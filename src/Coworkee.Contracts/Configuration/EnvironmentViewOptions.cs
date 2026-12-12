namespace Coworkee.Contracts.Configuration;

/// <summary>Settings of the environment view (<c>Coworkee:EnvironmentView</c>); the app host sets them on Azure.</summary>
public sealed class EnvironmentViewOptions
{
    public const string Section = "Coworkee:EnvironmentView";

    /// <summary>The id of the resource group whose container apps and jobs the view reads; without it the view shows the own process only.</summary>
    public string? ResourceGroupId { get; set; }

    /// <summary>
    /// The OAuth clients whose user tokens open the view: the app's own web client (the app host sets it). A token the user got for another
    /// client (a partner's app, a tool) is refused even after a fresh sign-in; without an entry nobody gets in.
    /// </summary>
    public List<string> Clients { get; set; } = [];
}
