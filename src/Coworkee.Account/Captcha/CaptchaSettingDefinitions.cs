using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

namespace Coworkee.Account.Captcha;

/// <summary>
/// The captcha settings belong to the sign-in page (its Captcha section), so the group names that page and the generic settings pages leave it out.
/// The choices allow a tenant's own value, which applies where the page knows the tenant (the registration: the system tenant); before sign-in it does not, so the global value applies.
/// </summary>
internal sealed class CaptchaSettingDefinitions : ISettingDefinitionContributor
{
    public const string Group = "Captcha";

    public void Define(SettingDefinitionContext context) =>
        context.Group(Group, "Captcha", page: "/admin/sign-in")
            .Add(CaptchaSettings.SignIn, "Captcha on the sign-in", SettingType.String, [SettingScope.Global, SettingScope.Tenant], string.Empty,
                description: "The provider configuration the password sign-in form shows; empty shows none. A tenant's empty value inherits the global choice.")
            .Add(CaptchaSettings.Registration, "Captcha on the registration", SettingType.String, [SettingScope.Global, SettingScope.Tenant], string.Empty,
                description: "The provider configuration the registration shows before it creates the account; empty shows none. A tenant's empty value inherits the global choice.")
            .Add(CaptchaSettings.Widgets, "Captcha on web components", SettingType.String, [SettingScope.Global], string.Empty,
                description: "The provider configuration anonymous web components on other sites show before they send a form; empty shows none.")
            .Add(CaptchaSettings.FailOpen, "Let forms pass while the captcha cannot be checked", SettingType.Bool, [SettingScope.Global], "false",
                description: "Off refuses sign-ins, registrations and the forms of anonymous web components while the provider does not answer within 5 seconds, refuses the configuration (wrong secret or site key) or the chosen configuration cannot be read.")
            .Add(CaptchaSettings.Providers, "Captcha providers", SettingType.Secret, [SettingScope.Global],
                description: "The provider configurations, encrypted; changed only through the captcha section of the sign-in page.");
}
