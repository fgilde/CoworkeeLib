using Coworkee.Contracts.DataFilters;
using Coworkee.Domain;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Roles;
using Microsoft.AspNetCore.Identity;

namespace Coworkee.Identity.Tests;

/// <summary>Memberships, roles and the active role decide which group and role filters apply: their changes signal the organisation's data filters.</summary>
public sealed class IdentityRealtimeTopicsTests
{
    private static readonly IRealtimeTopicMapper Topics = new IdentityRealtimeTopics();

    public static TheoryData<object> FilterRelevant() =>
    [
        new IdentityUserRole<Guid> { UserId = Guid.NewGuid(), RoleId = Guid.NewGuid() },
        new UserGroupMember { GroupId = Guid.NewGuid(), UserId = Guid.NewGuid() },
        new UserGroupRole { GroupId = Guid.NewGuid(), RoleId = Guid.NewGuid() },
        new UserGroup { Name = "Hamburg" },
        new IdentityUserClaim<Guid> { ClaimType = ActiveRole.ClaimType, ClaimValue = Guid.NewGuid().ToString() },
    ];

    [Theory]
    [MemberData(nameof(FilterRelevant))]
    public void A_change_that_decides_the_filters_of_a_user_signals_the_organisations_data_filters(object entity) =>
        Topics.SignalsFor(entity).ShouldBe([DataFilterTopics.TenantChanged]);

    [Fact]
    public void Other_rows_signal_no_data_filters()
    {
        Topics.SignalsFor(new IdentityUserClaim<Guid> { ClaimType = "name", ClaimValue = "Bob" }).ShouldBeEmpty();
        Topics.SignalsFor(new PermissionGrant { Name = "X", ProviderKey = Guid.NewGuid() }).ShouldBeEmpty();
        Topics.SignalsFor(new object()).ShouldBeEmpty();
    }
}
