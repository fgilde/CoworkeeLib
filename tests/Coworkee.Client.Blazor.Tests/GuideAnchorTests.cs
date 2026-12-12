using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Components;

namespace Coworkee.Client.Blazor.Tests;

// the places the assistant can show; app bar, tables, settings and tab hosts are checked next to their own tests
public sealed class GuideAnchorTests : ClientTestBase
{
    [Fact]
    public void A_guide_anchor_keeps_the_layout()
    {
        var anchor = Render<GuideAnchor>(p => p.Add(a => a.Key, "action:orders:import").Add(a => a.Label, "Import orders")
            .AddChildContent("<button>Import</button>"));

        var element = anchor.Find("[data-guide='action:orders:import']");
        element.GetAttribute("style").ShouldBe("display:contents");
        element.GetAttribute("data-guide-label").ShouldBe("Import orders");
        element.QuerySelector("button")!.TextContent.ShouldBe("Import");
    }

    [Theory]
    [InlineData("42", "42")]
    [InlineData("a b/c", "a-b-c")]
    public void Row_ids_become_class_parts(string id, string part) => GuideKeys.ClassPart(id).ShouldBe(part);
}
