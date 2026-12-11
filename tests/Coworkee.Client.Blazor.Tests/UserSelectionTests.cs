using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Client.Blazor.Components.Users;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Data.Admin;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Notifications;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The user selection (filter + added - left out, counted by the server), the Send notification page and the send for real of mail templates.</summary>
public sealed class UserSelectionTests : ClientTestBase
{
    private static readonly Guid AdaId = Guid.CreateVersion7();
    private static readonly Guid BobId = Guid.CreateVersion7();
    private readonly FakeODataClient _odata = new();
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    public UserSelectionTests()
    {
        CoworkeeUserSelection.CountDelay = TimeSpan.Zero;
        JSInterop.Setup<MudBlazor.Extensions.Core.CssVariable[]>("MudExCssHelper.getCssVariables", _ => true).SetResult([]);
        Services.AddSingleton<IODataClient>(_odata);
        _odata.With("Users",
            new UserRow(AdaId, "ada@acme.test", "Ada", "Lovelace", true, null, DateTimeOffset.UtcNow),
            new UserRow(BobId, "bob@acme.test", "Bob", "Builder", false, null, DateTimeOffset.UtcNow));
        Api.CountUserSelectionAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<UserSelection>() switch
        {
            { AllMatching: true, Excluded.Count: > 0 } => new UserSelectionCountDto(1, 1),
            { AllMatching: true } => new UserSelectionCountDto(2, 1),
            var s => new UserSelectionCountDto(s.Included?.Count ?? 0, s.Included?.Count ?? 0),
        });
        Api.GetUserNamesAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<IReadOnlyList<Guid>>().ToDictionary(id => id, id => id == AdaId ? "Ada Lovelace" : "Bob Builder"));
        AddAuthorization().SetAuthorized("Admin").SetClaims(new Claim("sub", Guid.CreateVersion7().ToString()))
            .SetPolicies(Security.PermissionPolicy.For(NotificationPermissions.Send), Security.PermissionPolicy.For(IdentityPermissions.Users.View));
        _popovers = Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    [Fact]
    public async Task The_selection_takes_the_tables_filter_leaves_out_and_adds_single_users_and_shows_the_servers_count()
    {
        UserSelection? value = null;
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.Filter, "IsActive eq true").Add(s => s.ValueChanged, v => value = v));

        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-count']").TextContent.ShouldBe("1 recipients"));
        value.ShouldNotBeNull().Filter.ShouldBe("IsActive eq true");
        picker.Find("[data-testid='selection-inactive']").TextContent.ShouldContain("1");

        picker.Find("input[data-testid='choose-bob@acme.test'], [data-testid='choose-bob@acme.test'] input").Change(false);
        picker.WaitForAssertion(() => value!.Excluded.ShouldBe([BobId]));
        picker.Find("[data-testid='selection-excluded']").TextContent.ShouldContain("1 left out");

        picker.Find("input[data-testid='selection-all'], [data-testid='selection-all'] input").Change(false);
        picker.WaitForAssertion(() => (value!.AllMatching, value.Excluded).ShouldBe((false, null)));
        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-count']").TextContent.ShouldBe("0 recipients"));

        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(true);
        picker.WaitForAssertion(() => value!.Included.ShouldBe([AdaId]));
        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-added']").TextContent.ShouldContain("Ada Lovelace"));
        await Api.Received().CountUserSelectionAsync(Arg.Is<UserSelection>(s => !s.AllMatching && s.Included!.Single() == AdaId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_change_of_users_counts_again()
    {
        var picker = Render<CoworkeeUserSelection>();
        picker.WaitForAssertion(() => Api.ReceivedWithAnyArgs(1).CountUserSelectionAsync(default!, default));

        Services.GetRequiredService<FakeRealtimeConnection>().Push("type:User");

        picker.WaitForAssertion(() => Api.ReceivedWithAnyArgs(2).CountUserSelectionAsync(default!, default));
    }

    [Fact]
    public async Task Without_everyone_matching_the_switch_is_gone_and_the_value_is_the_checked_users_counted_without_the_server()
    {
        UserSelection? value = null;
        IReadOnlyList<Guid> ids = [];
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.AllowAllMatching, false).Add(s => s.ValueChanged, v => value = v).Add(s => s.SelectedIdsChanged, v => ids = v));

        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-count']").TextContent.ShouldBe("0 selected"));
        // a bound value learns at once that it is not "everyone matching"
        value.ShouldNotBeNull().AllMatching.ShouldBeFalse();
        picker.FindAll("[data-testid='selection-all']").ShouldBeEmpty();
        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(true);
        picker.Find("input[data-testid='choose-bob@acme.test'], [data-testid='choose-bob@acme.test'] input").Change(true);

        picker.WaitForAssertion(() => ids.ShouldBe([AdaId, BobId]));
        value.ShouldNotBeNull().AllMatching.ShouldBeFalse();
        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-count']").TextContent.ShouldBe("2 selected"));
        await Api.DidNotReceiveWithAnyArgs().CountUserSelectionAsync(default!, default);
    }

    [Fact]
    public async Task Add_a_user_offers_only_users_the_filter_matches()
    {
        var filters = new List<string?>();
        _odata.Queried += (_, query) => filters.Add(query.Filter);
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.AllowAllMatching, false).Add(s => s.Filter, "IsActive eq true"));
        picker.WaitForElement("[data-testid='choose-ada@acme.test']");
        filters.Clear();

        await picker.InvokeAsync(() => picker.FindComponent<MudAutocomplete<Components.Data.ODataPickerItem>>().Instance.SearchFunc!("bob", CancellationToken.None));

        filters.ShouldHaveSingleItem().ShouldNotBeNull().ShouldStartWith("(IsActive eq true) and ");
        filters[0].ShouldContain("'bob'");
    }

    [Fact]
    public void A_single_choice_keeps_only_the_last_user()
    {
        IReadOnlyList<Guid> ids = [];
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.Multiple, false).Add(s => s.SelectedIdsChanged, v => ids = v));

        picker.FindAll("[data-testid='selection-all']").ShouldBeEmpty();
        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(true);
        picker.WaitForAssertion(() => ids.ShouldBe([AdaId]));
        picker.Find("input[data-testid='choose-bob@acme.test'], [data-testid='choose-bob@acme.test'] input").Change(true);

        picker.WaitForAssertion(() => ids.ShouldBe([BobId]));
        picker.WaitForAssertion(() => picker.FindAll("[data-testid='selection-added']").Single().TextContent.ShouldContain("Bob Builder"));
    }

    [Fact]
    public void Required_shows_its_error_once_the_choice_is_emptied_and_tells_forms_right_away()
    {
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.AllowAllMatching, false).Add(s => s.Required, true));

        picker.Instance.HasError.ShouldBeTrue();
        picker.Instance.Error.ShouldBe("Choose a user.");
        picker.FindAll("[data-testid='selection-error']").ShouldBeEmpty();

        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(true);
        picker.WaitForAssertion(() => picker.Instance.HasError.ShouldBeFalse());
        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(false);

        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-error']").TextContent.ShouldBe("Choose a user."));
    }

    [Fact]
    public void More_users_than_the_maximum_show_an_error()
    {
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.AllowAllMatching, false).Add(s => s.Max, 1));

        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(true);
        picker.WaitForAssertion(() => picker.Instance.HasError.ShouldBeFalse());
        picker.Find("input[data-testid='choose-bob@acme.test'], [data-testid='choose-bob@acme.test'] input").Change(true);

        picker.WaitForAssertion(() => picker.Find("[data-testid='selection-error']").TextContent.ShouldBe("Choose at most 1."));
        picker.Instance.HasError.ShouldBeTrue();
    }

    [Fact]
    public void Preset_ids_are_checked_with_their_names_and_come_back_without_the_unchecked_one()
    {
        IReadOnlyList<Guid> ids = [AdaId, BobId];
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.AllowAllMatching, false).Add(s => s.SelectedIds, ids).Add(s => s.SelectedIdsChanged, v => ids = v));

        picker.WaitForAssertion(() => picker.FindAll("[data-testid='selection-added']").Select(c => c.TextContent.Trim()).ShouldBe(["Ada Lovelace", "Bob Builder"]));
        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").HasAttribute("checked").ShouldBeTrue();

        picker.Find("input[data-testid='choose-ada@acme.test'], [data-testid='choose-ada@acme.test'] input").Change(false);

        picker.WaitForAssertion(() => ids.ShouldBe([BobId]));
    }

    [Fact]
    public async Task The_send_notification_page_sends_what_was_entered_to_the_selection_after_asking()
    {
        Api.GetNotificationPreferencesAsync(default).ReturnsForAnyArgs([
            new NotificationPreferenceDto("orders.shipped", null, "Order shipped", NotificationScope.All, true, false, NotificationScope.All, true, false)]);
        var page = Render<SendNotification>();
        page.WaitForAssertion(() => page.Find("[data-testid='selection-count']").TextContent.ShouldBe("1 recipients"));

        page.Find("input[data-testid='notification-title'], [data-testid='notification-title'] input").Change("Maintenance at {0}");
        page.Find("textarea[data-testid='notification-body'], [data-testid='notification-body'] textarea").Change("Save your work.");
        page.Find("textarea[data-testid='notification-arguments'], [data-testid='notification-arguments'] textarea").Change("18:00");
        page.Find("input[data-testid='notification-link'], [data-testid='notification-link'] input").Change("/status");
        page.WaitForAssertion(() => page.Find("[data-testid='notification-send']").TextContent.ShouldContain("Send to 1 users"));
        // the click waits for the confirmation: not awaited, the dialog is answered below
        var sending = page.Find("[data-testid='notification-send']").ClickAsync(new());
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Send").ShouldBeTrue());
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Send").ClickAsync(new()));
        await sending;

        await Api.Received(1).SendNotificationAsync(Arg.Is<SendNotificationRequest>(r =>
            r.Title == "Maintenance at {0}" && r.Body == "Save your work." && r.Arguments!.Single() == "18:00" && r.Link == "/status"
            && r.Stored && r.Toast && r.Mail == NotificationMail.Never && r.Type == "notification" && r.Recipients.AllMatching && r.Recipients.Filter == null), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("input[data-testid='notification-title'], [data-testid='notification-title'] input").GetAttribute("value").ShouldBeNullOrEmpty());
    }

    [Fact]
    public void The_send_button_waits_for_a_title_and_recipients()
    {
        var page = Render<SendNotification>();
        page.WaitForAssertion(() => page.Find("[data-testid='selection-count']").TextContent.ShouldBe("1 recipients"));

        page.Find("[data-testid='notification-send']").HasAttribute("disabled").ShouldBeTrue();
        page.Find("input[data-testid='notification-title'], [data-testid='notification-title'] input").Change("Hello");
        page.WaitForAssertion(() => page.Find("[data-testid='notification-send']").HasAttribute("disabled").ShouldBeFalse());
    }

    [Fact]
    public void The_selection_narrows_by_the_facets_roles_directly_or_through_groups_and_groups_with_their_sub_groups()
    {
        RoleDto editors = new(Guid.CreateVersion7(), "Editors", null, false);
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([editors]);
        GroupRow team = new(Guid.CreateVersion7(), "Team", null, [new GroupRoleRow(editors.Id)], null, "00001"), sub = new(Guid.CreateVersion7(), "Sub", null, [], null, "00001.00001");
        _odata.With("Groups", team, sub);
        UserSelection? value = null;
        var picker = Render<CoworkeeUserSelection>(p => p.Add(s => s.Filter, "IsActive eq true").Add(s => s.ValueChanged, v => value = v));

        // pills like the server's facets, next to them
        var role = $"(Roles/any(r: r/RoleId eq {editors.Id}) or Groups/any(m: m/GroupId in ({team.Id})))";
        picker.WaitForAssertion(() => picker.Find("[data-facet='Roles'] [data-testid='facet-button']").Click());
        _popovers.WaitForAssertion(() => _popovers.Find($"[data-option=\"{role}\"]").Click());
        picker.WaitForAssertion(() => value!.Filter.ShouldBe($"(IsActive eq true) and {role}"));
        picker.Find("[data-testid='facet-chips']").TextContent.ShouldContain("Editors");

        var facets = CoworkeeUserSelection.RoleAndGroupFacets([editors], [team, sub]);
        var groups = facets.Single(f => f.Key == "Groups");
        groups.View.ShouldBe(Contracts.Data.FacetView.Tree);
        groups.Options.Select(o => o.Label).ShouldBe(["Team", "Team / Sub"]);
        groups.Options[0].OData.ShouldBe($"Groups/any(m: m/GroupId in ({team.Id},{sub.Id}))");
        groups.Options[1].OData.ShouldBe($"Groups/any(m: m/GroupId in ({sub.Id}))");
        CoworkeeUserSelection.RoleAndGroupFacets([], []).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_mail_template_is_sent_by_a_wizard_asking_only_for_the_values_it_reads_and_previewed_for_each_recipient()
    {
        Api.PreviewMailTemplateSendAsync(default!, default!, default, default).ReturnsForAnyArgs(call => call.ArgAt<int>(2) == 0
            ? new MailTemplateSendPreviewDto(2, 1, new RenderedMailDto("Welcome, Ada", "<p>Hello Ada</p>")) { Recipient = "Ada Lovelace <ada@acme.test>" }
            : new MailTemplateSendPreviewDto(2, 1, new RenderedMailDto("Welcome, Bob", "<p>Hello Bob</p>")) { Recipient = "Bob Builder <bob@acme.test>" });
        Api.SendMailTemplateAsync(default!, default!, default).ReturnsForAnyArgs(2);
        var template = new MailTemplateDto("Identity.Welcome", "en", "Welcome", "<p></p>", "Welcome", "<p></p>", false, [new MailVariableDto("login_url", "text", "https://example.com", false)], false)
        {
            SampleModel = """{"user":{"first_name":"Ada"},"login_url":"https://example.com"}""",
            SendModel = """{"login_url":"https://example.com"}""",
        };
        var shown = Render<MudExShowHost>(p => p.Add(h => h.Show, () => MailTemplateSendDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), Services.GetRequiredService<Localization.CoworkeeLocalizer>(), template)));

        // 1. recipients
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='selection-count']").TextContent.ShouldBe("1 recipients"));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='wizard-next']").HasAttribute("disabled").ShouldBeFalse());
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='wizard-next']").ClickAsync(new()));

        // 2. only the values the template reads
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='mail-send-model']"));
        _dialogs.Find("[data-testid='mail-send-values']").InnerHtml.ShouldContain("Login url");
        // the same values as JSON in the code editor
        _dialogs.Find("[data-testid='mail-send-json'] input, input[data-testid='mail-send-json']").Change(true);
        _dialogs.WaitForAssertion(() => _dialogs.FindComponent<Components.Editors.CodeEditor>().Instance.Language.ShouldBe("json"));
        _dialogs.FindComponent<Components.Editors.CodeEditor>().Instance.Value.ShouldContain("login_url");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='wizard-next']").ClickAsync(new()));

        // 3. the mail of each recipient, then the send
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='mail-send-subject']").TextContent.ShouldBe("Welcome, Ada"));
        _dialogs.Find("[data-testid='mail-send-recipient']").TextContent.ShouldContain("ada@acme.test");
        _dialogs.Find("[data-testid='mail-send-position']").TextContent.ShouldBe("1 of 2");
        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='mail-send-next']").ClickAsync(new()));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='mail-send-frame']").GetAttribute("srcdoc").ShouldBe("<p>Hello Bob</p>"));
        _dialogs.Find("[data-testid='mail-send-position']").TextContent.ShouldBe("2 of 2");

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='mail-send-send']").ClickAsync(new()));
        await Api.Received(1).SendMailTemplateAsync("Identity.Welcome",
            Arg.Is<SendMailTemplateRequest>(r => r.Recipients.AllMatching && r.Model!.Contains("login_url") && !r.Model.Contains("first_name")), Arg.Any<CancellationToken>());
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-testid='mail-send']").ShouldBeEmpty());
        _ = shown;
    }

    [Fact]
    public async Task A_template_that_reads_no_values_says_so()
    {
        var template = new MailTemplateDto("Static", "en", "Hi", "<p>Hi</p>", "Hi", "<p>Hi</p>", false, [], true) { SampleModel = "{}", SendModel = "{}" };
        var shown = Render<MudExShowHost>(p => p.Add(h => h.Show, () => MailTemplateSendDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), Services.GetRequiredService<Localization.CoworkeeLocalizer>(), template)));
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='wizard-next']").HasAttribute("disabled").ShouldBeFalse());

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='wizard-next']").ClickAsync(new()));

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='mail-send-no-values']"));
        _dialogs.FindAll("[data-testid='mail-send-model']").ShouldBeEmpty();
        _ = shown;
    }

    [Fact]
    public void The_template_page_offers_the_send_for_real_only_with_the_campaign_right_and_the_right_to_view_users()
    {
        Api.GetMailTemplatesAsync(default).ReturnsForAnyArgs([new MailTemplateSummaryDto("Identity.Welcome", "Welcome", ["en"], [], false, null)]);
        Api.GetMailTemplateAsync(default!, default!).ReturnsForAnyArgs(new MailTemplateDto("Identity.Welcome", "en", "Hi", "<p>hi</p>", "Hi", "<p>hi</p>", false, [], false));
        Localization.GetLanguagesAsync(default, default).ReturnsForAnyArgs([new Contracts.Localization.LanguageDto(null, "en", "English", true, true)]);
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([MailPermissions.Templates.Manage, MailPermissions.Campaigns.Send]);

        var page = Render<MailTemplateDetail>(p => p.Add(d => d.Name, "Identity.Welcome").Add(d => d.Culture, "en"));
        page.WaitForAssertion(() => page.Find("[data-testid='language-chip-en']"));
        page.FindAll("[data-testid='send-for-real']").ShouldBeEmpty();

        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([MailPermissions.Templates.Manage, MailPermissions.Campaigns.Send, IdentityPermissions.Users.View]);
        page.InvokeAsync(() => Services.GetRequiredService<Security.PermissionStore>().Reset());

        page.WaitForAssertion(() => page.Find("[data-testid='send-for-real']"));
    }

    /// <summary>Runs a static ShowAsync from inside the renderer, as a page's click handler would.</summary>
    private sealed class MudExShowHost : Microsoft.AspNetCore.Components.ComponentBase
    {
        [Microsoft.AspNetCore.Components.Parameter] public Func<Task> Show { get; set; } = null!;

        protected override void OnInitialized() => _ = Show();
    }
}
