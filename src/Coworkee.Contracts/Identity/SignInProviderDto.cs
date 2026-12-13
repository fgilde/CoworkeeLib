namespace Coworkee.Contracts.Identity;

/// <summary>Where a sign-in provider comes from: the host's code or configuration, or the admin page.</summary>
public enum SignInProviderSource
{
    Code,
    Ui,
}
