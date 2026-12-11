using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Settings;
using Coworkee.Widgets;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>
/// The languages of web components inside the app: the app's own (<see cref="CoworkeeLocalizer"/>). A switch works as the app's language menu: kept
/// on this device, saved as the user's setting when signed in, and the layout renders anew in it (an open CMS page loads its translation).
/// </summary>
internal sealed class AppWidgetLanguages(CoworkeeLocalizer l, IServiceProvider services) : IWidgetLanguages
{
    public IReadOnlyList<LanguageDto> Languages => l.Languages;

    public string Culture => l.Culture;

    public event Action? Changed
    {
        add => l.Changed += value;
        remove => l.Changed -= value;
    }

    public async Task UseAsync(string culture)
    {
        await l.UseAsync(culture);
        if (!services.GetRequiredService<IWidgetSession>().IsSignedIn)
        {
            return;
        }

        try
        {
            await services.GetRequiredService<ICoworkeeApi>()
                .SetSettingsAsync(SettingScope.User, new Dictionary<string, string?>(StringComparer.Ordinal) { [LocalizationSettings.Culture] = culture });
        }
        catch (ApiException)
        {
            // kept on this device; the next device starts with the setting as it was
        }
    }
}
