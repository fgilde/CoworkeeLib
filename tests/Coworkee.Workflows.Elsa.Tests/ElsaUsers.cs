using System.Net.Http.Json;
using Coworkee.Contracts.Identity;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>Creates users of the test organisation with a role and its permissions through the API, as the admin.</summary>
internal sealed class ElsaUsers(ElsaApp app, SetupResultDto setup)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task<Guid> CreateAsync(string email, string role, params string[] permissions)
    {
        var admin = app.As(setup.AdminUserId, setup.TenantId);
        var user = await ReadAsync<UserDto>(await admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));
        var roles = (await admin.GetFromJsonAsync<List<RoleDto>>("/api/v1/identity/roles", Ct))!;
        var roleId = roles.FirstOrDefault(r => r.Name == role)?.Id ?? await ReadAsync<Guid>(await admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest(role, null), Ct));
        (await admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{roleId}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([roleId]), Ct)).EnsureSuccessStatusCode();
        return user.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
