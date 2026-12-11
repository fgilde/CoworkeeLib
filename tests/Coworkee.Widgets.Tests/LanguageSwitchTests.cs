using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Bunit;
using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Widgets;
using Coworkee.Widgets.Library;
using Coworkee.Widgets.Testing;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Widgets.Tests;

/// <summary><c>cw-language-switch</c> and the loader's languages: the languages switched on, narrowed by the attribute, a switch for every widget.</summary>
public sealed class LanguageSwitchTests
{
    private static readonly Action<WidgetRegistry> Widgets = w => w.AddLibraryWidgets();

    private static readonly LanguageDto[] Three =
        [new(null, "en", "English", true, true), new(null, "de", "Deutsch", true, false), new(null, "fr", "Français", true, false)];

    private static async Task<IRenderedComponent<MudPopoverProvider>> OpenAsync(WidgetTestContext ctx, IRenderedComponent<CwLanguageSwitch> cut)
    {
        var popovers = ctx.Render<MudPopoverProvider>();
        await cut.Find(".cw-language-switch button").ClickAsync(new());
        popovers.WaitForAssertion(() => popovers.FindAll("[data-culture]").ShouldNotBeEmpty());
        return popovers;
    }

    private static string[] Offered(IRenderedComponent<MudPopoverProvider> popovers) => [.. popovers.FindAll("[data-culture]").Select(i => i.GetAttribute("data-culture")!)];

