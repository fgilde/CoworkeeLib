using Coworkee.Identity.Users.Fields;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

public static class UserFieldServiceCollectionExtensions
{
    /// <summary>
    /// Declares user fields of the app; call it where both hosts load it (the infrastructure module of the template), as often as needed.
    /// A bad declaration stops the start with its key named.
    /// </summary>
    public static IServiceCollection AddUserFields(this IServiceCollection services, Action<UserFieldsBuilder> configure)
    {
        services.AddOptions<UserFieldOptions>().Configure(options => configure(new UserFieldsBuilder(options))).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<UserFieldOptions>, UserFieldOptionsValidation>());
        return services;
    }
}
