namespace Coworkee.Contracts.Configuration;

/// <summary>Settings of the environment view (<c>Coworkee:EnvironmentView</c>); the app host sets them on Azure.</summary>
public sealed class EnvironmentViewOptions
{
    public const string Section = "Coworkee:EnvironmentView";

    /// <summary>The id of the resource group whose container apps and jobs the view reads; without it the view shows the own process only.</summary>
    public string? ResourceGroupId { get; set; }
}
