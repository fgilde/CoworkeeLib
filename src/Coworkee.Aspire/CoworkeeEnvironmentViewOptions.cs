namespace Aspire.Hosting;

/// <summary>The environment view (Administration → Monitoring → Environment) in a deployment.</summary>
public sealed class CoworkeeEnvironmentViewOptions
{
    /// <summary>
    /// On Azure Container Apps the view reads every container app and job of the app's resource group: the API gets a user-assigned identity and a
    /// custom role "Coworkee environment reader (resource group)" that may only read them and their secrets, usable in that resource group only.
    /// Opt-in: the deploying account needs <c>Microsoft.Authorization/roleDefinitions/write</c> and <c>roleAssignments/write</c> on the resource
    /// group (Owner or User Access Administrator; a Contributor's deployment fails). Off, the view shows the API's own process.
    /// </summary>
    public bool Azure { get; set; }
}
