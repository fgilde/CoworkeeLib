using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer;

/// <summary>
/// The auth server's options as last validated: a configuration reload that fails the validation (a bad sign-in provider, for example) keeps the last valid
/// options in force and logs the failure once per change, instead of failing every request that reads them.
/// </summary>
public sealed partial class AuthServerOptionsInForce(IOptionsMonitor<AuthServerOptions> options, ILogger<AuthServerOptionsInForce> logger)
{
    private AuthServerOptions? _valid;
    private string? _reported;

    public AuthServerOptions Current
    {
        get
        {
            try
            {
                var current = options.CurrentValue;
                (_valid, _reported) = (current, null);
                return current;
            }
            catch (OptionsValidationException exception) when (_valid is not null)
            {
                if (Interlocked.Exchange(ref _reported, exception.Message) != exception.Message)
                {
                    LogInvalid(exception);
                }

                return _valid;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The changed configuration of the auth server is not valid; the last valid one stays in force.")]
    private partial void LogInvalid(Exception exception);
}
