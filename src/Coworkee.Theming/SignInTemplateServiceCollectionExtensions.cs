using Coworkee.Contracts.Theming;
using Coworkee.Theming;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

public static class SignInTemplateServiceCollectionExtensions
{
    /// <summary>
    /// Registers a sign-in template: its view Pages/_Design{<paramref name="name"/>}.cshtml lives on the auth server, this registration (in a module both
    /// the auth server and the api load) names it for the admin page. The app does not start with a bad registration (<see cref="SignInTemplateOptions"/>).
    /// </summary>
    public static IServiceCollection AddSignInTemplate(this IServiceCollection services, string name, string displayName, string? description = null,
        string? thumbnail = null, string baseLayout = SignInLayouts.Card, SignInBlocks supports = SignInBlockSets.WithBrand)
    {
        services.AddOptions<SignInTemplateOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SignInTemplateOptions>, SignInTemplateOptionsValidation>());
        services.Configure<SignInTemplateOptions>(options => options.Templates.Add(new SignInTemplateRegistration(name, displayName)
        {
            Description = description, ThumbnailUrl = thumbnail, BaseLayout = baseLayout, Supports = supports,
        }));
        return services;
    }
}
