using Coworkee.Contracts.Identity;

namespace Coworkee.Client.Blazor.Api;

/// <summary>The user fields: the ones in force for every signed-in user, their definitions for the system tenant's settings managers.</summary>
public interface IUserFieldApi
{
    /// <summary>The active fields by order.</summary>
    Task<IReadOnlyList<UserFieldDefinition>> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Every field with its defaults and the admin's changes, deleted ones included.</summary>
    Task<IReadOnlyList<UserFieldAdminDto>> GetAdminAsync(CancellationToken cancellationToken = default);

    Task<UserFieldAdminDto> CreateAsync(UserFieldRequest field, CancellationToken cancellationToken = default);

    Task<UserFieldAdminDto> UpdateAsync(string key, UserFieldRequest field, CancellationToken cancellationToken = default);

    /// <summary>Returns a built-in or code field to the values of the code.</summary>
    Task ResetAsync(string key, CancellationToken cancellationToken = default);

    Task ReorderAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default);

    Task ArchiveAsync(string key, CancellationToken cancellationToken = default);

    Task RestoreAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Removes the values of a deleted field from every user and frees its key; the number of users that had one.</summary>
    Task<int> DeleteValuesAsync(string key, CancellationToken cancellationToken = default);
}

internal sealed class UserFieldApi(HttpClient http) : ApiClientBase(http), IUserFieldApi
{
    private const string Fields = "api/v1/identity/user-fields";

    public Task<IReadOnlyList<UserFieldDefinition>> GetAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<UserFieldDefinition>>(Fields, cancellationToken);

    public Task<IReadOnlyList<UserFieldAdminDto>> GetAdminAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<UserFieldAdminDto>>($"{Fields}/admin", cancellationToken);

    public Task<UserFieldAdminDto> CreateAsync(UserFieldRequest field, CancellationToken cancellationToken = default) =>
        SendAsync<UserFieldAdminDto>(HttpMethod.Post, Fields, field, cancellationToken);

    public Task<UserFieldAdminDto> UpdateAsync(string key, UserFieldRequest field, CancellationToken cancellationToken = default) =>
        SendAsync<UserFieldAdminDto>(HttpMethod.Put, $"{Fields}/{Uri.EscapeDataString(key)}", field, cancellationToken);

    public Task ResetAsync(string key, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"{Fields}/{Uri.EscapeDataString(key)}/override", null, cancellationToken);

    public Task ReorderAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, $"{Fields}/order", new UserFieldOrderRequest(keys), cancellationToken);

    public Task ArchiveAsync(string key, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Fields}/{Uri.EscapeDataString(key)}/archive", null, cancellationToken);

    public Task RestoreAsync(string key, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Fields}/{Uri.EscapeDataString(key)}/restore", null, cancellationToken);

    public Task<int> DeleteValuesAsync(string key, CancellationToken cancellationToken = default) =>
        SendAsync<int>(HttpMethod.Delete, $"{Fields}/{Uri.EscapeDataString(key)}/values", null, cancellationToken);
}
