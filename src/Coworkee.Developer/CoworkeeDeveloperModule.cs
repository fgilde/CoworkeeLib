using Coworkee.AspNetCore;
using Coworkee.Core.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Developer;

/// <summary>
/// The developer portal's server side: SDK downloads generated with Kiota from the app's OpenAPI document (<see cref="SdkEndpoints"/>), while
/// the API docs (<c>Coworkee:OpenApi:Enabled</c>) and the portal (<c>Coworkee:OpenApi:Portal</c>) are on.
/// </summary>
public sealed class CoworkeeDeveloperModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddSingleton<SdkGenerator>();

    public void ConfigureApplication(WebApplication app)
    {
        if (app.Services.GetRequiredService<ApiDocsOptions>() is { Enabled: true, Portal: true })
        {
            SdkEndpoints.Map(app);
        }
    }
}
