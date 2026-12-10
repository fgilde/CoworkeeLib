using Coworkee.Application.Authorization;
using Coworkee.Contracts.Files;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.ApiKeys;

namespace Coworkee.Identity.Tests;

public sealed class PublishableKeyRulesTests
{
    private static readonly PermissionDefinition Registrations = new(FilePermissions.ViewRegistrations, FilePermissions.GroupName, "View registration documents of all users", [FilePermissions.View]);

    // a publishable key sits in public pages: the registration documents of all users never go there
    [Fact]
    public void Registration_documents_of_all_users_are_no_publishable_scope()
    {
        PublishableKeyRules.Allows(Registrations, new ApiKeyOptions()).ShouldBeFalse();
        PublishableKeyRules.Allows(Registrations with { Name = FilePermissions.View, Implies = [] }, new ApiKeyOptions()).ShouldBeFalse();
        PublishableKeyRules.Allows(new PermissionDefinition(IdentityPermissions.Users.View, IdentityPermissions.GroupName, "View users", []), new ApiKeyOptions()).ShouldBeFalse();
        // the app's own view permissions stay
        PublishableKeyRules.Allows(new PermissionDefinition("Catalog.Products.View", "Catalog", "View products", []), new ApiKeyOptions()).ShouldBeTrue();
    }

    [Fact]
    public void An_app_opts_a_library_permission_back_in_by_name()
    {
        var options = new ApiKeyOptions { PublishableScopes = [FilePermissions.View] };

        PublishableKeyRules.Allows(Registrations with { Name = FilePermissions.View, Implies = [] }, options).ShouldBeTrue();
        PublishableKeyRules.Allows(Registrations, options).ShouldBeFalse();
    }
}
