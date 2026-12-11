using System.Net;
using System.Text.Json;
using Bunit;
using Coworkee.Widgets.Testing;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetBaseTests
{
    private static readonly Action<WidgetRegistry> Widgets = w => w.UseJson(AppJson.Default);

    [Fact]
    public async Task Emit_sends_the_kebab_name_with_the_group()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        var cut = ctx.Render<EmitWidget>(p => p.Add(w => w.Group, "search"));

        cut.Find("#ship").Click();
        cut.Find("#pick").Click();

        var emits = ctx.JSInterop.Invocations["cw._emit"];
        emits[0].Arguments[1].ShouldBe("shipment-selected");
        emits[0].Arguments[2].ShouldBe("search");
        ((JsonElement)emits[0].Arguments[3]!).GetProperty("number").GetString().ShouldBe("S1");
        emits[1].Arguments[1].ShouldBe("picked");
        ctx.JSInterop.VerifyInvoke("cw._rendered");
    }

    [Fact]
    public async Task The_captcha_token_comes_from_the_overlay_only_when_a_captcha_is_chosen()
    {
        var answer = "";
        var handler = new StubHandler(_ => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(answer) });
        await using var ctx = new WidgetTestContext(Widgets) { Api = new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://localhost/") } };
        ctx.JSInterop.Setup<string?>("cw._captcha", _ => true).SetResult("solved");
        var cut = ctx.Render<CaptchaWidget>();

        cut.Find("#send").Click();
        cut.WaitForAssertion(() => cut.Find("#send").TextContent.ShouldBe("none"));
        ctx.JSInterop.Invocations["cw._captcha"].ShouldBeEmpty();
        handler.Requests.Single().RequestUri!.PathAndQuery.ShouldBe("/api/v1/widgets/captcha");

        answer = """{"type":"HCaptcha","siteKey":"site","action":"widget","scriptUrl":"https://js.hcaptcha.com/1/api.js"}""";
        cut.Find("#send").Click();

        cut.WaitForAssertion(() => cut.Find("#send").TextContent.ShouldBe("solved"));
        var invocation = ctx.JSInterop.Invocations["cw._captcha"].Single();
        invocation.Arguments[1].ShouldBe("Cancel");
        invocation.Arguments[2].ShouldBe("Security check"); // the dialog's name for screen readers
        var challenge = (JsonElement)invocation.Arguments[0]!;
        challenge.GetProperty("type").GetString().ShouldBe("HCaptcha");
        challenge.GetProperty("siteKey").GetString().ShouldBe("site");
        challenge.GetProperty("action").GetString().ShouldBe("widget");
        // the widget's language goes into the script address
        challenge.GetProperty("scriptUrl").GetString().ShouldBe("https://js.hcaptcha.com/1/api.js?hl=en");
    }

    [Fact]
    public async Task The_proof_of_work_goes_to_the_overlay_with_its_puzzle_no_script_and_the_progress_texts()
    {
        const string answer = """{"type":"ProofOfWork","siteKey":"","action":"widget","scriptUrl":"","proofOfWork":{"algorithm":"SHA-256","challenge":"ab","maxnumber":2000,"salt":"s?expires=1&action=widget","signature":"cd"}}""";
        var handler = new StubHandler(_ => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(answer) });
        await using var ctx = new WidgetTestContext(Widgets) { Api = new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://localhost/") } };
        ctx.JSInterop.Setup<string?>("cw._captcha", _ => true).SetResult("pow-token");
        var cut = ctx.Render<CaptchaWidget>();

        cut.Find("#send").Click();

        cut.WaitForAssertion(() => cut.Find("#send").TextContent.ShouldBe("pow-token"));
        var invocation = ctx.JSInterop.Invocations["cw._captcha"].Single();
        var challenge = (JsonElement)invocation.Arguments[0]!;
        challenge.GetProperty("type").GetString().ShouldBe("ProofOfWork");
        // no script with a language: nothing is loaded
        challenge.GetProperty("scriptUrl").GetString().ShouldBeEmpty();
        var puzzle = challenge.GetProperty("proofOfWork");
        (puzzle.GetProperty("challenge").GetString(), puzzle.GetProperty("maxnumber").GetInt64(), puzzle.GetProperty("salt").GetString(), puzzle.GetProperty("signature").GetString())
            .ShouldBe(("ab", 2000L, "s?expires=1&action=widget", "cd"));
        (invocation.Arguments[3], invocation.Arguments[4]).ShouldBe(("Verifying…", "Verified"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task The_captcha_token_is_null_when_the_captcha_call_is_refused(HttpStatusCode status)
    {
        var handler = new StubHandler(_ => new System.Net.Http.HttpResponseMessage(status));
        await using var ctx = new WidgetTestContext(Widgets) { Api = new System.Net.Http.HttpClient(handler) { BaseAddress = new Uri("http://localhost/") } };
        var cut = ctx.Render<CaptchaWidget>();

        cut.Find("#send").Click();

        cut.WaitForAssertion(() => cut.Find("#send").TextContent.ShouldBe("none"));
        ctx.JSInterop.Invocations["cw._captcha"].ShouldBeEmpty();
    }

    [Fact]
    public async Task On_receives_bus_events_and_rerenders()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        var cut = ctx.Render<PortWidget>(p => p.Add(w => w.Group, "map"));
        var on = ctx.JSInterop.VerifyInvoke("cw._on");
        (on.Arguments[1], on.Arguments[2]).ShouldBe(("port-selected", "map"));

        await cut.Instance.OnBusEvent("port-selected", JsonSerializer.SerializeToElement(new { code = "DEHAM" }));
        await cut.Instance.OnBusEvent("other", JsonSerializer.SerializeToElement(new { code = "x" }));

        cut.Find("#port").TextContent.ShouldBe("DEHAM");
    }

    [Fact]
    public async Task The_bus_starts_without_a_call_to_the_base_and_late_handlers_are_refused()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        var cut = ctx.Render<ForgetfulWidget>();

        ctx.JSInterop.VerifyInvoke("cw._on").Arguments[1].ShouldBe("port-selected");
        ctx.JSInterop.VerifyInvoke("cw._rendered");
        cut.Instance.AfterRenders.ShouldBe([true]);
        Should.Throw<InvalidOperationException>(cut.Instance.ListenLate).Message.ShouldContain("OnInitialized");
    }

    [Fact]
    public async Task Is_anonymous_only_without_key_and_sign_in()
    {
        await using (var anonymous = new WidgetTestContext(Widgets))
        {
            var cut = anonymous.Render<PortWidget>();
            cut.Find("#view").TextContent.ShouldBe("anonymous");
            anonymous.CompleteLogin("Ann", "t");
            cut.WaitForAssertion(() => cut.Find("#view").TextContent.ShouldBe("full"));
        }

        await using var keyed = new WidgetTestContext(Widgets) { Anonymous = false };
        keyed.Render<PortWidget>().Find("#view").TextContent.ShouldBe("full");
    }

    [Fact]
    public async Task L_translates_from_the_loaded_texts_and_falls_back_to_english()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Api = StubHandler.Boot(null, new() { ["Sign in"] = "Anmelden" }, out var boot) };
        var overlay = ctx.Render<CwOverlay>();
        await Eventually.AssertAsync(() => ctx.JSInterop.VerifyInvoke("cw._overlayReady"));

        ctx.Render<PortWidget>().Find("#texts").TextContent.ShouldBe("Anmelden|Other");
        boot.Requests.ShouldHaveSingleItem().RequestUri!.PathAndQuery.ShouldBe("/api/v1/widgets/boot?culture=en&theme=light");
    }

    [Fact]
    public async Task Overlay_signals_ready_after_first_render()
    {
        await using var ctx = new WidgetTestContext(Widgets);

        var overlay = ctx.Render<CwOverlay>();
        await Eventually.AssertAsync(() => ctx.JSInterop.VerifyInvoke("cw._overlayReady"));
        overlay.Render();
        await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);

        ctx.JSInterop.VerifyInvoke("cw._overlayReady", 1);
        overlay.Find(".cw-root.cw-overlay").ShouldNotBeNull();
    }

    [Fact]
    public async Task Dispose_unsubscribes_from_the_bus()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        ctx.JSInterop.Setup<int>("cw._on", _ => true).SetResult(5);
        var cut = ctx.Render<PortWidget>();

        await cut.Instance.DisposeAsync();

        ctx.JSInterop.VerifyInvoke("cw._off").Arguments[0].ShouldBe(5);
    }
}
