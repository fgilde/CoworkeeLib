using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class UserFieldsPageTests : ClientTestBase
{
    private static readonly UserFieldDefinition FirstName = BuiltInUserFields.Defaults(false)[0] with { Source = UserFieldSource.BuiltIn };
    private static readonly UserFieldDefinition CompanyDefault = new("company", "Company", UserFieldType.Text)
    {
        Source = UserFieldSource.Code, Order = 10, MaxLength = 200, Registration = UserFieldRegistration.Optional,
    };
    private static readonly UserFieldDefinition Badge = new("badge", "Badge", UserFieldType.Text) { Source = UserFieldSource.Ui, Order = 20, Profile = UserFieldProfile.ReadOnly };

    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private readonly Bunit.TestDoubles.BunitAuthorizationContext _auth;

    public UserFieldsPageTests()
    {
        _auth = AddAuthorization();
        _auth.SetAuthorized("admin").SetPolicies(Security.PermissionPolicy.For(SettingsPermissions.Manage));
        UserFields.GetAdminAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldAdminDto>>(
        [
            new(FirstName, FirstName, [], false),
            new(CompanyDefault with { Label = "Firm name" }, CompanyDefault, [nameof(UserFieldDefinition.Label)], false),
            new(Badge, null, [], false),
        ]));
        _popovers = Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    [Theory]
    [InlineData("Size", "size")]
    [InlineData("Shoe size (EU)", "shoeSizeEu")]
    [InlineData("Größe der Straße", "grosseDerStrasse")]
    [InlineData("Café au lait", "cafeAuLait")]
    [InlineData("2nd car", "ndCar")]
    [InlineData("日本", "")]
    public void The_key_is_the_label_in_camel_case(string label, string key)
    {
        UserFieldDialog.KeyFrom(label).ShouldBe(key);
    }

    [Fact]
    public async Task A_new_field_suggests_its_key_until_one_is_typed()
    {
        var page = Render<UserFields>();
        var adding = page.WaitForElement("[data-testid='user-fields-add']").ClickAsync(new());
        await _dialogs.WaitForElement("[data-type='Text']").ClickAsync(new());

        _dialogs.Find("[data-field='label'] input").Input("Shoe size");
        _dialogs.Find("[data-field='key'] input").GetAttribute("value").ShouldBe("shoeSize");
        _dialogs.Find("[data-field='label'] input").Input("Shoe width");
        _dialogs.Find("[data-field='key'] input").GetAttribute("value").ShouldBe("shoeWidth");
        _dialogs.Find("[data-field='key'] input").Input("mine");
        _dialogs.Find("[data-field='label'] input").Input("Something else");
        _dialogs.Find("[data-field='key'] input").GetAttribute("value").ShouldBe("mine");
        await _dialogs.Find("[data-testid='user-field-cancel']").ClickAsync(new());
        await adding;
    }

    [Fact]
    public async Task An_existing_field_keeps_its_key_when_the_label_changes()
    {
        var page = Render<UserFields>();
        await OpenMenuAsync(page, "badge");
        var editing = ClickMenuAsync("user-field-edit");
        _dialogs.WaitForElement("[data-field='label'] input").Input("Another badge");

        _dialogs.Find("[data-field='key'] input").GetAttribute("value").ShouldBe("badge");
        await _dialogs.Find("[data-testid='user-field-cancel']").ClickAsync(new());
        await editing;
    }

    [Fact]
    public void Lists_fields_with_source_registration_and_profile()
    {
        var page = Render<UserFields>();

        page.WaitForAssertion(() => page.FindAll("[data-key]").Select(r => r.GetAttribute("data-key")).ShouldBe(["firstName", "company", "badge"]));
        page.Find("[data-key='firstName'] [data-source]").TextContent.Trim().ShouldBe("Built-in");
        var company = page.Find("[data-key='company'] [data-source]");
        company.TextContent.Trim().ShouldBe("From code");
        company.QuerySelector("svg").ShouldNotBeNull();
        page.Find("[data-key='badge'] [data-source]").TextContent.Trim().ShouldBe("Added here");
        page.Find("[data-key='firstName'] [data-registration]").TextContent.Trim().ShouldStartWith("Required");
        page.Find("[data-key='company'] [data-registration]").TextContent.Trim().ShouldBe("Optional · Personal data");
        page.Find("[data-key='badge'] [data-registration]").TextContent.Trim().ShouldBe("Not asked");
        page.Find("[data-key='badge'] [data-profile]").TextContent.Trim().ShouldBe("Read only");
        page.Find("[data-key='company']").TextContent.ShouldContain("Firm name");
        page.FindAll("[data-key='company'] [data-testid='user-field-changed']").Count.ShouldBe(1);
    }

    [Fact]
    public async Task Adding_a_field_sends_its_definition()
    {
        UserFields.CreateAsync(Arg.Any<UserFieldRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new UserFieldAdminDto(new UserFieldDefinition("size", "Size", UserFieldType.Choice), null, [], false));
        var page = Render<UserFields>();

        // the click waits for the dialog
        var adding = page.WaitForElement("[data-testid='user-fields-add']").ClickAsync(new());
        await _dialogs.WaitForElement("[data-type='Choice']").ClickAsync(new());
        _dialogs.Find("[data-field='label'] input").Input("Size");
        // a taken key shows at once
        _dialogs.Find("[data-field='key'] input").Input("badge");
        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-field='key']").TextContent.ShouldContain("already used"));
        _dialogs.Find("[data-field='key'] input").Input("size");
        var choice = _dialogs.FindAll("[data-choice] input");
        choice[0].Input("a");
        choice[1].Input("Small");
        await _dialogs.Find("[data-testid='user-field-add-choice']").ClickAsync(new());
        choice = _dialogs.FindAll("[data-choice] input");
        choice[2].Input("b");
        choice[3].Input("Large");
        await _dialogs.InvokeAsync(() => _dialogs.FindComponent<MudToggleGroup<UserFieldRegistration>>().Instance.ValueChanged.InvokeAsync(UserFieldRegistration.Required));
        await _dialogs.InvokeAsync(() => _dialogs.WaitForComponent<MudToggleGroup<UserFieldStep>>().Instance.ValueChanged.InvokeAsync(UserFieldStep.Account));
        await _dialogs.Find("[data-testid='user-field-save']").ClickAsync(new());
        await adding;

        await UserFields.Received(1).CreateAsync(Arg.Is<UserFieldRequest>(r => r.Key == "size" && r.Label == "Size" && r.Type == UserFieldType.Choice
            && r.Choices!.Select(c => c.Value).SequenceEqual(new[] { "a", "b" }) && r.Choices![1].Label == "Large"
            && r.Registration == UserFieldRegistration.Required && r.Step == UserFieldStep.Account && r.MaxLength == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_required_consent_can_be_asked_only_on_registration()
    {
        UserFields.CreateAsync(Arg.Any<UserFieldRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new UserFieldAdminDto(new UserFieldDefinition("terms", "Terms", UserFieldType.Consent), null, [], false));
        var page = Render<UserFields>();

        var adding = page.WaitForElement("[data-testid='user-fields-add']").ClickAsync(new());
        await _dialogs.WaitForElement("[data-type='Consent']").ClickAsync(new());
        _dialogs.Find("[data-field='label'] input").Input("I agree to the terms.");
        _dialogs.Find("[data-field='key'] input").Input("terms");
        _dialogs.FindAll("[data-field='askExistingUsers']").ShouldBeEmpty();
        _dialogs.Find("[data-field='required'] input").Change(true);
        _dialogs.WaitForElement("[data-field='askExistingUsers'] input").Change(false);
        await _dialogs.Find("[data-testid='user-field-save']").ClickAsync(new());
        await adding;

        await UserFields.Received(1).CreateAsync(Arg.Is<UserFieldRequest>(r => r.Key == "terms" && r.Required && !r.AskExistingUsers), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Code_fields_only_change_what_may_change()
    {
        UserFields.UpdateAsync("company", Arg.Any<UserFieldRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new UserFieldAdminDto(CompanyDefault, CompanyDefault, [], false));
        var page = Render<UserFields>();

        await OpenMenuAsync(page, "company");
        var editing = ClickMenuAsync("user-field-edit");
        var key = _dialogs.WaitForElement("[data-field='key'] input");

        key.HasAttribute("disabled").ShouldBeTrue();
        _dialogs.FindAll("[data-testid='user-field-types']").ShouldBeEmpty();
        _dialogs.Find("[data-testid='user-field-locked']").ShouldNotBeNull();
        _dialogs.Find("[data-field='maxLength'] input").HasAttribute("disabled").ShouldBeTrue();
        // the label was changed here: a dot marks it
        _dialogs.Find("[data-field='label'] [data-changed='Label']").ShouldNotBeNull();
        _dialogs.Find("[data-field='label'] input").Input("Company name");
        await _dialogs.Find("[data-testid='user-field-save']").ClickAsync(new());
        await editing;

        await UserFields.Received(1).UpdateAsync("company", Arg.Is<UserFieldRequest>(r => r.Label == "Company name" && r.Type == UserFieldType.Text && r.MaxLength == 200),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reset_shows_only_for_changed_fields()
    {
        var page = Render<UserFields>();

        await OpenMenuAsync(page, "company");
        _popovers.WaitForElement("[data-testid='user-field-reset']");
        var resetting = ClickMenuAsync("user-field-reset");
        await ConfirmAsync("Reset");
        await resetting;
        await UserFields.Received(1).ResetAsync("company", Arg.Any<CancellationToken>());

        await OpenMenuAsync(page, "firstName");
        _popovers.WaitForElement("[data-testid='user-field-edit']");
        _popovers.FindAll("[data-testid='user-field-reset']").ShouldBeEmpty();
        _popovers.FindAll("[data-testid='user-field-delete']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Dragging_reorders()
    {
        var page = Render<UserFields>();
        page.WaitForAssertion(() => page.FindAll("[data-key]").Count.ShouldBe(3));
        var badge = page.FindComponent<MudDropContainer<UserFieldAdminDto>>().Instance.Items!.Last();

        await page.InvokeAsync(() => page.FindComponent<MudDropContainer<UserFieldAdminDto>>().Instance.ItemDropped
            .InvokeAsync(new MudItemDropInfo<UserFieldAdminDto>(badge, "fields", 0)));

        await UserFields.Received(1).ReorderAsync(Arg.Is<IReadOnlyList<string>>(k => k.SequenceEqual(new[] { "badge", "firstName", "company" })), Arg.Any<CancellationToken>());
        page.FindAll("[data-key]").Select(r => r.GetAttribute("data-key")).ShouldBe(["badge", "firstName", "company"]);
    }

    [Fact]
    public async Task Deleting_archives_and_deleting_values_asks_first()
    {
        UserFields.DeleteValuesAsync("badge", Arg.Any<CancellationToken>()).Returns(3);
        var page = Render<UserFields>();

        await OpenMenuAsync(page, "badge");
        var deleting = ClickMenuAsync("user-field-delete");
        await ConfirmAsync("Delete");
        await deleting;
        await UserFields.Received(1).ArchiveAsync("badge", Arg.Any<CancellationToken>());

        UserFields.GetAdminAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldAdminDto>>([new(Badge, null, [], true)]));
        Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Type("UserField"));
        page.WaitForElement("[data-testid='user-fields-empty']");
        page.FindAll("[data-key='badge']").ShouldBeEmpty();
        await page.InvokeAsync(() => page.Find("[data-testid='user-fields-show-deleted'] input, input[data-testid='user-fields-show-deleted']").Change(true));
        page.WaitForElement("[data-testid='user-fields-archived'] [data-key='badge']");

        await OpenMenuAsync(page, "badge");
        _popovers.WaitForElement("[data-testid='user-field-restore']");
        var clearing = ClickMenuAsync("user-field-delete-values");
        var confirm = _dialogs.WaitForElement("[data-testid='user-field-delete-values-confirm']");
        confirm.HasAttribute("disabled").ShouldBeTrue();
        _dialogs.Find("[data-testid='user-field-delete-values-key'] input, input[data-testid='user-field-delete-values-key']").Input("badge");
        await _dialogs.WaitForElement("[data-testid='user-field-delete-values-confirm']:not([disabled])").ClickAsync(new());
        await clearing;

        await UserFields.Received(1).DeleteValuesAsync("badge", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_change_elsewhere_reloads()
    {
        var page = Render<UserFields>();
        page.WaitForAssertion(() => page.FindAll("[data-key]").Count.ShouldBe(3));
        UserFields.GetAdminAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldAdminDto>>([new(FirstName, FirstName, [], false)]));

        Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Type("UserField"));

        page.WaitForAssertion(() => page.FindAll("[data-key]").Count.ShouldBe(1));
        UserFields.Received(2).GetAdminAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Other_tenants_see_nothing()
    {
        _auth.SetClaims(new Claim(Security.SystemTenant.ClaimType, "false"));

        var page = Render<UserFields>();

        page.WaitForElement("[data-testid='user-fields-system-only']");
        page.FindAll("[data-key]").ShouldBeEmpty();
        page.FindAll("[data-testid='user-fields-add']").ShouldBeEmpty();
        UserFields.DidNotReceive().GetAdminAsync(Arg.Any<CancellationToken>());
    }

    private static async Task OpenMenuAsync(IRenderedComponent<UserFields> page, string key) =>
        await page.WaitForElement($"[data-testid='user-field-menu-{key}'] button").ClickAsync(new());

    // not awaited where the item opens a dialog: its task ends with the dialog
    private Task ClickMenuAsync(string testId)
    {
        var item = _popovers.WaitForElement($"[data-testid='{testId}']");
        return _popovers.InvokeAsync(() => item.ClickAsync(new()));
    }

    private async Task ConfirmAsync(string button) =>
        await _dialogs.InvokeAsync(() => _dialogs.WaitForElements("button").First(b => b.TextContent.Trim() == button).ClickAsync(new()));
}
