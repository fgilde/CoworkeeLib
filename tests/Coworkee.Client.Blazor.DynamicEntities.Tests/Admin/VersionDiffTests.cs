using Bunit;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

public sealed class VersionDiffTests : AdminTestBase
{
    [Fact]
    public void Added_removed_and_changed_properties_are_marked()
    {
        var before = Definition();
        var after = before with
        {
            Properties =
            [
                // renamed and required: one change of one property
                before.Properties[0] with { Name = "Code", Required = RequiredMode.Warn },
                before.Properties[1],
                before.Properties[2],
                Schemas.Property(9, "Weight", DynamicPropertyType.Number) with { Group = "General", Order = 2 },
            ],
        };

        var view = Render<VersionDiffView>(p => p.Add(v => v.From, before).Add(v => v.To, after));

        view.FindAll("[data-diff]").Select(d => (d.GetAttribute("data-diff"), d.GetAttribute("data-name"))).ShouldBe(
            [("Changed", "Code"), ("Added", "Weight"), ("Removed", "Due")], ignoreOrder: true);
        var changed = view.Find("[data-name='Code']");
        changed.QuerySelectorAll("[data-member]").Select(m => m.GetAttribute("data-member")).ShouldBe(["name", "required"]);
        changed.TextContent.ShouldContain("Number → Code");
        changed.TextContent.ShouldContain("Block → Warn");
        view.Find("[data-name='Weight']").TextContent.ShouldContain("Added");

        // the first version has everything as added; the same definition nothing
        Render<VersionDiffView>(p => p.Add(v => v.To, before)).FindAll("[data-diff='Added']").Count.ShouldBe(4);
        Render<VersionDiffView>(p => p.Add(v => v.From, before).Add(v => v.To, before)).Find("[data-testid='schema-diff-empty']");
    }

    [Fact]
    public void The_versions_show_newest_first_with_the_current_one_marked()
    {
        var versions = new[]
        {
            new DynamicSchemaVersionDto(1, Definition(), DateTimeOffset.UtcNow.AddDays(-2), null, "first"),
            new DynamicSchemaVersionDto(2, Definition(Schemas.Property(9, "Weight", DynamicPropertyType.Number)), DateTimeOffset.UtcNow, null, "weight added"),
        };

        var list = Render<VersionList>(p => p.Add(l => l.Versions, versions).Add(l => l.Current, 2));

        list.FindAll("[data-version]").Select(v => v.GetAttribute("data-version")).ShouldBe(["2", "1"]);
        list.Find("[data-version='2']").TextContent.ShouldContain("Current version");
        list.Find("[data-version='2']").TextContent.ShouldContain("weight added");
        list.Find("[data-version='1']").TextContent.ShouldNotContain("Current version");
        Render<VersionList>(p => p.Add(l => l.Versions, [])).Find("[data-testid='schema-versions-empty']");
    }
}
