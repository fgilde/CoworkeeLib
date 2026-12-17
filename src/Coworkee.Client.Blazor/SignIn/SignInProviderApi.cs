using Coworkee.Client.Blazor.Api;
using Coworkee.Contracts.Identity;

namespace Coworkee.Client.Blazor.SignIn;

/// <summary>The sign-in providers of the sign-in page (system administrators); secrets go in, never out.</summary>
public interface ISignInProviderApi
{
    /// <summary>The providers in their order, the types this host can add, the auth server's address and the sign-in methods in force.</summary>
    Task<SignInProvidersDto> GetAsync(CancellationToken cancellationToken = default);

    Task<SignInProviderDto> CreateAsync(SignInProviderRequest provider, CancellationToken cancellationToken = default);

    Task<SignInProviderDto> UpdateAsync(Guid id, SignInProviderRequest provider, CancellationToken cancellationToken = default);

    /// <summary>The button label, also of a provider from code (its override); null goes back to the default.</summary>
    Task<SignInProviderDto> SetLabelAsync(Guid id, string? label, CancellationToken cancellationToken = default);

    Task ReorderAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>Answers 409 (<see cref="ApiException"/>, code <c>sign_in.last_method</c>) when the provider is the last way to sign in.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

internal sealed class SignInProviderApi(HttpClient http) : ApiClientBase(http), ISignInProviderApi
{
    private const string Providers = "api/v1/identity/sign-in-providers";

    public Task<SignInProvidersDto> GetAsync(CancellationToken cancellationToken = default) => GetAsync<SignInProvidersDto>(Providers, cancellationToken);

    public Task<SignInProviderDto> CreateAsync(SignInProviderRequest provider, CancellationToken cancellationToken = default) =>
        SendAsync<SignInProviderDto>(HttpMethod.Post, Providers, provider, cancellationToken);

    public Task<SignInProviderDto> UpdateAsync(Guid id, SignInProviderRequest provider, CancellationToken cancellationToken = default) =>
        SendAsync<SignInProviderDto>(HttpMethod.Put, $"{Providers}/{id}", provider, cancellationToken);

    public Task<SignInProviderDto> SetLabelAsync(Guid id, string? label, CancellationToken cancellationToken = default) =>
        SendAsync<SignInProviderDto>(HttpMethod.Put, $"{Providers}/{id}/label", new SignInProviderLabelRequest(label), cancellationToken);

    public Task ReorderAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, $"{Providers}/order", new SignInProviderOrderRequest(ids), cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, $"{Providers}/{id}", null, cancellationToken);
}
