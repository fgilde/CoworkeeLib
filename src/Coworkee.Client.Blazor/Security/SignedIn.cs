using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Security;

/// <summary>Whether a user is signed in, for the shell's services that only ask the server for a signed-in user (it answers 401 otherwise).</summary>
internal static class SignedIn
{
    // without an authentication state provider (a host without sign-in), or one that cannot tell (unreachable, a test double without a user), the
    // server decides, as before
    public static async Task<bool> IsSignedInAsync(this AuthenticationStateProvider? authentication)
    {
        if (authentication is null)
        {
            return true;
        }

        try
        {
            return (await authentication.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated == true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return true;
        }
    }

    public static Task<bool> IsSignedInAsync(this IServiceProvider? services) =>
        (services?.GetService(typeof(AuthenticationStateProvider)) as AuthenticationStateProvider).IsSignedInAsync();
}
