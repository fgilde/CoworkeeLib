using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The footer of <see cref="CoworkeeLayout"/>: links of every <see cref="IFooterContributor"/> below the page.</summary>
public sealed class FooterTests : ClientTestBase
{
    public FooterTests()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        AddAuthorization().SetAuthorized("Ada");
    }

    private IRenderedComponent<CoworkeeLayout> RenderLayout() =>
        Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));

    private static string[] Titles(IRenderedComponent<CoworkeeLayout> layout) =>
        layout.FindAll("[data-testid='app-footer'] a").Select(a => a.TextContent.Trim()).ToArray();

    [Fact]
    public void Footer_shows_links_of_all_contributors_in_order()
    {
        Services.AddSingleton<IFooterContributor>(new Links(new FooterLink("Privacy", "/pages/privacy", 2), new FooterLink("Imprint", "/pages/imprint", 2)));
        Services.AddSingleton<IFooterContributor>(new Links(new FooterLink("Status", "https://status.example.com", 1, NewTab: true)));

        var layout = RenderLayout();

        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Status", "Imprint", "Privacy"]));
        var status = layout.Find("[data-testid='app-footer'] a[href='https://status.example.com']");
        status.GetAttribute("target").ShouldBe("_blank");
        status.GetAttribute("rel").ShouldBe("noopener noreferrer");
        layout.Find("[data-testid='app-footer'] a[href='/pages/imprint']").HasAttribute("target").ShouldBeFalse();
    }

    [Fact]
    public void Footer_is_absent_without_links()
    {
        Services.AddSingleton<IFooterContributor>(new Links());

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Markup.ShouldContain("body"));
        layout.FindAll("[data-testid='app-footer']").ShouldBeEmpty();
    }

    [Fact]
    public void Footer_updates_when_a_contributor_changes()
    {
        var links = new Links(new FooterLink("Imprint", "/pages/imprint"));
        Services.AddSingleton<IFooterContributor>(links);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Imprint"]));

        links.Set(new FooterLink("Imprint", "/pages/imprint"), new FooterLink("Terms", "/pages/terms"));
        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Imprint", "Terms"]));

        links.Set();
        layout.WaitForAssertion(() => layout.FindAll("[data-testid='app-footer']").ShouldBeEmpty());
    }

    [Fact]
    public void A_failing_contributor_does_not_break_the_footer()
    {
        var failing = Substitute.For<IFooterContributor>();
        failing.LinksAsync(Arg.Any<CancellationToken>()).Returns<Task<IReadOnlyList<FooterLink>>>(_ => throw new HttpRequestException("down"));
        Services.AddSingleton(failing);
        Services.AddSingleton<IFooterContributor>(new Links(new FooterLink("Imprint", "/pages/imprint")));

        var layout = RenderLayout();

        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Imprint"]));
    }

    [Fact]
    public void The_footer_lets_go_of_its_contributors_when_it_goes()
    {
        var links = new Links(new FooterLink("Imprint", "/pages/imprint"));
        Services.AddSingleton<IFooterContributor>(links);
        var footer = Render<CoworkeeFooter>();
        footer.WaitForAssertion(() => footer.Find("[data-testid='app-footer'] a").TextContent.ShouldBe("Imprint"));

        footer.Instance.Dispose();

        links.Subscribed.ShouldBeFalse();
    }

    internal sealed class Links(params FooterLink[] links) : IFooterContributor
    {
        private FooterLink[] _links = links;

        public event Action? Changed;

        public bool Subscribed => Changed is not null;

        public Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FooterLink>>(_links);

        public void Set(params FooterLink[] links)
        {
            _links = links;
            Changed?.Invoke();
        }
    }
}
