using Coworkee.Theming;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer;

/// <summary>Warns at start about a registered sign-in template without its view: a design naming it shows the default layout, as for any unknown layout.</summary>
internal sealed partial class SignInTemplateViewCheck(IOptions<SignInTemplateOptions> templates, IRazorPageFactoryProvider pages, ILogger<SignInTemplateViewCheck> logger)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var template in templates.Value.Templates.Where(t => !pages.CreateFactory($"/Pages/_Design{t.Name}.cshtml").Success))
        {
            NoView(template.Name, $"Pages/_Design{template.Name}.cshtml");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in template {Name} has no view {View}; the pages show the default layout.")]
    private partial void NoView(string name, string view);
}
