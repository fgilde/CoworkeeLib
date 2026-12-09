using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>
/// CORS that follows the widget origins live: <see cref="CoworkeeCors.Policy"/> and <see cref="CoworkeeCors.WithCredentials"/> also allow the sites
/// <see cref="WidgetOriginSet.MayLogin"/> names, <see cref="WidgetCors.Anonymous"/> those <see cref="WidgetOriginSet.MayUseAnonymous"/> names; every other
/// policy is the configured one. A preflight carries no key, so it allows the origins of every publishable key; the key handler checks each key's own.
/// </summary>
internal sealed class WidgetCorsPolicyProvider(IOptions<CorsOptions> options, WidgetOrigins origins) : ICorsPolicyProvider
{
    public async Task<CorsPolicy?> GetPolicyAsync(HttpContext context, string? policyName)
    {
        var name = policyName ?? options.Value.DefaultPolicyName;
        var configured = options.Value.GetPolicy(name);
        if (name == WidgetCors.Anonymous)
        {
            var set = await origins.CurrentAsync(context.RequestAborted);
            return new CorsPolicyBuilder().SetIsOriginAllowed(set.MayUseAnonymous).AllowAnyHeader().AllowAnyMethod().SetPreflightMaxAge(TimeSpan.FromMinutes(10)).Build();
        }

        if (configured is not null && name is CoworkeeCors.Policy or CoworkeeCors.WithCredentials)
        {
            var set = await origins.CurrentAsync(context.RequestAborted);
            return new CorsPolicyBuilder(configured).SetIsOriginAllowed(o => configured.IsOriginAllowed(o) || set.MayLogin(o)).Build();
        }

        return configured;
    }
}
