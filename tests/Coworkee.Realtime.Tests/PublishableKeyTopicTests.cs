using System.Security.Claims;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Realtime;

namespace Coworkee.Realtime.Tests;

public sealed class PublishableKeyTopicTests
{
    private sealed class Everything : IRealtimeTopicAuthorizer
    {
        public bool Handles(string topic) => true;

        public Task<bool> AuthorizeAsync(string topic, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private static ClaimsPrincipal Key(ApiKeyKind kind) =>
        new(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString()), new Claim("sid", "s1"), new Claim(ApiKeyDefaults.KindClaim, kind.ToString())], "ApiKey"));

    private static Task<bool> AllowedAsync(ClaimsPrincipal user, string topic) =>
        RealtimeHub.IsAllowedAsync([new Everything()], user, topic, TestContext.Current.CancellationToken);

    // a publishable key sits in public pages: rows yes, its owner's own messages and the tenant's events never
    [Fact]
    public async Task A_publishable_key_follows_rows_only()
    {
        var publishable = Key(ApiKeyKind.Publishable);
        (await AllowedAsync(publishable, RealtimeTopics.Type("Product"))).ShouldBeTrue();
        (await AllowedAsync(publishable, RealtimeTopics.Entity("Product", Guid.NewGuid()))).ShouldBeTrue();
        (await AllowedAsync(publishable, RealtimeTopics.User(Guid.NewGuid()))).ShouldBeFalse();
        (await AllowedAsync(publishable, RealtimeTopics.TenantEvents)).ShouldBeFalse();
        (await AllowedAsync(publishable, RealtimeTopics.GlobalEvents)).ShouldBeFalse();
        (await AllowedAsync(publishable, RealtimeTopics.Session("s1"))).ShouldBeFalse();
        (await AllowedAsync(publishable, "chat:1")).ShouldBeFalse();

        var personal = Key(ApiKeyKind.Personal);
        (await AllowedAsync(personal, RealtimeTopics.TenantEvents)).ShouldBeTrue();
        (await AllowedAsync(personal, RealtimeTopics.Session("s1"))).ShouldBeTrue();
    }
}
