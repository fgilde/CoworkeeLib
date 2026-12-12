using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Identity.Tests;

public sealed class SystemAdminsTests(IdentityApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        _setup = await app.SetupAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_admin_of_the_system_tenant_is_a_system_admin() =>
        (await IsAsync(_setup.AdminUserId, _setup.TenantId)).ShouldBeTrue();

    [Fact]
    public async Task The_admin_of_another_tenant_is_not()
    {
        var (userId, tenantId) = await CreateUserAsync(otherTenant: true, admin: true);

        (await IsAsync(userId, tenantId)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_user_of_the_system_tenant_without_the_admin_role_is_not()
    {
        var (userId, tenantId) = await CreateUserAsync(otherTenant: false, admin: false);

        (await IsAsync(userId, tenantId)).ShouldBeFalse();
    }

    private async Task<bool> IsAsync(Guid userId, Guid tenantId)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        return await SystemAdmins.IsSystemAdminAsync(scope.ServiceProvider, userId, tenantId, TestContext.Current.CancellationToken);
    }

    private Task<(Guid UserId, Guid TenantId)> CreateUserAsync(bool otherTenant, bool admin) => app.InDbAsync(null, async db =>
    {
        var tenantId = _setup.TenantId;
        if (otherTenant)
        {
            var tenant = new Tenant { Name = "Other", Identifier = "other-" + Guid.NewGuid().ToString("N")[..8] };
            db.Add(tenant);
            tenantId = tenant.Id;
        }

        var email = $"user-{Guid.NewGuid():N}@test.test";
        var user = new User { TenantId = tenantId, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        db.Add(user);
        if (admin)
        {
            var adminRole = await db.Set<Role>().Where(r => r.IsSystem && r.Name == SystemRoles.Admin).Select(r => r.Id).SingleAsync();
            db.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = adminRole });
        }

        return (user.Id, tenantId);
    });
}
