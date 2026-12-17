using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Localization.Persistence;
using Coworkee.Localization.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Localization;

/// <summary>
/// The texts of the language files (every <see cref="ILocalizationResourceContributor"/>, such as the app's <c>Localization/{culture}.json</c>) for
/// server-side texts, and the languages the app offers (<see cref="Application.Localization.IOfferedLanguages"/>), without the localization api: for
/// hosts like the auth server, whose user field labels and language switch then follow the app. <see cref="CoworkeeLocalizationModule"/> builds on it.
/// </summary>
public sealed class CoworkeeTextsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModelContributor, LocalizationModelContributor>());
        services.AddOptions<LocalizationOptions>().BindConfiguration(LocalizationOptions.Section).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Microsoft.Extensions.Options.IValidateOptions<LocalizationOptions>, LocalizationOptionsValidation>());
        services.TryAddSingleton<LocalizationResources>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Application.Localization.ITextTranslator, ResourceTextTranslator>());
        services.TryAddScoped<Application.Localization.IOfferedLanguages, Languages.OfferedLanguages>();
    }
}
