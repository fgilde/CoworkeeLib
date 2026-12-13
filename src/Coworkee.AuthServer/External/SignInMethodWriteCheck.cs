using Coworkee.Contracts.Configuration;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.AuthServer.External;

/// <summary>Refuses a selection of sign-in methods with unknown keys or without a working method, on whichever host saves the settings.</summary>
internal sealed class SignInMethodWriteCheck(CoworkeeDbContext db, IEnumerable<ExternalSchemeHandler> handlers) : ISettingWriteCheck
{
    public string Name => AuthSettings.SignInMethods;

    public async Task<string?> CheckAsync(string? value, CancellationToken cancellationToken) =>
        SignInMethodRules.Check(value, Available(await db.Set<SignInProvider>().AsNoTracking().ToListAsync(cancellationToken), handlers));

    /// <summary>The schemes of the providers this host can offer, in the admin list's order: the table holds those of the code as well.</summary>
    internal static IReadOnlyList<string> Available(IEnumerable<SignInProvider> rows, IEnumerable<ExternalSchemeHandler> handlers)
    {
        var types = handlers.Select(h => h.Type).ToHashSet();
        return [.. SignInProvider.Ordered(rows).Where(r => types.Contains(r.Type)).Select(r => r.Scheme)];
    }
}
