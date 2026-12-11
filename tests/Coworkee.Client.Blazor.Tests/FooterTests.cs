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
        Services.AddSingleton<IFooterContributor>(new Links(new FooterLink("Status", "https://status.example.com", 1, Contracts.Settings.NavOpenMode.Standalone)));

        var layout = RenderLayout();

        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Status", "Imprint", "Privacy"]));
        var status = layout.Find("[data-testid='app-footer'] a[href='https://status.example.com']");
        status.GetAttribute("target").ShouldBe("_blank");
        status.GetAttribute("rel").ShouldBe("noopener noreferrer");
        layout.Find("[data-testid='app-footer'] a[href='/pages/imprint']").HasAttribute("target").ShouldBeFalse();
    }

    // the rules of the navigation: another site in a new tab unless chosen otherwise (in the layout: on the frame page), a page of the app in place or
    // without its layout in a new tab
    [Fact]
    public void Footer_links_open_by_their_open_mode()
    {
#pragma warning disable CS0618 // the legacy flag still reads as a new tab
        var legacy = new FooterLink("Legacy", "/pages/legacy") { NewTab = true };
#pragma warning restore CS0618
        legacy.OpenMode.ShouldBe(Contracts.Settings.NavOpenMode.Standalone);
        Services.AddSingleton<IFooterContributor>(new Links(
            new FooterLink("Site", "https://example.com", 1),
            new FooterLink("Here", "https://here.example.com", 2, Contracts.Settings.NavOpenMode.InLayout),
            new FooterLink("Terms", "/pages/terms", 3, Contracts.Settings.NavOpenMode.Standalone),
            legacy with { Order = 4 }));

        var layout = RenderLayout();

        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Site", "Here", "Terms", "Legacy"]));
        var links = layout.FindAll("[data-testid='app-footer'] a");
        links.Select(a => (a.GetAttribute("href"), a.GetAttribute("target"))).ShouldBe(
        [
            ("https://example.com", "_blank"),
            (NavigationItems.FrameHref(FooterLink.FrameKey("https://here.example.com")), null),
            ("/pages/terms?embed=1", "_blank"),
            ("/pages/legacy?embed=1", "_blank"),
        ]);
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

    [Fact]
    public async Task Of_overlapping_reloads_the_newest_wins()
    {
        var contributor = new Slow();
        Services.AddSingleton<IFooterContributor>(contributor);
        var footer = Render<CoworkeeFooter>();
        contributor.Answer(0, new FooterLink("Imprint", "/pages/imprint"));
        footer.WaitForAssertion(() => footer.Find("[data-testid='app-footer'] a").TextContent.ShouldBe("Imprint"));

        // two changes close together; the older answer lands last
        contributor.Change();
        contributor.Change();
        footer.WaitForAssertion(() => contributor.Calls.ShouldBe(3));
        contributor.Answer(2, new FooterLink("Legal notice", "/pages/imprint"));
        footer.WaitForAssertion(() => footer.Find("[data-testid='app-footer'] a").TextContent.ShouldBe("Legal notice"));
        contributor.Answer(1, new FooterLink("Imprint", "/pages/imprint"));
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);

        footer.Find("[data-testid='app-footer'] a").TextContent.ShouldBe("Legal notice");
    }

    [Fact]
    public void A_contributor_that_answers_null_is_left_out()
    {
        var empty = Substitute.For<IFooterContributor>();
        empty.LinksAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlyList<FooterLink>)null!);
        Services.AddSingleton(empty);
        Services.AddSingleton<IFooterContributor>(new Links(new FooterLink("Imprint", "/pages/imprint")));

        var layout = RenderLayout();

        layout.WaitForAssertion(() => Titles(layout).ShouldBe(["Imprint"]));
    }

    [Fact]
    public void The_footer_sits_at_the_bottom_of_short_pages()
    {
        Services.AddSingleton<IFooterContributor>(new Links(new FooterLink("Imprint", "/pages/imprint")));

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.FindAll("[data-testid='app-footer']").ShouldNotBeEmpty());
        // the main content is a flex column at least as high as the window; the page grows, the footer follows it
        var main = layout.Find(".mud-main-content");
        main.ClassList.ShouldContain("cw-main");
        main.QuerySelector(".cw-page").ShouldNotBeNull();
        main.Children.Last().GetAttribute("data-testid").ShouldBe("app-footer");
        layout.Markup.ShouldContain(".cw-main { display: flex; flex-direction: column; min-height: calc(100dvh - env(safe-area-inset-top, 0px)); }");
        layout.Markup.ShouldContain(".cw-main > .cw-page { flex: 1 0 auto; }");
    }

    private sealed class Slow : IFooterContributor
    {
        private readonly List<TaskCompletionSource<IReadOnlyList<FooterLink>>> _answers = [];

        public event Action? Changed;

        public int Calls { get { lock (_answers) { return _answers.Count; } } }

        public Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default)
        {
            var answer = new TaskCompletionSource<IReadOnlyList<FooterLink>>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_answers)
            {
                _answers.Add(answer);
            }

            return answer.Task;
        }

        public void Answer(int call, params FooterLink[] links)
        {
            lock (_answers)
            {
                _answers[call].SetResult(links);
            }
        }

        public void Change() => Changed?.Invoke();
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
