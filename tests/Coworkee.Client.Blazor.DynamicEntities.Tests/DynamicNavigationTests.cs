using Coworkee.Client.Blazor.DynamicEntities.Navigation;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class DynamicNavigationTests : DynamicTestBase
{
    private int _changed;

    private INavigationContributor Menu => Services.GetServices<INavigationContributor>().Single();

    private DynamicNavigationTargets Targets => Services.GetRequiredService<DynamicNavigationTargets>();

    [Fact]
    public async Task Schemas_the_user_may_view_are_entries_and_targets()
    {
        Described.Add(Schemas.Contact());
        Targets.Changed += () => _changed++;

        // the first question starts the load; the menu is told once the schemas are there
        _ = Menu.Items;
        await EventuallyAsync(() => _changed == 1, "the menu was never told");

        var items = Menu.Items.ToList();
        // a schema whose records belong to another has no entry of its own; the entries are in the order of their titles, not of the server's answer
        items.Select(i => (i.Title, i.Href, i.Permission, i.Group)).ShouldBe(
        [
            ("Customers", "/data/Customers", "Dynamic.Customer.View", "Data"), ("Moves", "/data/Moves", "Dynamic.Move.View", "Data"),
        ]);
        items.Select(i => i.Order).ShouldBe([0, 1]);
        items.ShouldAllBe(i => i.Icon == MudBlazor.Icons.Material.Outlined.TableRows);
        (DescriptionCalls, _changed).ShouldBe((1, 1));

        (Targets.Kind, Targets.Label, Targets.Href("Moves")).ShouldBe(("dynamic-set", "Records", "/data/Moves"));
        (await Targets.PickableAsync(Xunit.TestContext.Current.CancellationToken)).Select(t => (t.Id, t.Title)).ShouldBe([("Moves", "Moves"), ("Customers", "Customers"), ("Contacts", "Contacts")]);
        (await Targets.OpenableAsync(["moves", "Nothing"], Xunit.TestContext.Current.CancellationToken)).ShouldBe(["Moves"]);
    }

    [Fact]
    public async Task A_published_schema_appears_in_the_menu_without_reload()
    {
        Described.RemoveAt(0);
        Targets.Changed += () => _changed++;
        _ = Menu.Items;
        await EventuallyAsync(() => _changed == 1, "the menu was never told");
        Menu.Items.Select(i => i.Title).ShouldBe(["Customers"]);

        Described.Add(Schemas.Move() with { Icon = "<path d=\"M0 0\"/>" });
        Realtime.Push(DynamicEntitiesTopics.Schemas);

        await EventuallyAsync(() => _changed == 2, "the menu did not follow the published schema");
        var added = Menu.Items.Single(i => i.Title == "Moves");
        (added.Href, added.Icon).ShouldBe(("/data/Moves", "<path d=\"M0 0\"/>"));

        // archived, or no longer for this user: the entry goes the same way
        Described.RemoveAt(0);
        Realtime.Push(DynamicEntitiesTopics.Schemas);
        await EventuallyAsync(() => _changed == 3, "the menu did not follow the archived schema");
        Menu.Items.Select(i => i.Title).ShouldBe(["Moves"]);
    }
}
