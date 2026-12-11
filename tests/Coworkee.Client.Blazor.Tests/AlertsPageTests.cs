using Bunit;
using Coworkee.Client.Blazor.Alerts;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The alerts page (open alerts, rules, history) and the rule editor with its live preview.</summary>
public sealed class AlertsPageTests : ClientTestBase
{
    private static readonly Guid RuleId = Guid.CreateVersion7();
    private static readonly Guid AlertId = Guid.CreateVersion7();
    private static readonly Guid Acknowledger = Guid.CreateVersion7();
    private readonly IAlertsApi _alerts = Substitute.For<IAlertsApi>();
    private IRenderedComponent<MudDialogProvider> _dialogs = null!;

    public AlertsPageTests()
    {
        Services.AddSingleton(_alerts);
        Services.AddSingleton(Substitute.For<Webhooks.IWebhooksApi>());
        _alerts.GetRulesAsync(default).ReturnsForAnyArgs([Rule()]);
        _alerts.GetOccurrencesAsync(true, null, 200, default).ReturnsForAnyArgs(call => call.ArgAt<bool>(0)
            ? [Occurrence(AlertId, "S-1001", null)]
            : [Occurrence(Guid.CreateVersion7(), "S-0999", Acknowledger) with { ClearedAt = DateTimeOffset.UtcNow }]);
        _alerts.GetSetsAsync(default).ReturnsForAnyArgs(["Shipments"]);
        _alerts.GetFieldsAsync(default!, default, default).ReturnsForAnyArgs([
            new DataFilterFieldDto("Number", QueryFieldType.Text, true, false, null, false),
            new DataFilterFieldDto("Eta", QueryFieldType.DateTime, true, false, null, false),
            new DataFilterFieldDto("Ata", QueryFieldType.DateTime, true, false, null, false),
            new DataFilterFieldDto("Weight", QueryFieldType.Number, false, false, null, false),
        ]);
        _alerts.PreviewAsync(default!, default).ReturnsForAnyArgs(new AlertPreviewDto(12, [new AlertPreviewRowDto(Guid.CreateVersion7(), "S-1001", "2026-12-01 10:00 UTC")]));
        _alerts.AcknowledgeAsync(default!, default).ReturnsForAnyArgs(1);
        Api.GetUserNamesAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, string> { [Acknowledger] = "Ada Admin" });
        Api.GetRolesAsync(default).ReturnsForAnyArgs([]);
    }

    // authorization first: the providers are the first render
    private void Allow(params string[] permissions)
    {
        AddAuthorization().SetAuthorized("Ada").SetPolicies([.. permissions.Select(PermissionPolicy.For)]);
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    [Fact]
    public void Open_alerts_say_why_and_the_history_who_acknowledged()
    {
        Allow(AlertPermissions.View);
        var page = Render<Pages.Admin.Alerts>();

        page.WaitForAssertion(() => page.Find($"[data-testid='why-{AlertId}']").TextContent.ShouldBe("Eta was due on 2026-12-01 10:00 UTC"));
        page.Find("[data-testid='open-alerts']").TextContent.ShouldContain("S-1001");
        page.Find("[data-testid='open-alerts']").TextContent.ShouldContain("Warning");
        page.Find("[data-testid='alert-history']").TextContent.ShouldContain("Ada Admin");
    }

    [Fact]
    public async Task Acknowledging_sends_the_alert_and_reloads()
    {
        Allow(AlertPermissions.View);
        var page = Render<Pages.Admin.Alerts>();

        await page.WaitForElement($"[data-testid='acknowledge-{AlertId}']").ClickAsync(new MouseEventArgs());

        await _alerts.Received(1).AcknowledgeAsync(Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { AlertId })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => _alerts.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IAlertsApi.GetRulesAsync)).ShouldBe(2));
    }

    [Fact]
    public void Rules_show_their_condition_and_only_managers_change_them()
    {
        Allow(AlertPermissions.View);
        var page = Render<Pages.Admin.Alerts>();

        page.WaitForAssertion(() => page.Find("[data-testid='condition-Arrival overdue']").TextContent.ShouldBe("Eta overdue by 24 h while Ata is empty"));
        page.FindAll("[data-testid='create-alert-rule']").ShouldBeEmpty();
        page.FindAll("[data-testid='edit-Arrival overdue']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Managers_check_switch_and_delete_rules()
    {
        Allow(AlertPermissions.View, AlertPermissions.Manage);
        var page = Render<Pages.Admin.Alerts>();

        await page.WaitForElement("[data-testid='run-Arrival overdue']").ClickAsync(new MouseEventArgs());
        await _alerts.Received(1).RunAsync(RuleId, Arg.Any<CancellationToken>());

        await page.InvokeAsync(() => page.FindComponent<MudSwitch<bool>>().Instance.ValueChanged.InvokeAsync(false));
        await _alerts.Received(1).UpdateAsync(RuleId, Arg.Is<AlertRuleRequest>(r => !r.IsActive && r.Name == "Arrival overdue"), Arg.Any<CancellationToken>());

        var deleting = page.Find("[data-testid='delete-Arrival overdue']").ClickAsync(new MouseEventArgs());
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Delete").ShouldBeTrue());
        await _dialogs.InvokeAsync(() => _dialogs.FindAll("button").Last(b => b.TextContent.Trim() == "Delete").ClickAsync(new MouseEventArgs()));
        await deleting;
        await _alerts.Received(1).DeleteAsync(RuleId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_change_elsewhere_reloads_every_list()
    {
        Allow(AlertPermissions.View);
        var page = Render<Pages.Admin.Alerts>();
        page.WaitForAssertion(() => page.Find($"[data-testid='why-{AlertId}']"));
        _alerts.GetOccurrencesAsync(true, null, 200, default).ReturnsForAnyArgs(call => call.ArgAt<bool>(0) ? [] : []);

        Services.GetRequiredService<FakeRealtimeConnection>().Push("type:AlertOccurrence");

        page.WaitForAssertion(() => page.Find("[data-testid='open-alerts']").TextContent.ShouldContain("No open alerts."));
    }

    [Fact]
    public async Task The_editor_previews_while_editing_and_saves_the_rule()
    {
        Allow(AlertPermissions.View, AlertPermissions.Manage);
        var page = Render<Pages.Admin.Alerts>();
        var creating = page.WaitForElement("[data-testid='create-alert-rule']").ClickAsync(new MouseEventArgs());
        _dialogs.WaitForElement("[data-testid='alert-rule-dialog']");
        var dialog = _dialogs.FindComponent<Pages.Admin.AlertRuleDialog>();
        dialog.Instance.PreviewDelay = TimeSpan.Zero;

        await _dialogs.Find("input[data-testid='alert-name']").ChangeAsync(new ChangeEventArgs { Value = "ETA overdue" });
        await dialog.InvokeAsync(() => CallAsync(dialog, "SetChangedAsync", "Shipments"));
        await dialog.InvokeAsync(() => typeof(Pages.Admin.AlertRuleDialog).GetMethod("ConditionChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(dialog.Instance, [AlertCondition.Overdue]));
        await dialog.InvokeAsync(() => Set(dialog, "_dateField", "Eta"));
        await dialog.InvokeAsync(() => Set(dialog, "_emptyField", "Ata"));
        await dialog.InvokeAsync(() => Set(dialog, "_periodAmount", 2));

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='alert-preview-count']").TextContent.ShouldBe("12"));
        _dialogs.Find("[data-testid='alert-preview-rows']").TextContent.ShouldContain("S-1001");
        _dialogs.Markup.ShouldContain("and 11 more");
        await _alerts.Received().PreviewAsync(Arg.Is<AlertRuleRequest>(r => r.Condition == AlertCondition.Overdue && r.DateField == "Eta"), Arg.Any<CancellationToken>());

        await _dialogs.InvokeAsync(() => _dialogs.Find("[data-testid='alert-save']").ClickAsync(new MouseEventArgs()));
        await _alerts.Received(1).CreateAsync(Arg.Is<AlertRuleRequest>(r => r.Name == "ETA overdue" && r.EntitySet == "Shipments" && r.Condition == AlertCondition.Overdue
            && r.DateField == "Eta" && r.EmptyField == "Ata" && r.Period == TimeSpan.FromDays(2) && r.Amount == null), Arg.Any<CancellationToken>());
        await creating;
    }

    [Fact]
    public async Task A_preview_problem_shows_instead_of_rows()
    {
        Allow(AlertPermissions.View, AlertPermissions.Manage);
        _alerts.PreviewAsync(default!, default).ReturnsForAnyArgs(new AlertPreviewDto(0, [], "The owner of the rule may not read Shipments."));
        var page = Render<Pages.Admin.Alerts>();

        var editing = page.WaitForElement("[data-testid='edit-Arrival overdue']").ClickAsync(new MouseEventArgs());
        _dialogs.WaitForElement("[data-testid='alert-rule-dialog']");

        _dialogs.WaitForAssertion(() => _dialogs.Find("[data-testid='alert-preview-problem']").TextContent.ShouldContain("may not read Shipments"), TimeSpan.FromSeconds(5));
        _dialogs.Find("input[data-testid='alert-name']").GetAttribute("value").ShouldBe("Arrival overdue");
        editing.IsCompleted.ShouldBeFalse();
    }

    private static void Set(IRenderedComponent<Pages.Admin.AlertRuleDialog> dialog, string field, object value)
    {
        typeof(Pages.Admin.AlertRuleDialog).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(dialog.Instance, value);
        typeof(Pages.Admin.AlertRuleDialog).GetMethod("Changed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(dialog.Instance, null);
    }

    private static Task CallAsync(IRenderedComponent<Pages.Admin.AlertRuleDialog> dialog, string method, object value) =>
        (Task)typeof(Pages.Admin.AlertRuleDialog).GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(dialog.Instance, [value])!;

    private static AlertRuleDto Rule() => new(RuleId,
        new AlertRuleRequest("Arrival overdue", "Shipments", null, AlertCondition.Overdue, "Eta", "Ata", TimeSpan.FromDays(1), RecipientRoles: ["Dispatcher"]),
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(-3), DateTimeOffset.UtcNow.AddMinutes(12), 1, false, null, 1);

    private static AlertOccurrenceDto Occurrence(Guid id, string label, Guid? acknowledgedBy) => new(id, RuleId, "Arrival overdue", AlertSeverity.Warning, AlertCondition.Overdue,
        "Shipments", Guid.CreateVersion7(), label, "Eta", "2026-12-01 10:00 UTC", null, DateTimeOffset.UtcNow.AddHours(-2), null, acknowledgedBy,
        acknowledgedBy is null ? null : DateTimeOffset.UtcNow);
}
