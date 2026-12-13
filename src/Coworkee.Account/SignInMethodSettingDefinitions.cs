using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

namespace Coworkee.Account;

/// <summary>The sign-in methods on the sign-in page of the admin; whether a selection works is checked where it is saved (the auth store's write check).</summary>
internal sealed class SignInMethodSettingDefinitions : ISettingDefinitionContributor
{
    public const string Group = "SignIn";

    public void Define(SettingDefinitionContext context) =>
        context.Group(Group, "Sign-in methods", page: "/admin/sign-in")
            .Add(AuthSettings.SignInMethods, "Sign-in methods", SettingType.String, [SettingScope.Global],
                description: "The password and the sign-in providers the sign-in page offers; empty offers all of them.", check: Problem)
            .Add(AuthSettings.SkipToSingleProvider, "Go straight to the only sign-in provider", SettingType.Bool, [SettingScope.Global], "false",
                description: "When a single sign-in provider is the only sign-in method, the sign-in page sends visitors to it at once.");

    private static string? Problem(string value) =>
        value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(k => !SignInMethodKeys.IsValid(k)) is { } bad
            ? $"{bad} is no sign-in method: use password or the scheme of a sign-in provider."
            : null;
}
