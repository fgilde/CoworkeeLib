using Bunit;
using Coworkee.Client.Blazor.Components.Users;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class UserFieldInputsTests : ClientTestBase
{
    private static readonly UserFieldDefinition Terms = new("terms", "I accept the [terms]", UserFieldType.Consent)
    {
        Required = true, Link = "https://acme.test/terms", Version = 2, Source = UserFieldSource.Code,
    };

    private readonly IRenderedComponent<MudBlazor.MudPopoverProvider> _popovers;

    public UserFieldInputsTests() => _popovers = Render<MudBlazor.MudPopoverProvider>();

    [Fact]
    public async Task Renders_an_input_per_type()
    {
        UserFieldDefinition[] fields =
        [
            new("company", "Company", UserFieldType.Text) { MaxLength = 200 },
            new("notes", "Notes", UserFieldType.MultilineText),
            new("employees", "Employees", UserFieldType.Number) { Min = 1, Max = 500 },
            new("founded", "Founded", UserFieldType.Date),
            new("newsletter", "Newsletter", UserFieldType.Boolean),
            new("size", "Size", UserFieldType.Choice) { Choices = [new("s", "Small"), new("l", "Large")] },
            new("home", "Home country", UserFieldType.Country),
            new("mobile", "Mobile", UserFieldType.Phone),
            new("billing", "Billing address", UserFieldType.Email),
            new("site", "Web site", UserFieldType.Url),
            Terms,
        ];

        var inputs = Render<UserFieldInputs>(p => p.Add(i => i.Fields, fields).Add(i => i.Editor, UserFieldEditor.Self));

        inputs.FindAll("[data-field]").Select(f => f.GetAttribute("data-field")).ShouldBe(fields.Select(f => f.Key));
        var employees = inputs.Find("[data-field='employees'] input");
        (employees.GetAttribute("min"), employees.GetAttribute("max")).ShouldBe(("1", "500"));
        inputs.Find("[data-field='notes'] textarea").ShouldNotBeNull();
        inputs.Find("[data-field='mobile'] input").GetAttribute("type").ShouldBe("tel");
        inputs.Find("[data-field='billing'] input").GetAttribute("type").ShouldBe("email");
        inputs.Find("[data-field='site'] input").GetAttribute("type").ShouldBe("url");
        inputs.Find("[data-field='company'] input").GetAttribute("maxlength").ShouldBe("200");
        inputs.Find("[data-field='terms'] [data-testid='consent-link']").GetAttribute("href").ShouldBe("https://acme.test/terms");

        var size = inputs.FindComponent<MudBlazor.MudSelect<string>>();
        await inputs.InvokeAsync(size.Instance.OpenMenu);
        _popovers.WaitForAssertion(() => _popovers.FindAll(".mud-list-item").Select(i => i.TextContent.Trim()).ShouldBe(["Small", "Large"]));
    }

    [Fact]
    public async Task Self_ticks_consents_and_admins_only_see_them()
    {
        string? value = null;
        var mine = Render<UserFieldInputs>(p => p.Add(i => i.Fields, [Terms]).Add(i => i.Editor, UserFieldEditor.Self)
            .Add(i => i.ValueChanged, v => value = v));

        await mine.Find("[data-field='terms'] input[type='checkbox']").ChangeAsync(new() { Value = true });

        UserFieldValues.Parse(value)["terms"]!.GetValue<bool>().ShouldBeTrue();

        var stored = new System.Text.Json.Nodes.JsonObject { ["terms"] = UserFieldValues.Stamp(true, 2, new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero)) };
        var admin = Render<UserFieldInputs>(p => p.Add(i => i.Fields, [Terms]).Add(i => i.Editor, UserFieldEditor.Admin).Add(i => i.Value, stored.ToJsonString()));

        admin.FindAll("input[type='checkbox']").ShouldBeEmpty();
        admin.Find("[data-testid='consent-status']").TextContent.ShouldContain("Accepted on");
        admin.Find("[data-testid='consent-status']").TextContent.ShouldContain("(version 2)");

        // accepted in the current version: the user cannot withdraw a required consent on the profile
        var accepted = Render<UserFieldInputs>(p => p.Add(i => i.Fields, [Terms]).Add(i => i.Editor, UserFieldEditor.Self).Add(i => i.Value, stored.ToJsonString()));
        accepted.Find("[data-field='terms'] input[type='checkbox']").HasAttribute("disabled").ShouldBeTrue();
        accepted.Markup.ShouldContain("Required to use the app");
    }

    [Fact]
    public async Task Read_only_and_errors_follow_the_rules()
    {
        UserFieldDefinition[] fields =
        [
            new("company", "Company", UserFieldType.Text) { MaxLength = 5 },
            new("badge", "Badge", UserFieldType.Text) { Profile = UserFieldProfile.ReadOnly },
        ];
        var inputs = Render<UserFieldInputs>(p => p.Add(i => i.Fields, fields).Add(i => i.Editor, UserFieldEditor.Self));

        inputs.Find("[data-field='badge'] input").HasAttribute("disabled").ShouldBeTrue();
        inputs.Find("[data-field='company'] input").HasAttribute("disabled").ShouldBeFalse();
        await inputs.Find("[data-field='company'] input").InputAsync(new() { Value = "Acme Corporation" });

        inputs.WaitForAssertion(() => inputs.Find("[data-field='company']").TextContent.ShouldContain("Company has at most 5 characters."));
        (await inputs.InvokeAsync(inputs.Instance.Validate)).ShouldBeFalse();

        var readOnly = Render<UserFieldInputs>(p => p.Add(i => i.Fields, fields).Add(i => i.ReadOnly, true));
        readOnly.FindAll("input").ShouldAllBe(i => i.HasAttribute("disabled"));
    }

    [Fact]
    public void A_definition_change_elsewhere_reloads()
    {
        var reloads = 0;
        var inputs = Render<UserFieldInputs>(p => p.Add(i => i.Fields, [new UserFieldDefinition("company", "Company", UserFieldType.Text)])
            .Add(i => i.DefinitionsChanged, () => reloads++));
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        inputs.WaitForAssertion(() => realtime.Invocations.ShouldContain((Contracts.Realtime.RealtimeHubMethods.Subscribe, SettingTopics.Global)));

        realtime.Push(SettingTopics.Global);

        inputs.WaitForAssertion(() => reloads.ShouldBe(1));
    }
}
