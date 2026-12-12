namespace Coworkee.Contracts.Monitoring;

/// <summary>Which resources the environment view shows.</summary>
public enum EnvironmentSourceState
{
    /// <summary>Only the API's own process (locally: the rest is in the Aspire dashboard).</summary>
    ProcessOnly,

    /// <summary>Every container app and job of the resource group.</summary>
    Azure,

    /// <summary>Runs in Azure Container Apps without the Azure source (<c>EnvironmentView.Azure</c> is off): the own process only.</summary>
    AzureOff,

    /// <summary>The Azure source failed (role not assigned yet, Azure not answering): the own process only.</summary>
    AzureFailed,
}
