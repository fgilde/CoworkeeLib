using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

/// <summary>
/// Writes the providers of the code and configuration into the table, so the admin page lists them wherever it runs: at start and whenever the options change.
/// Never their secrets, and never the admin's label or order.
/// </summary>
// ponytail: instances on different versions may flap code rows during a rolling deploy
internal sealed partial class SignInProviderSync(
    IServiceScopeFactory scopes, IOptionsMonitor<AuthServerOptions> options, ExternalSchemes schemes, ILogger<SignInProviderSync> logger) : BackgroundService
{
    private readonly SemaphoreSlim _running = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var changes = options.OnChange(changed => _ = SyncAsync(stoppingToken));
        await SyncAsync(stoppingToken);
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Upserts a row per provider of the code, deletes the code rows whose provider is gone; failures are logged and tried again at the next change.</summary>
    internal async Task SyncAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _running.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            var rows = await db.Set<SignInProvider>().ToDictionaryAsync(r => r.Scheme, StringComparer.OrdinalIgnoreCase, cancellationToken);
            var position = 0;
            foreach (var (scheme, configured) in schemes.CodeProviders())
            {
                if (!rows.Remove(scheme, out var row))
                {
                    row = new SignInProvider { Scheme = scheme, Source = SignInProviderSource.Code };
                    db.Add(row);
                }
                else if (row.Source == SignInProviderSource.Ui)
                {
                    // the code wins; the admin's label and order stay as overrides
                    LogTakenOver(scheme);
                    row.Source = SignInProviderSource.Code;
                    row.ClientSecret = null;
                    row.PrivateKey = null;
                }

                row.TakeFrom(configured);
                row.Position = position++;
            }

            db.RemoveRange(rows.Values.Where(r => r.Source == SignInProviderSource.Code));
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // the table is missing (before the migration) or another instance wrote the same rows
            LogFailed(exception);
        }
        finally
        {
            _running.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in provider {Scheme} of the admin page is now defined in the code or configuration, which wins; its stored secrets were removed.")]
    private partial void LogTakenOver(string scheme);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sign-in providers of the code and configuration could not be written to the table; tried again at the next change of the options.")]
    private partial void LogFailed(Exception exception);
}