    [Fact]
    public async Task By_default_it_offers_every_language_switched_on_in_its_own_name()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Languages = Three, Culture = "de" };
        var cut = ctx.Render<CwLanguageSwitch>();

        // the button names the current language
        cut.Find(".cw-language-switch button").TextContent.ShouldContain("Deutsch");
        var popovers = await OpenAsync(ctx, cut);

        Offered(popovers).ShouldBe(["en", "de", "fr"]);
        popovers.FindAll("[data-culture]").Select(i => i.TextContent.Trim()).ShouldBe(["English", "Deutsch", "Français"]);
        popovers.Find("[data-culture=de] [data-testid=language-current]").ShouldNotBeNull();
        popovers.Find("[data-culture=fr]").GetAttribute("lang").ShouldBe("fr");
    }

    [Theory]
    [InlineData("fr,de", new[] { "fr", "de" })]
    [InlineData("de; en ;xx", new[] { "de", "en" })]
    // another form of a language switched on finds it; a language switched off stays away
    [InlineData("de-AT,es,de", new[] { "de" })]
    public void The_attribute_narrows_and_orders_the_languages(string languages, string[] offered) =>
        CwLanguageSwitch.Narrow(Three, languages).Select(l => l.Culture).ShouldBe(offered);

    [Fact]
    public async Task The_attribute_narrows_the_menu()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Languages = Three };
        var cut = ctx.Render<CwLanguageSwitch>(p => p.Add(w => w.Languages, "fr,en"));

        Offered(await OpenAsync(ctx, cut)).ShouldBe(["fr", "en"]);
    }

    [Fact]
    public async Task With_one_language_to_choose_from_it_renders_nothing()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Languages = Three };

        ctx.Render<CwLanguageSwitch>(p => p.Add(w => w.Languages, "de")).FindAll("button").ShouldBeEmpty();
        ctx.Languages = [Three[0]];
        ctx.Render<CwLanguageSwitch>().FindAll("button").ShouldBeEmpty();
    }

    [Fact]
    public async Task Choosing_a_language_emits_culture_changed_and_switches_every_widget()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Languages = Three };
        var cut = ctx.Render<CwLanguageSwitch>(p => p.Add(w => w.Group, "g"));
        var other = ctx.Render<CwLanguageSwitch>();
        var popovers = await OpenAsync(ctx, cut);

        await popovers.Find("[data-culture=fr]").ClickAsync(new());

        ctx.CultureSwitches.ShouldBe(["fr"]);
        var emitted = ctx.Emitted.ShouldHaveSingleItem();
        (emitted.Name, emitted.Group, emitted.Detail.GetProperty("culture").GetString()).ShouldBe(("culture-changed", "g", "fr"));
        // every widget renders again in the new language
        other.WaitForAssertion(() => other.Find(".cw-language-switch button").TextContent.ShouldContain("Français"));
    }

    [Fact]
    public async Task Choosing_the_current_language_changes_nothing()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Languages = Three, Culture = "fr" };
        var cut = ctx.Render<CwLanguageSwitch>();
        var popovers = await OpenAsync(ctx, cut);

        await popovers.Find("[data-culture=fr]").ClickAsync(new());

        ctx.CultureSwitches.ShouldBeEmpty();
        ctx.JSInterop.Invocations["cw._emit"].ShouldBeEmpty();
    }

    [Fact]
    public void The_manifest_describes_the_switch_and_its_event()
    {
        var registry = new WidgetRegistry();
        Widgets(registry);

        var widget = WidgetManifestBuilder.Build(registry).Widgets.Single(w => w.Tag == "cw-language-switch");

        widget.Auth.ShouldContain("Anonymous");
        widget.Parameters.Single(p => p.Attribute == "languages").Format.ShouldBe(WidgetFormats.Languages);
        widget.Events.Select(e => e.Name).ShouldBe(["culture-changed"]);
    }

    [Fact]
    public async Task The_loader_switch_goes_through_cw_set_culture_and_the_loader_answer_loads_the_texts()
    {
        var js = Substitute.For<IJSInProcessRuntime>();
        var texts = new WidgetLocalizer();
        var handler = new BootHandler();
        using var languages = new LoaderWidgetLanguages(js, new WidgetConfig("http://localhost/", null, "en", "light"), texts, new Factory(handler));
        // registered with its culture, then again with the cultures the boot brought: the loader checks the visitor's stored choice against them
        js.Received(1).InvokeVoid("cw._languages", Arg.Is<object?[]?>(a => (string)a![1]! == "en" && a[2] == null));
        var changed = 0;
        languages.Changed += () => changed++;
        var culture = CultureInfo.CurrentCulture;
        try
        {
            languages.Load(Three);
            js.Received(1).InvokeVoid("cw._languages", Arg.Is<object?[]?>(a => a![2] != null));
            await languages.UseAsync("de");
            await js.Received(1).InvokeAsync<IJSVoidResult>("cw.setCulture", Arg.Is<object?[]?>(a => (string)a![0]! == "de"));

            // the loader kept the choice and calls back
            await languages.OnCultureChanged("de");

            (languages.Culture, languages.Languages.Count, changed).ShouldBe(("de", 3, 2));
            handler.Requests.ShouldBe(["/api/v1/widgets/boot?culture=de&theme=light"]);
            texts["Language"].Value.ShouldBe("Sprache");
            CultureInfo.CurrentUICulture.Name.ShouldBe("de");
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = null;
        }
    }

    [Fact]
    public async Task Of_two_quick_switches_the_later_one_wins_whichever_answer_comes_last()
    {
        var js = Substitute.For<IJSInProcessRuntime>();
        var texts = new WidgetLocalizer();
        var handler = new SlowHandler();
        using var languages = new LoaderWidgetLanguages(js, new WidgetConfig("http://localhost/", null, "en", "light"), texts, new Factory(handler));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            var german = languages.OnCultureChanged("de");
            var french = languages.OnCultureChanged("fr");
            handler.Answer("fr", "Langue");
            await french;
            handler.Answer("de", "Sprache");
            await german;

            languages.Culture.ShouldBe("fr");
            texts["Language"].Value.ShouldBe("Langue");
            CultureInfo.CurrentUICulture.Name.ShouldBe("fr");
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = null;
        }
    }

    // answers each culture's boot call when the test says so
    private sealed class SlowHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, TaskCompletionSource<string>> _answers = new() { ["de"] = new(), ["fr"] = new() };

        public void Answer(string culture, string text) => _answers[culture].SetResult(text);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var culture = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["culture"]!;
            var boot = new WidgetBootDto(null, new Dictionary<string, string> { ["Language"] = await _answers[culture].Task }, Three);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(boot, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) };
        }
    }

    private sealed class BootHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            var boot = new WidgetBootDto(null, new Dictionary<string, string> { ["Language"] = "Sprache" }, Three);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(boot, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) });
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler) { BaseAddress = new Uri("http://localhost/") };
    }
}
