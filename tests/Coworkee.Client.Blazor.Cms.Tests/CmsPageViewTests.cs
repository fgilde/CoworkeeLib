using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Bunit;
using Coworkee.Client.Blazor.Cms.Pages;
using Coworkee.Client.Blazor.Cms.Widgets;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Security;
using Coworkee.Widgets;
using Coworkee.Widgets.Library;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed class CmsPageViewTests : CmsTestBase
{
    private static CmsPageViewDto Page(string title = "Imprint", string html = "<p>Acme <strong>Ltd</strong></p>", bool withLayout = true) =>
        new(Guid.CreateVersion7(), "imprint", title, html, withLayout, 1);

    private IRenderedComponent<CmsPageView> Open(string slug = "imprint")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/pages/{slug}");
        return Render<CmsPageView>(p => p.Add(c => c.Slug, slug));
    }

    [Fact]
    public void Page_view_shows_title_and_html()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page());

        var view = Open();

        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint"));
        view.Find("[data-testid=cms-content] strong").TextContent.ShouldBe("Ltd");
        _ = Api.Received(1).GetPageAsync("imprint", Arg.Any<CancellationToken>());
        Services.GetRequiredService<LayoutState>().Bare.ShouldBeFalse();
    }

    [Fact]
    public void Page_view_outputs_classes_role_and_aria_of_the_html()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page(html: "<section class=\"hero\" role=\"region\" aria-label=\"Intro\"><p>x</p></section>"));

        var view = Open();

        view.WaitForAssertion(() =>
        {
            var section = view.Find("[data-testid=cms-content] section.hero");
            section.GetAttribute("role").ShouldBe("region");
            section.GetAttribute("aria-label").ShouldBe("Intro");
        });
    }

    [Fact]
    public void A_translated_page_names_its_language_and_the_default_one_none()
    {
        Api.GetPageAsync("impressum", Arg.Any<CancellationToken>()).Returns(Page("Impressum") with { Culture = "de" });
        Api.GetPageAsync("imprint", Arg.Any<CancellationToken>()).Returns(Page());

        var translated = Open("impressum");
        var own = Open("imprint");

        translated.WaitForAssertion(() => translated.Find("[data-testid=cms-page]").GetAttribute("lang").ShouldBe("de"));
        own.WaitForAssertion(() => own.Find("[data-testid=cms-page]").HasAttribute("lang").ShouldBeFalse());
    }

    // opened directly, the layout shows only the page until it loaded: a page without layout starts no app bar or menus (SignedOutShellTests)
    [Fact]
    public void Page_view_tells_the_layout_to_wait_for_its_load() =>
        typeof(CmsPageView).IsDefined(typeof(LayoutAfterLoadAttribute), true).ShouldBeTrue();

    [Fact]
    public void A_full_width_page_drops_the_reading_column()
    {
        Api.GetPageAsync("map", Arg.Any<CancellationToken>()).Returns(Page() with { FullWidth = true });
        Api.GetPageAsync("imprint", Arg.Any<CancellationToken>()).Returns(Page());

        var wide = Open("map");
        var narrow = Open("imprint");

        wide.WaitForAssertion(() => wide.Find("[data-testid=cms-page]").ClassList.ShouldBe(["cw-cms-page", "cw-cms-page--full"]));
        narrow.WaitForAssertion(() => narrow.Find("[data-testid=cms-page]").ClassList.ShouldBe(["cw-cms-page"]));
    }

    [Fact]
    public void Page_view_without_layout_sets_bare()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page(withLayout: false));

        var view = Open();

        view.WaitForAssertion(() => Services.GetRequiredService<LayoutState>().Bare.ShouldBeTrue());
    }

    [Fact]
    public void Missing_page_shows_not_found()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((CmsPageViewDto?)null);

        var view = Open("gone");

        view.WaitForAssertion(() => view.Find("[data-testid=not-found]").TextContent.ShouldBe("Not found."));
        view.FindAll("[data-testid=cms-page]").ShouldBeEmpty();
    }

    [Fact]
    public void A_signed_out_visitor_goes_to_the_sign_in_for_a_page_he_does_not_see()
    {
        Auth.SetNotAuthorized();
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((CmsPageViewDto?)null);

        var view = Open("internal");

        view.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/bff/login?returnUrl=%2Fpages%2Finternal"));
    }

    [Fact]
    public async Task Page_view_reloads_on_realtime_change()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page(), Page("Imprint 2"), null);
        var view = Open();
        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint"));
        await SubscribedAsync(CmsTopics.Changed);
        await SubscribedAsync(Contracts.Realtime.RealtimeTopics.TenantPermissions);

        await view.InvokeAsync(() => Signal(CmsTopics.Changed));
        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint 2"));

        // access narrowed or the page deleted: the open page goes
        await view.InvokeAsync(() => Signal(Contracts.Realtime.RealtimeTopics.TenantPermissions));
        view.WaitForAssertion(() => view.FindAll("[data-testid=not-found]").ShouldNotBeEmpty());
    }

    [Fact]
    public async Task A_page_left_before_it_loaded_neither_strips_the_layout_nor_redirects()
    {
        Auth.SetNotAuthorized();
        var answer = new TaskCompletionSource<CmsPageViewDto?>();
        CancellationToken token = default;
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            token = call.Arg<CancellationToken>();
            return answer.Task;
        });
        var nav = Services.GetRequiredService<NavigationManager>();
        Open("landing");

        // the user moves on before the answer arrives
        nav.NavigateTo("/cw/admin/users");
        await DisposeComponentsAsync();
        answer.SetResult(Page(withLayout: false));
        await Settled();

        Services.GetRequiredService<LayoutState>().Bare.ShouldBeFalse();
        nav.Uri.ShouldEndWith("/cw/admin/users");
        token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_page_left_before_it_loaded_does_not_send_to_the_sign_in()
    {
        Auth.SetNotAuthorized();
        var answer = new TaskCompletionSource<CmsPageViewDto?>();
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
        var nav = Services.GetRequiredService<NavigationManager>();
        Open("gone");

        nav.NavigateTo("/elsewhere");
        await DisposeComponentsAsync();
        answer.SetResult(null);
        await Settled();

        nav.Uri.ShouldEndWith("/elsewhere");
    }

    // the answer's continuation and the sign-in check run on the renderer's dispatcher
    private async Task Settled()
    {
        await Task.Delay(200, Xunit.TestContext.Current.CancellationToken);
        await Renderer.Dispatcher.InvokeAsync(() => { });
    }

    // the page's web components as the app registers them (AddCoworkeeCmsWidgets after AddCoworkeeCms)
    private void WithWidgets() =>
        Services.AddCoworkeeCmsWidgets(new Uri("http://localhost/"), w => w.Add<TestWidget>("cw-test").UseJson(new DefaultJsonTypeInfoResolver()));

    private IRenderedComponent<CmsPageView> OpenHtml(string html)
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page(html: html));
        var view = Open();
        view.WaitForElement("[data-testid=cms-content]");
        return view;
    }

    [Fact]
    public void A_registered_widget_renders_as_its_component_with_its_parameters()
    {
        WithWidgets();

        var view = OpenHtml("<p>a</p><cw-test page-size=\"3\" dense=\"\"></cw-test><p>b</p>");

        view.WaitForAssertion(() => view.FindComponent<TestWidget>().Instance.PageSize.ShouldBe(3));
        view.FindComponent<TestWidget>().Instance.Dense.ShouldBeTrue();
        var content = view.Find("[data-testid=cms-content]");
        content.Children.Select(c => c.TagName.ToLowerInvariant()).ShouldBe(["p", "span", "p"]);
        content.Children[0].TextContent.ShouldBe("a");
        content.Children[1].GetAttribute("data-testid").ShouldBe("test-widget");
        content.Children[2].TextContent.ShouldBe("b");
        view.FindAll("iframe").ShouldBeEmpty();
        // the bus is loaded once, before the first widget
        JSInterop.Invocations["import"].ShouldHaveSingleItem().Arguments[0].ShouldBe("./_content/Coworkee.Widgets/cw-bus.js");
    }

    [Fact]
    public async Task Signed_out_visitors_see_widgets_and_login_goes_to_the_app_sign_in()
    {
        WithWidgets();
        Auth.SetNotAuthorized();

        var view = OpenHtml("<cw-test></cw-test>");

        view.WaitForAssertion(() => view.FindComponent<TestWidget>().Instance.IsAnonymous.ShouldBeTrue());
        (await view.InvokeAsync(() => view.FindComponent<TestWidget>().Instance.LoginAsync())).ShouldBeFalse();
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/bff/login?returnUrl=%2Fpages%2Fimprint");
    }

    [Fact]
    public void Signed_in_users_see_widgets_as_themselves()
    {
        WithWidgets();

        var view = OpenHtml("<cw-test></cw-test>");

        view.WaitForAssertion(() => view.FindComponent<TestWidget>().Instance.IsAnonymous.ShouldBeFalse());
    }

    [Fact]
    public void Without_widgets_registered_the_page_renders_as_before()
    {
        var view = OpenHtml("<p>a</p><cw-test page-size=\"3\"></cw-test>");

        view.Find("[data-testid=cms-content] p").TextContent.ShouldBe("a");
        view.FindComponents<TestWidget>().ShouldBeEmpty();
        // the element stays plain markup, nothing is imported
        view.Find("[data-testid=cms-content] cw-test").ShouldNotBeNull();
        JSInterop.Invocations["import"].ShouldBeEmpty();
    }

    [Fact]
    public void A_bad_json_attribute_breaks_only_its_widget()
    {
        WithWidgets();
        Auth.SetPolicies(PermissionPolicy.For(CmsPermissions.Manage));

        var view = OpenHtml("<cw-test columns=\"{bad\" page-size=\"4\"></cw-test><p>b</p>");

        view.WaitForAssertion(() => view.FindComponent<TestWidget>().Instance.PageSize.ShouldBe(4));
        view.FindComponent<TestWidget>().Instance.Columns.ShouldBeNull();
        view.Find("[data-testid=cms-widget-error]").TextContent.ShouldBe("The attribute columns of <cw-test> could not be read and is left out.");
        view.Find("[data-testid=cms-content] p").TextContent.ShouldBe("b");
    }

    [Fact]
    public void Visitors_see_no_error_line_for_a_bad_attribute()
    {
        WithWidgets();

        var view = OpenHtml("<cw-test columns=\"{bad\"></cw-test><p>b</p>");

        view.WaitForAssertion(() => view.FindComponents<TestWidget>().ShouldHaveSingleItem());
        view.FindAll("[data-testid=cms-widget-error]").ShouldBeEmpty();
    }

    [Fact]
    public async Task Signed_in_widgets_reload_through_the_app_realtime()
    {
        WithWidgets();
        var view = OpenHtml("<cw-test></cw-test>");
        var widget = view.WaitForComponent<TestWidget>().Instance;

        (await view.InvokeAsync(widget.FollowProductsAsync)).ShouldNotBeNull();
        await SubscribedAsync("type:Product");
        await view.InvokeAsync(() => Signal("type:Product"));

        view.WaitForAssertion(() => widget.Reloads.ShouldBe(1));
    }

    [Fact]
    public async Task Signed_out_widgets_get_no_realtime()
    {
        WithWidgets();
        Auth.SetNotAuthorized();
        var view = OpenHtml("<cw-test></cw-test>");
        var widget = view.WaitForComponent<TestWidget>().Instance;

        (await view.InvokeAsync(widget.FollowProductsAsync)).ShouldBeNull();
    }

    [Fact]
    public async Task Widgets_of_a_page_talk_through_the_bus()
    {
        WithWidgets();
        var view = OpenHtml("<cw-test group=\"g\"></cw-test><cw-test group=\"g\"></cw-test><cw-test group=\"other\"></cw-test>");
        view.WaitForAssertion(() => view.FindComponents<TestWidget>().Count.ShouldBe(3));
        var widgets = view.FindComponents<TestWidget>().Select(c => c.Instance).ToList();
        view.WaitForAssertion(() => JSInterop.Invocations["cw._on"].Count.ShouldBe(3));

        await view.InvokeAsync(() => widgets[0].PickAsync(7));
        // cw-bus.js: what one widget emits reaches the widgets of its group that listen
        var emitted = JSInterop.Invocations["cw._emit"].ShouldHaveSingleItem();
        var (name, group, detail) = ((string)emitted.Arguments[1]!, (string?)emitted.Arguments[2], (JsonElement)emitted.Arguments[3]!);
        foreach (var on in JSInterop.Invocations["cw._on"].Where(i => (string?)i.Arguments[1] == name && (string?)i.Arguments[2] == group))
        {
            await ((DotNetObjectReference<CoworkeeWidget>)on.Arguments[0]!).Value.OnBusEvent(name, detail);
        }

        view.WaitForAssertion(() => widgets[1].Picked.ShouldBe(7));
        widgets[2].Picked.ShouldBeNull();
    }

    [Fact]
    public async Task A_widget_inside_the_app_gets_its_captcha_from_the_bus_in_the_app_s_language()
    {
        WithWidgets();
        var challenge = new WidgetCaptchaDto(CaptchaProviderType.ProofOfWork, "", "widget", "", new ProofOfWorkChallenge("SHA-256", "ab", 10, "s", "sig"));
        string? csrf = null;
        Services.AddHttpClient(CmsWidgetExtensions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Answer(request =>
        {
            csrf = request.Headers.TryGetValues("X-CSRF", out var values) ? values.Single() : null;
            return request.RequestUri!.AbsolutePath == "/api/v1/widgets/captcha"
                ? JsonSerializer.Serialize(challenge, CoworkeeWidgetsJson.Default.WidgetCaptchaDto)
                : null;
        }));
        JSInterop.Setup<string?>("cw._captcha", _ => true).SetResult("solved");
        var view = OpenHtml("<cw-test></cw-test>");
        var widget = view.WaitForComponent<TestWidget>().Instance;

        (await view.InvokeAsync(widget.CaptchaAsync)).ShouldBe("solved");

        var call = JSInterop.Invocations["cw._captcha"].ShouldHaveSingleItem();
        ((JsonElement)call.Arguments[0]!).GetProperty("type").GetString().ShouldBe("ProofOfWork");
        call.Arguments.Skip(1).ShouldBe(["Cancel", "Security check", "Verifying…", "Verified", "en"]);
        csrf.ShouldBe("1");
        // every function the widget called is one cw-bus.js has: inside the app there is no loader (cw.js) to answer the others
        JSInterop.Invocations.Select(i => i.Identifier).Where(i => i.StartsWith("cw.", StringComparison.Ordinal)).Distinct()
            .Select(i => i["cw.".Length..]).Except(BusFunctions()).ShouldBeEmpty();
    }

    // the functions of window.cw in cw-bus.js (the four-space indented members of its object)
    private static IEnumerable<string> BusFunctions()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx"))) root = root.Parent!;
        var bus = File.ReadAllText(Path.Combine(root.FullName, "src", "Coworkee.Widgets", "wwwroot", "cw-bus.js"));
        return System.Text.RegularExpressions.Regex.Matches(bus, @"^ {4}(\w+)(\(|:)", System.Text.RegularExpressions.RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
    }

    private sealed class Answer(Func<HttpRequestMessage, string?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request) is { } json
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }

    [Fact]
    public void Widgets_render_in_place_inside_their_parent_elements()
    {
        WithWidgets();

        var view = OpenHtml("<div class=\"cols\" data-x=\"a &amp; b\"><cw-test page-size=\"1\"></cw-test><cw-test page-size=\"2\"></cw-test></div><p>Before <cw-test page-size=\"3\"></cw-test> <b>after</b></p><p>plain</p>");

        view.WaitForAssertion(() => view.FindComponents<TestWidget>().Count.ShouldBe(3));
        var content = view.Find("[data-testid=cms-content]");
        content.Children.Select(c => c.TagName.ToLowerInvariant()).ShouldBe(["div", "p", "p"]);
        var columns = content.Children[0];
        (columns.ClassName, columns.GetAttribute("data-x")).ShouldBe(("cols", "a & b"));
        columns.Children.Select(c => c.TextContent).ShouldBe(["1|False|", "2|False|"]);
        columns.Children.ShouldAllBe(c => c.GetAttribute("data-testid") == "test-widget");
        var paragraph = content.Children[1];
        paragraph.Children.Select(c => c.TagName.ToLowerInvariant()).ShouldBe(["span", "b"]);
        paragraph.TextContent.ShouldBe("Before 3|False| after");
        content.Children[2].TextContent.ShouldBe("plain");
        // no element of the source is left over as a tag of its own
        content.QuerySelectorAll("cw-test").ShouldBeEmpty();
        view.Markup.ShouldNotContain("</cw-test>");
    }

    [Fact]
    public async Task The_language_switch_on_a_page_switches_the_apps_language_and_saves_the_users_setting()
    {
        var api = Substitute.For<Coworkee.Client.Blazor.Api.ICoworkeeApi>();
        Services.AddSingleton(api);
        Services.AddCoworkeeCmsWidgets(new Uri("http://localhost/"), w => w.AddLibraryWidgets());
        Services.GetRequiredService<Localization.ILocalizationApi>().GetLanguagesAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([new Contracts.Localization.LanguageDto(null, "en", "English", true, true), new Contracts.Localization.LanguageDto(null, "de", "Deutsch", true, false)]);
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();
        await l.InitializeAsync(null);
        var popovers = Render<MudBlazor.MudPopoverProvider>();
        var view = OpenHtml("<p>Choose:</p><cw-language-switch languages=\"de,en\"></cw-language-switch>");
        view.WaitForElement(".cw-language-switch button");

        await view.Find(".cw-language-switch button").ClickAsync(new());
        popovers.WaitForElement("[data-culture=de]");
        await popovers.Find("[data-culture=de]").ClickAsync(new());

        l.Culture.ShouldBe("de");
        JSInterop.Invocations["localStorage.setItem"].ShouldContain(i => (string)i.Arguments[0]! == "coworkee.culture.chosen" && (string)i.Arguments[1]! == "de");
        await api.Received(1).SetSettingsAsync(Contracts.Settings.SettingScope.User,
            Arg.Is<IReadOnlyDictionary<string, string?>>(d => d[Contracts.Localization.LocalizationSettings.Culture] == "de"), Arg.Any<CancellationToken>());
        ((string)JSInterop.Invocations["cw._emit"].ShouldHaveSingleItem().Arguments[1]!).ShouldBe("culture-changed");
    }

    [Fact]
    public void In_the_app_widgets_tell_users_apart_by_id_not_by_name()
    {
        WithWidgets();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        Auth.SetAuthorized("Ada").SetClaims(new System.Security.Claims.Claim("sub", first.ToString()));
        var session = Services.GetRequiredService<IWidgetSession>();
        session.UserId.ShouldBe(first.ToString());
        var changes = 0;
        session.Changed += () => changes++;

        // another user with the same display name signs in
        Auth.SetAuthorized("Ada").SetClaims(new System.Security.Claims.Claim("sub", second.ToString()));

        session.UserName.ShouldBe("Ada");
        session.UserId.ShouldBe(second.ToString());
        changes.ShouldBeGreaterThan(0);
        Auth.SetNotAuthorized();
        session.UserId.ShouldBeNull();
    }
}
