using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Monitoring;
using Coworkee.Contracts.Monitoring;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The environment page: lock screen and fresh sign-in, masking, reveal and copy, the 5 minute lock and the lock of a hidden tab.</summary>
public sealed class EnvironmentPageTests : ClientTestBase
{
    private const string DbValue = "Server=fake;Password=fake-db-password";
    private readonly IEnvironmentApi _environment = Substitute.For<IEnvironmentApi>();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));

    public EnvironmentPageTests()
    {
        Services.AddSingleton(_environment);
        Services.AddSingleton<TimeProvider>(_clock);
        _environment.GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ConnectionStrings__db", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new EnvironmentValueDto(DbValue));
        AddAuthorization().SetAuthorized("Ada").SetRoles("admin");
        Render<MudPopoverProvider>();
        Services.GetRequiredService<NavigationManager>().NavigateTo("admin/environment");
    }

    private static EnvironmentResourceDto Api => new("demo-api", EnvironmentResourceKind.Project, "fakeacr.azurecr.io/demo-api:1",
    [
        new("ASPNETCORE_ENVIRONMENT", "Production", false, EnvironmentValueSource.Variable, null),
        new("ConnectionStrings__db", null, true, EnvironmentValueSource.Secret, "connectionstrings--db"),
    ]);

    private void Listing(EnvironmentSourceState state = EnvironmentSourceState.Azure, string? dashboard = null, int secondsLeft = 300, params EnvironmentResourceDto[] resources) =>
        _environment.GetAsync(Arg.Any<CancellationToken>()).Returns(new EnvironmentListingDto(resources.Length == 0 ? [Api] : resources, state, dashboard, secondsLeft));

    private IRenderedComponent<Pages.Admin.EnvironmentVariables> RenderPage()
    {
        var page = Render<Pages.Admin.EnvironmentVariables>();
        page.WaitForAssertion(() => page.FindAll("[data-testid='lock-screen'], [data-resource], [data-testid='forbidden']").ShouldNotBeEmpty());
        return page;
    }

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<Pages.Admin.EnvironmentVariables> page, string name) => page.Find($"tr[data-variable='{name}']");

    [Fact]
    public async Task Shows_the_lock_screen_without_a_fresh_sign_in_and_unlock_signs_in_again()
    {
        _environment.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(401, EnvironmentErrorCodes.StepUpRequired, null));

        var page = RenderPage();
        await page.Find("[data-testid='unlock']").ClickAsync(new MouseEventArgs());

        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/bff/login?returnUrl=%2Fadmin%2Fenvironment&prompt=login&max_age=0");
    }

    [Fact]
    public void A_tenant_admin_sees_why_and_no_unlock()
    {
        _environment.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(403, EnvironmentErrorCodes.SystemAdminOnly, null));

        var page = RenderPage();

        page.Find("[data-testid='forbidden']").TextContent.Trim().ShouldBe("Only the administrators of the system tenant see the environment.");
        page.FindAll("[data-testid='unlock']").ShouldBeEmpty();
    }

    [Fact]
    public void An_administrator_in_another_app_is_sent_to_the_administration_app()
    {
        _environment.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(403, EnvironmentErrorCodes.WrongClient, null));

        var page = RenderPage();

        page.Find("[data-testid='forbidden']").TextContent.Trim().ShouldBe("Open this page in the administration app.");
        page.FindAll("[data-testid='unlock']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Masks_secrets_reveals_on_demand_and_copies_plain_values_without_a_request()
    {
        Listing();
        var page = RenderPage();

        Row(page, "ConnectionStrings__db").QuerySelector("[data-value]")!.TextContent.ShouldBe("••••••");
        page.Markup.ShouldNotContain("fake-db-password");
        await Row(page, "ConnectionStrings__db").QuerySelector("[data-action='reveal']")!.ClickAsync(new MouseEventArgs());
        page.WaitForAssertion(() => Row(page, "ConnectionStrings__db").QuerySelector("[data-value]")!.TextContent.ShouldBe(DbValue));
        await Row(page, "ConnectionStrings__db").QuerySelector("[data-action='reveal']")!.ClickAsync(new MouseEventArgs());
        page.WaitForAssertion(() => Row(page, "ConnectionStrings__db").QuerySelector("[data-value]")!.TextContent.ShouldBe("••••••"));
        await Row(page, "ConnectionStrings__db").QuerySelector("[data-action='reveal']")!.ClickAsync(new MouseEventArgs());
        await _environment.Received(1).GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ConnectionStrings__db", EnvironmentValuePurposes.Reveal, Arg.Any<CancellationToken>());

        Row(page, "ASPNETCORE_ENVIRONMENT").QuerySelector("[data-action='reveal']").ShouldBeNull();
        await Row(page, "ASPNETCORE_ENVIRONMENT").QuerySelector("[data-action='copy']")!.ClickAsync(new MouseEventArgs());

        JSInterop.VerifyInvoke("navigator.clipboard.writeText").Arguments[0].ShouldBe("Production");
        await _environment.DidNotReceive().GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ASPNETCORE_ENVIRONMENT", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_origin_shows_one_chip_per_fact()
    {
        Listing(resources: Api with
        {
            Variables =
            [
                .. Api.Variables,
                new("Mail__Smtp__Password", null, true, EnvironmentValueSource.Variable, null),
                new("Signing__Key", "https://fake.vault.azure.net/secrets/signing-key", false, EnvironmentValueSource.KeyVault, "signing-key"),
            ],
        });
        var page = RenderPage();
        string[] Chips(string name) => [.. Row(page, name).QuerySelectorAll("[data-chip]").Select(c => c.TextContent.Trim())];

        Chips("ASPNETCORE_ENVIRONMENT").ShouldBe(["Variable"]);
        Chips("ConnectionStrings__db").ShouldBe(["Secret"]);
        Chips("Mail__Smtp__Password").ShouldBe(["Secret", "Variable"]);
        Chips("Signing__Key").ShouldBe(["Key Vault"]);
        Row(page, "Signing__Key").QuerySelector("[data-value]")!.TextContent.ShouldBe("https://fake.vault.azure.net/secrets/signing-key");
    }

    [Fact]
    public async Task Every_copy_of_a_secret_reads_it_again()
    {
        Listing();
        var page = RenderPage();

        await Row(page, "ConnectionStrings__db").QuerySelector("[data-action='copy']")!.ClickAsync(new MouseEventArgs());
        await Row(page, "ConnectionStrings__db").QuerySelector("[data-action='copy']")!.ClickAsync(new MouseEventArgs());

        await _environment.Received(2).GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ConnectionStrings__db", EnvironmentValuePurposes.Copy, Arg.Any<CancellationToken>());
        JSInterop.VerifyInvoke("navigator.clipboard.writeText", 2).ShouldAllBe(i => (string)i.Arguments[0]! == DbValue);
        page.Markup.ShouldNotContain("fake-db-password");
    }

    [Fact]
    public async Task Copy_as_env_fetches_each_masked_value_for_copying()
    {
        Listing();
        var page = RenderPage();

        await page.Find("[data-resource='demo-api'] [data-testid='copy-env']").ClickAsync(new MouseEventArgs());

        JSInterop.VerifyInvoke("navigator.clipboard.writeText").Arguments[0].ShouldBe($"ASPNETCORE_ENVIRONMENT=Production\nConnectionStrings__db={DbValue}\n");
        await _environment.Received(1).GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ConnectionStrings__db", EnvironmentValuePurposes.Copy, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Locks_after_the_seconds_left_and_drops_the_loaded_values()
    {
        Listing(secondsLeft: 300);
        var page = RenderPage();
        await Row(page, "ConnectionStrings__db").QuerySelector("[data-action='reveal']")!.ClickAsync(new MouseEventArgs());
        page.WaitForAssertion(() => page.Markup.ShouldContain("fake-db-password"));

        _clock.Advance(TimeSpan.FromSeconds(299));
        page.WaitForAssertion(() => page.Find("[data-testid='countdown']").TextContent.Trim().ShouldBe("Locks in 0:01"));
        _clock.Advance(TimeSpan.FromSeconds(2));

        page.WaitForAssertion(() => page.Find("[data-testid='lock-screen']"));
        page.Markup.ShouldNotContain("fake-db-password");
        await _environment.Received(1).GetAsync(Arg.Any<CancellationToken>());
    }

    // a value or a listing that arrives after the page locked is dropped: it neither shows, nor reaches the clipboard, nor unlocks the page
    [Fact]
    public async Task Answers_that_arrive_after_the_lock_are_dropped()
    {
        Listing();
        var page = RenderPage();
        var reveal = new TaskCompletionSource<EnvironmentValueDto>();
        var copy = new TaskCompletionSource<EnvironmentValueDto>();
        var reload = new TaskCompletionSource<EnvironmentListingDto>();
        _environment.GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ConnectionStrings__db", EnvironmentValuePurposes.Reveal, Arg.Any<CancellationToken>())
            .Returns(reveal.Task);
        _environment.GetValueAsync(EnvironmentResourceKind.Project, "demo-api", "ConnectionStrings__db", EnvironmentValuePurposes.Copy, Arg.Any<CancellationToken>())
            .Returns(copy.Task);
        _environment.GetAsync(Arg.Any<CancellationToken>()).Returns(reload.Task);

        var revealing = Row(page, "ConnectionStrings__db").QuerySelector("[data-action='reveal']")!.ClickAsync(new MouseEventArgs());
        var copying = Row(page, "ConnectionStrings__db").QuerySelector("[data-action='copy']")!.ClickAsync(new MouseEventArgs());
        var reloading = page.Find("[data-testid='refresh']").ClickAsync(new MouseEventArgs());
        _clock.Advance(TimeSpan.FromSeconds(301));
        page.WaitForAssertion(() => page.Find("[data-testid='lock-screen']"));

        await page.InvokeAsync(() =>
        {
            reveal.SetResult(new EnvironmentValueDto(DbValue));
            copy.SetResult(new EnvironmentValueDto(DbValue));
            reload.SetResult(new EnvironmentListingDto([Api], EnvironmentSourceState.Azure, null, 300));
        });
        await Task.WhenAll(revealing, copying, reloading);

        page.Find("[data-testid='lock-screen']");
        page.FindAll("[data-resource]").ShouldBeEmpty();
        page.Markup.ShouldNotContain("fake-db-password");
        JSInterop.Invocations.Where(i => i.Identifier == "navigator.clipboard.writeText").ShouldBeEmpty();
    }

    [Fact]
    public async Task Locks_when_the_tab_stays_hidden_for_more_than_a_minute()
    {
        Listing();
        var page = RenderPage();

        await page.InvokeAsync(() => page.Instance.HiddenChanged(true));
        _clock.Advance(TimeSpan.FromSeconds(59));
        page.WaitForAssertion(() => page.FindAll("[data-resource='demo-api']").ShouldNotBeEmpty());
        await page.InvokeAsync(() => page.Instance.HiddenChanged(false));
        await page.InvokeAsync(() => page.Instance.HiddenChanged(true));
        _clock.Advance(TimeSpan.FromSeconds(61));

        page.WaitForAssertion(() => page.Find("[data-testid='lock-screen']"));
    }

    [Fact]
    public async Task A_tab_shown_again_after_more_than_a_minute_locks_at_once()
    {
        Listing();
        var page = RenderPage();

        await page.InvokeAsync(() => page.Instance.HiddenChanged(true));
        // a background tab's timer is throttled: the time passes without a tick
        _clock.AdjustTime(_clock.GetUtcNow().AddSeconds(90));
        await page.InvokeAsync(() => page.Instance.HiddenChanged(false));

        page.WaitForAssertion(() => page.Find("[data-testid='lock-screen']"));
    }

    [Fact]
    public async Task Search_and_kind_chips_filter_the_cards()
    {
        var rabbit = new EnvironmentResourceDto("rabbitmq", EnvironmentResourceKind.Container, "docker.io/library/rabbitmq:4",
            [new("RABBITMQ_DEFAULT_USER", "guest", false, EnvironmentValueSource.Variable, null)]);
        var job = new EnvironmentResourceDto("demo-migrations", EnvironmentResourceKind.Job, null,
            [new("ConnectionStrings__db", null, true, EnvironmentValueSource.Secret, "connectionstrings--db")]);
        Listing(EnvironmentSourceState.Azure, null, 300, Api, rabbit, job);
        var page = RenderPage();
        string[] Shown() => [.. page.FindAll("[data-resource]").Select(e => e.GetAttribute("data-resource")!)];

        await page.Find("input[data-testid='search'], [data-testid='search'] input").InputAsync(new ChangeEventArgs { Value = "rabbit" });
        page.WaitForAssertion(() => Shown().ShouldBe(["rabbitmq"]));
        await page.Find("input[data-testid='search'], [data-testid='search'] input").InputAsync(new ChangeEventArgs { Value = "Production" });
        page.WaitForAssertion(() => Shown().ShouldBe(["demo-api"]));
        // a masked value is not searched
        await page.Find("input[data-testid='search'], [data-testid='search'] input").InputAsync(new ChangeEventArgs { Value = "fake" });
        page.WaitForAssertion(() => page.Find("[data-testid='no-match']"));
        await page.Find("input[data-testid='search'], [data-testid='search'] input").InputAsync(new ChangeEventArgs { Value = "" });
        await page.Find("[data-kind='Job']").ClickAsync(new MouseEventArgs());

        page.WaitForAssertion(() => Shown().ShouldBe(["demo-migrations"]));
        page.FindAll("[data-kind]").Select(e => e.GetAttribute("data-kind")).ShouldBe(["Project", "Container", "Job"]);
    }

    [Theory]
    [InlineData(EnvironmentSourceState.ProcessOnly)]
    [InlineData(EnvironmentSourceState.AzureOff)]
    [InlineData(EnvironmentSourceState.AzureFailed)]
    public void Each_source_state_explains_itself(EnvironmentSourceState state)
    {
        Listing(state, "https://dashboard.fake.test");
        var page = RenderPage();

        page.Find($"[data-notice='{state}']").TextContent.ShouldNotBeNullOrWhiteSpace();
        page.FindAll("[data-testid='dashboard']").Select(a => a.GetAttribute("href")).ShouldBe(state == EnvironmentSourceState.ProcessOnly ? ["https://dashboard.fake.test"] : []);
    }

    [Fact]
    public void Azure_needs_no_notice()
    {
        Listing(EnvironmentSourceState.Azure);
        var page = RenderPage();

        page.FindAll("[data-notice]").ShouldBeEmpty();
    }
}
