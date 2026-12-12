namespace Coworkee.Contracts.Monitoring;

/// <summary>The error codes of the environment view.</summary>
public static class EnvironmentErrorCodes
{
    /// <summary>403: only the administrators of the system tenant see the environment.</summary>
    public const string SystemAdminOnly = "environment.system_admin_only";

    /// <summary>403: an administrator of the system tenant, but with a token of another client than the app's administration (web) app.</summary>
    public const string WrongClient = "environment.wrong_client";

    /// <summary>401: the sign-in is older than 5 minutes; sign in again.</summary>
    public const string StepUpRequired = "environment.step_up_required";

    /// <summary>404: no such resource or variable.</summary>
    public const string NotFound = "environment.not_found";
}
