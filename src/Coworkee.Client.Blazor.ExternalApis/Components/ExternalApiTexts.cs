using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.ExternalApis;
using MudBlazor;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

internal static class ExternalApiTexts
{
    public static string Auth(ExternalApiAuth auth, CoworkeeLocalizer l) => auth switch
    {
        ExternalApiAuth.Bearer => l["Bearer token"],
        ExternalApiAuth.ApiKey => l["API key"],
        ExternalApiAuth.Basic => l["User and password"],
        ExternalApiAuth.OAuthClientCredentials => l["OAuth client credentials"],
        _ => l["None"],
    };

    public static string Status(ExternalApiJobStatus status, CoworkeeLocalizer l) => status switch
    {
        ExternalApiJobStatus.Queued => l["Queued"],
        ExternalApiJobStatus.Running => l["Running"],
        ExternalApiJobStatus.Waiting => l["Waiting for the result"],
        ExternalApiJobStatus.Succeeded => l["Succeeded"],
        _ => l["Failed"],
    };

    public static Color Color(ExternalApiJobStatus status) => status switch
    {
        ExternalApiJobStatus.Succeeded => MudBlazor.Color.Success,
        ExternalApiJobStatus.Failed => MudBlazor.Color.Error,
        ExternalApiJobStatus.Waiting => MudBlazor.Color.Info,
        _ => MudBlazor.Color.Default,
    };

    public static string Body(ExternalApiBodyMode mode, CoworkeeLocalizer l) => mode switch
    {
        ExternalApiBodyMode.PerRecord => l["One call per record"],
        ExternalApiBodyMode.Array => l["One call, the records as array"],
        ExternalApiBodyMode.Object => l["One call, the records in an object"],
        _ => l["No body"],
    };
}
