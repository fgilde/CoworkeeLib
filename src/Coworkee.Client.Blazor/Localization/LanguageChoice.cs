using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Settings;

namespace Coworkee.Client.Blazor.Localization;

/// <summary>The user choosing a language: the language menu, the command palette, a <c>cw-language-switch</c> on a CMS page.</summary>
public static class LanguageChoice
{
    /// <summary>
    /// Uses <paramref name="culture"/> (kept on this device, the app renders anew) and, when <paramref name="signedIn"/>, saves it as the user's setting so
    /// his other devices start with it. A failed save is ignored: the device keeps the choice, the setting stays as it was.
    /// </summary>
    public static async Task ChooseAsync(this CoworkeeLocalizer l, ICoworkeeApi api, string culture, bool signedIn)
    {
        await l.UseAsync(culture);
        if (!signedIn)
        {
            return;
        }

        try
        {
            await api.SetSettingsAsync(SettingScope.User, new Dictionary<string, string?>(StringComparer.Ordinal) { [LocalizationSettings.Culture] = culture });
        }
        catch (ApiException)
        {
        }
    }
}
