using Coworkee.Application.Authorization;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.ApiKeys;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

public sealed class PublishableKeyRuntimeTests(IdentityApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        _setup = await app.SetupAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed record KeyUser(Guid UserId, Guid TenantId, string[] Scopes, bool Publishable) : ICurrentUser
    {
        Guid? ICurrentUser.UserId => UserId;
        Guid? ICurrentUser.TenantId => TenantId;
        public bool IsAuthenticated => true;
        public IReadOnlyCollection<string> Roles => [];
        public string? ClientId => null;
        public IReadOnlyCollection<string> ClientPermissions => [];
        public Guid? ApiKeyId => Guid.CreateVersion7();
        public IReadOnlyCollection<string>? PermissionScopes => Scopes;
        public Guid? ImpersonatorId => null;
        public bool IsInteractive => false;
        public bool IsPublishableKey => Publishable;
    }

    private async Task<bool> GrantedAsync(bool publishable, string permission)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        using var actor = CurrentUserScope.Begin(new KeyUser(_setup.AdminUserId, _setup.TenantId, [permission], publishable));
        return await scope.ServiceProvider.GetRequiredService<IPermissionChecker>().IsGrantedAsync(permission, TestContext.Current.CancellationToken);
    }

    // the scope was allowed when the key was created; the app config denies it later
    [Fact]
    public async Task A_publishable_key_loses_a_stored_scope_the_rules_refuse_now_and_a_personal_key_keeps_it()
    {
        var options = app.App.Services.GetRequiredService<IOptions<ApiKeyOptions>>().Value;
        var before = options.PublishableScopes;
        try
        {
            options.PublishableScopes = [IdentityPermissions.Users.View];
            (await GrantedAsync(true, IdentityPermissions.Users.View)).ShouldBeTrue();

            options.PublishableScopes = [];

            (await GrantedAsync(true, IdentityPermissions.Users.View)).ShouldBeFalse();
            (await GrantedAsync(false, IdentityPermissions.Users.View)).ShouldBeTrue();
        }
        finally
        {
            options.PublishableScopes = before;
        }
    }

    [Fact]
    public async Task A_publishable_key_keeps_the_scopes_the_rules_still_allow()
    {
        var options = app.App.Services.GetRequiredService<IOptions<ApiKeyOptions>>().Value;
        var denied = options.PublishableDeniedGroups;
        try
        {
            options.PublishableDeniedGroups = [];

            (await GrantedAsync(true, IdentityPermissions.Users.View)).ShouldBeTrue();

            options.PublishableDeniedGroups = [IdentityPermissions.GroupName];

            (await GrantedAsync(true, IdentityPermissions.Users.View)).ShouldBeFalse();
        }
        finally
        {
            options.PublishableDeniedGroups = denied;
        }
    }
}
