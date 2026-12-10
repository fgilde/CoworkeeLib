using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Captcha;

namespace Coworkee.Client.Blazor.Captcha;

/// <summary>The captcha provider configurations of the sign-in page (system administrators); secret keys go in, never out.</summary>
public interface ICaptchaApi
{
    Task<IReadOnlyList<CaptchaProviderDto>> GetProvidersAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a configuration (<paramref name="id"/> null) or changes one; answers its id.</summary>
    Task<Guid> SaveAsync(Guid? id, CaptchaProviderRequest provider, CancellationToken cancellationToken = default);

    /// <summary>Answers 409 (<see cref="ApiException"/>) while the sign-in, the registration or the web components use it.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CaptchaTestResultDto> TestAsync(Guid id, string token, CancellationToken cancellationToken = default);
}

internal sealed class CaptchaApi(HttpClient http) : ApiClientBase(http), ICaptchaApi
{
    private const string Providers = "api/v1/captcha/providers";

    public Task<IReadOnlyList<CaptchaProviderDto>> GetProvidersAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<CaptchaProviderDto>>(Providers, cancellationToken);

    public Task<Guid> SaveAsync(Guid? id, CaptchaProviderRequest provider, CancellationToken cancellationToken = default) => id is { } existing
        ? SendAsync<Guid>(HttpMethod.Put, $"{Providers}/{existing}", provider, cancellationToken)
        : SendAsync<Guid>(HttpMethod.Post, Providers, provider, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Providers}/{id}", null, cancellationToken);

    public Task<CaptchaTestResultDto> TestAsync(Guid id, string token, CancellationToken cancellationToken = default) =>
        SendAsync<CaptchaTestResultDto>(HttpMethod.Post, $"{Providers}/{id}/test", new CaptchaTestRequest(token), cancellationToken);
}
