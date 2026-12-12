using System.Net.Http.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Tests;

// list_facets: the facets of a set as its list counts them for the user, for the assistant's set_table_state
public sealed class ListFacetsTests(ODataApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await app.InDbAsync(_setup.TenantId, async db =>
        {
            db.AddRange(
                new Gadget { Name = "Drill", Category = "Tools", Price = 99, TenantId = _setup.TenantId },
                new Gadget { Name = "Hammer", Category = "Tools", Price = 19, TenantId = _setup.TenantId },
                new Gadget { Name = "Lamp", Category = "Light", Price = 30, TenantId = _setup.TenantId },
                new Gadget { Name = "Vault", Category = "Secret", Price = 1000, TenantId = _setup.TenantId });
            return await db.SaveChangesAsync();
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Result<IReadOnlyList<FacetSummary>>> SendAsync(ListFacetsQuery query, Guid? user = null)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user ?? _setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(query, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task List_facets_answers_groups_with_labels_and_counts()
    {
        var facets = (await SendAsync(new ListFacetsQuery("gadgets"))).Value;

        var category = facets.Single(f => f.Label == "Category");
        // most rows first
        category.Options.Select(o => (o.Label, o.Count)).ShouldBe([("Tools", 2), ("Light", 1)]);
    }

    [Fact]
    public async Task List_facets_respects_the_filter_and_row_filters()
    {
        var facets = (await SendAsync(new ListFacetsQuery("Gadgets", "Price gt 20"))).Value;

        // the row filter hides Secret; the filter leaves the hammer out
        facets.Single(f => f.Label == "Category").Options.Select(o => (o.Label, o.Count)).ShouldBe([("Tools", 1), ("Light", 1)], ignoreOrder: true);
        (await SendAsync(new ListFacetsQuery("Gadgets", "Nope eq 1"))).Error!.Kind.ShouldBe(ErrorKind.Validation);
        (await SendAsync(new ListFacetsQuery("Unknown"))).Error!.Kind.ShouldBe(ErrorKind.NotFound);
    }

    [Fact]
    public async Task List_facets_of_a_set_the_user_may_not_read_is_forbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var created = await app.As(_setup.AdminUserId, _setup.TenantId).PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest($"facets-{Guid.NewGuid():N}@acme.test", "Passw0rd!x", null, null), ct);
        var reader = (await created.Content.ReadFromJsonAsync<UserDto>(ct))!.Id;

        var refused = (await SendAsync(new ListFacetsQuery("Gadgets"), reader)).Error!;

        (refused.Kind, refused.Code).ShouldBe((ErrorKind.Forbidden, "data.forbidden"));
    }
}
