using Coworkee.Application.Messaging;
using Coworkee.Contracts.Captcha;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Account.Captcha;

internal sealed class CaptchaProviderHandlers(CaptchaProviders providers, CaptchaVerifier verifier, CoworkeeDbContext db, ICurrentUser currentUser, IServiceProvider services)
    : IHandler<GetCaptchaProviders, Result<IReadOnlyList<CaptchaProviderDto>>>,
      IHandler<SaveCaptchaProvider, Result<Guid>>,
      IHandler<DeleteCaptchaProvider, Result>,
      IHandler<TestCaptchaProvider, Result<CaptchaTestResultDto>>
{
    private static readonly Error Forbidden = Error.Forbidden("captcha.global_forbidden", "Captcha providers can only be changed from the system tenant.");

    private static readonly Error NotFound = Error.NotFound("captcha.provider_not_found", "The captcha provider configuration does not exist.");

    public async Task<Result<IReadOnlyList<CaptchaProviderDto>>> HandleAsync(GetCaptchaProviders query, CancellationToken cancellationToken) =>
        await IsSystemAsync(cancellationToken)
            ? Result<IReadOnlyList<CaptchaProviderDto>>.Success([.. (await providers.GetAllAsync(cancellationToken)).Select(p => p.ToDto())])
            : Forbidden;

    public async Task<Result<Guid>> HandleAsync(SaveCaptchaProvider command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return Forbidden;
        }

        var all = (await providers.GetAllAsync(cancellationToken)).ToList();
        var request = command.Provider;
        var newSecret = string.IsNullOrWhiteSpace(request.SecretKey) ? null : request.SecretKey.Trim();
        var index = command.Id is { } id ? all.FindIndex(p => p.Id == id) : -1;
        if (command.Id is not null && index < 0)
        {
            return NotFound;
        }

        // a secret key belongs to one provider account: another type needs its own
        if (index >= 0 && newSecret is null && all[index].Type != request.Type)
        {
            return Error.Validation("Provider.SecretKey", "Another provider type needs its own secret key.");
        }

        var saved = new CaptchaProviderConfig(command.Id ?? Guid.CreateVersion7(), request.Name.Trim(), request.Type, request.SiteKey.Trim(),
            newSecret ?? (index >= 0 ? all[index].SecretKey : null), request.Type == CaptchaProviderType.ReCaptchaV3 ? request.ScoreThreshold : null, request.Enabled);
        if (index >= 0)
        {
            all[index] = saved;
        }
        else
        {
            all.Add(saved);
        }

        return await providers.SaveAsync(all, cancellationToken) is { } invalid ? invalid : saved.Id;
    }

    public async Task<Result> HandleAsync(DeleteCaptchaProvider command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return Forbidden;
        }

        var all = (await providers.GetAllAsync(cancellationToken)).ToList();
        if (all.RemoveAll(p => p.Id == command.Id) == 0)
        {
            return NotFound;
        }

        // a chosen configuration that is gone refuses sign-ins (fail closed): the global choice and every tenant's own must name another one first
        var chosen = await db.Set<SettingValue>().AsNoTracking()
            .Where(s => s.Name == CaptchaSettings.SignIn || s.Name == CaptchaSettings.Registration || s.Name == CaptchaSettings.Widgets)
            .Select(s => s.Value)
            .ToListAsync(cancellationToken);
        if (chosen.Any(value => Guid.TryParse(value, out var id) && id == command.Id))
        {
            return Error.Conflict("captcha.provider_in_use", "The sign-in, the registration or the web components use this captcha provider; choose another one first.");
        }

        return await providers.SaveAsync(all, cancellationToken) is { } invalid ? invalid : Result.Success();
    }

    public async Task<Result<CaptchaTestResultDto>> HandleAsync(TestCaptchaProvider query, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return Forbidden;
        }

        if (await providers.FindAsync(query.Id, cancellationToken) is not { } provider)
        {
            return NotFound;
        }

        var result = await verifier.VerifyAsync(provider, query.Token, query.RemoteIp, CaptchaSettings.TestAction, cancellationToken);
        // the test shows the provider's real answer: fail-open does not turn an outage into a pass here
        return new CaptchaTestResultDto(result.Succeeded && result.Failure is null, result.Failure, result.Score);
    }

    private async Task<bool> IsSystemAsync(CancellationToken cancellationToken) =>
        currentUser.TenantId is { } tenantId
        && services.GetService<ITenantDirectory>() is { } tenants
        && await tenants.IsSystemTenantAsync(tenantId, cancellationToken);
}
