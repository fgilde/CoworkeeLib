using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using Shouldly;
using Xunit;

namespace Coworkee.Client.Blazor.Tests;

public sealed class SignInLivePreviewTests : ClientTestBase
{
    [Fact]
    public void The_frame_shows_the_sign_in_page_with_the_design_as_it_is()
    {
        var preview = Render<SignInLivePreview>(p => p.Add(c => c.Design, new SignInDesign { Layout = SignInLayouts.Split, Accent = "#002c61" }));

        var src = Src(preview);
        src.ShouldStartWith("/bff/sign-in-preview?design=");
        src.ShouldContain("&page=login");
        src.ShouldNotContain("&mode=");
        Design(src).GetProperty("accent").GetString().ShouldBe("#002c61");
        preview.Find("[data-testid='sign-in-live-preview']").GetAttribute("sandbox").ShouldNotContain("allow-forms");
        preview.Find("[data-testid='sign-in-live-preview']").GetAttribute("style").ShouldContain("width:100%");
    }

    [Fact]
    public async Task A_change_reaches_the_frame_after_a_pause()
    {
        var design = new SignInDesign { Layout = SignInLayouts.Card };
        var preview = Render<SignInLivePreview>(p => p.Add(c => c.Design, design).Add(c => c.Pause, TimeSpan.FromMilliseconds(150)));
        var first = Src(preview);

        // typing: every key changes the design, the frame waits for the last one
        foreach (var accent in new[] { "#0", "#00", "#002c61" })
        {
            await preview.InvokeAsync(() => preview.Instance.SetParametersAsync(Parameters(new SignInDesign { Layout = SignInLayouts.Card, Accent = accent })));
        }

        Src(preview).ShouldBe(first);
        preview.WaitForAssertion(() => Design(Src(preview)).GetProperty("accent").GetString().ShouldBe("#002c61"), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_closed_editor_drops_the_pending_change()
    {
        // a pause long enough that a slow machine closes the editor before it runs out
        var preview = Render<SignInLivePreview>(p => p.Add(c => c.Design, new SignInDesign { Layout = SignInLayouts.Card }).Add(c => c.Pause, TimeSpan.FromSeconds(1)));
        var first = Src(preview);
        await preview.InvokeAsync(() => preview.Instance.SetParametersAsync(Parameters(new SignInDesign { Layout = SignInLayouts.Card, Accent = "#002c61" })));

        preview.Instance.Dispose();
        await Task.Delay(1500, Xunit.TestContext.Current.CancellationToken);

        Src(preview).ShouldBe(first);
    }

    [Fact]
    public void Device_and_mode_show_icons_not_their_values()
    {
        var preview = Render<SignInLivePreview>(p => p.Add(c => c.Design, new SignInDesign { Layout = SignInLayouts.Card }));

        foreach (var group in new[] { "sign-in-preview-device", "sign-in-preview-mode" })
        {
            var items = preview.FindAll($"[data-testid='{group}'] button");
            items.Count.ShouldBeGreaterThan(1);
            items.ShouldAllBe(i => i.QuerySelector("svg") != null && i.TextContent.Trim() == string.Empty && i.GetAttribute("aria-label") != null);
        }
    }

    [Fact]
    public async Task Page_device_and_mode_change_the_frame_at_once()
    {
        var preview = Render<SignInLivePreview>(p => p.Add(c => c.Design, new SignInDesign()).Add(c => c.RegistrationOpen, true));

        await preview.InvokeAsync(() => preview.FindComponents<MudToggleGroup<string>>()[0].Instance.ValueChanged.InvokeAsync("forgot"));
        Src(preview).ShouldContain("&page=forgot");
        await preview.InvokeAsync(() => preview.FindComponents<MudToggleGroup<string>>()[2].Instance.ValueChanged.InvokeAsync("dark"));
        Src(preview).ShouldEndWith("&page=forgot&mode=dark");
        await preview.InvokeAsync(() => preview.FindComponents<MudToggleGroup<string>>()[1].Instance.ValueChanged.InvokeAsync(SignInLivePreview.Phone));
        preview.Find("[data-testid='sign-in-live-preview']").GetAttribute("style").ShouldBe("width:390px;height:780px");
        preview.FindAll("[data-testid='sign-in-preview-register-closed']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_self_registration_the_register_page_says_so_and_still_shows()
    {
        var dialogs = Render<MudDialogProvider>();
        var preview = Render<SignInLivePreview>(p => p.Add(c => c.Design, new SignInDesign()).Add(c => c.Page, "register"));

        Src(preview).ShouldContain("&page=register");
        preview.FindAll("[data-testid='sign-in-preview-register-closed']").ShouldHaveSingleItem();

        // large: the same page in a dialog
        await preview.InvokeAsync(() => preview.Find("[data-testid='sign-in-preview-large']").ClickAsync(new MouseEventArgs()));
        dialogs.WaitForAssertion(() => dialogs.FindComponent<SignInPreviewDialog>().Instance.Page.ShouldBe("register"));
    }

    private static string Src(IRenderedComponent<SignInLivePreview> preview) => preview.Find("[data-testid='sign-in-live-preview']").GetAttribute("src")!;

    private static JsonElement Design(string src)
    {
        var query = src[(src.IndexOf('?') + 1)..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        return JsonDocument.Parse(query["design"]).RootElement;
    }

    private static Microsoft.AspNetCore.Components.ParameterView Parameters(SignInDesign design) =>
        Microsoft.AspNetCore.Components.ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(SignInLivePreview.Design)] = design, [nameof(SignInLivePreview.Pause)] = TimeSpan.FromMilliseconds(150) });
}
