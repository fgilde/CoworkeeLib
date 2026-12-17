namespace Coworkee.Contracts.Auditing;

/// <summary>The actions of the security log; apps may write their own names.</summary>
public static class SecurityActions
{
    public const string SignIn = "SignIn";
    public const string SignOut = "SignOut";
    public const string LockedOut = "LockedOut";
    public const string Unlocked = "Unlocked";
    public const string PasswordChanged = "PasswordChanged";
    public const string EmailChanged = "EmailChanged";
    public const string TwoFactorEnabled = "TwoFactorEnabled";
    public const string TwoFactorDisabled = "TwoFactorDisabled";
    public const string PasskeyAdded = "PasskeyAdded";
    public const string PasskeyRemoved = "PasskeyRemoved";
    public const string ExternalLoginLinked = "ExternalLoginLinked";
    public const string ExternalLoginRemoved = "ExternalLoginRemoved";
    public const string ImpersonationStarted = "ImpersonationStarted";
    public const string ImpersonationEnded = "ImpersonationEnded";
    public const string SessionEnded = "SessionEnded";
    public const string ApiKeyCreated = "ApiKeyCreated";
    public const string ApiKeyRevoked = "ApiKeyRevoked";
    public const string ApiKeyUsed = "ApiKeyUsed";
    public const string RoleAssigned = "RoleAssigned";
    public const string RoleRemoved = "RoleRemoved";
    public const string PermissionGranted = "PermissionGranted";
    public const string PermissionRevoked = "PermissionRevoked";

    /// <summary>
    /// A registration whose captcha did not pass: refused before the account exists (<c>Succeeded</c> false), or let through by <c>Captcha.FailOpen</c>
    /// while the provider could not check it (<c>Succeeded</c> true, details <c>failOpen: true</c>). Registrations with a passed captcha are not logged here.
    /// </summary>
    public const string Registration = "Registration";

    /// <summary>The environment view was opened (details: <c>state</c>, <c>resources</c>); refused for anyone but the administrators of the system tenant.</summary>
    public const string EnvironmentViewed = "EnvironmentViewed";

    /// <summary>A value of the environment view was read (details: <c>resource</c>, <c>name</c>, <c>purpose</c>; never the value).</summary>
    public const string EnvironmentValueRead = "EnvironmentValueRead";

    public static readonly IReadOnlyList<string> All =
    [
        SignIn, SignOut, LockedOut, Unlocked, PasswordChanged, EmailChanged, TwoFactorEnabled, TwoFactorDisabled, PasskeyAdded, PasskeyRemoved, ExternalLoginLinked, ExternalLoginRemoved,
        ImpersonationStarted, ImpersonationEnded, SessionEnded, ApiKeyCreated, ApiKeyRevoked, ApiKeyUsed, RoleAssigned, RoleRemoved, PermissionGranted, PermissionRevoked, Registration,
        EnvironmentViewed, EnvironmentValueRead,
    ];
}
