using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Client.Blazor.DynamicEntities.Pages.Admin;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

public sealed class SchemaEditorTests : AdminTestBase
{
    private readonly List<(DynamicSchemaDefinition Draft, uint? Token)> _drafts = [];
    private bool _cosmetic;

    public SchemaEditorTests()
    {
        SchemaJobs.Interval = TimeSpan.FromMilliseconds(20);
        // the server: a draft that needs a version stays a draft, a cosmetic one is the current version at once
        Api.SaveDraftAsync(default!, default!, default, default).ReturnsForAnyArgs(call =>
        {
            var draft = call.ArgAt<DynamicSchemaDefinition>(1);
            _drafts.Add((draft, call.ArgAt<uint?>(2)));
            var schema = Detail.Schema with { Draft = _cosmetic ? null : draft, ConcurrencyToken = Detail.Schema.ConcurrencyToken + 1 };
            Detail = Detail with { Schema = schema, Versions = _cosmetic ? [Detail.Versions[0] with { Definition = draft }] : Detail.Versions };
            return schema;
        });
    }

    private IRenderedComponent<SchemaEditor> Editor()
    {
        var page = Render<SchemaEditor>(p => p.Add(e => e.Key, "Move"));
        page.WaitForAssertion(() => page.Find("[data-testid='schema-tabs']"));
        return page;
    }

    private static string? State(IRenderedComponent<SchemaEditor> page) => page.Find("[data-testid='schema-state']").GetAttribute("data-state");

    private static string[] Cards(IRenderedComponent<SchemaEditor> page, string group) =>
        [.. page.Find($"[data-group='{group}']").QuerySelectorAll("[data-property]").Select(c => c.GetAttribute("data-property")!)];

    private static Task DropAsync(IRenderedComponent<SchemaEditor> page, string property, string group, int index)
    {
        var board = page.FindComponent<MudDropContainer<DynamicPropertyDefinition>>().Instance;
        return page.InvokeAsync(() => board.ItemDropped.InvokeAsync(new MudItemDropInfo<DynamicPropertyDefinition>(board.Items!.Single(p => p.Name == property), group, index)));
    }

    [Fact]
    public void The_properties_show_as_cards_in_their_groups_and_nothing_to_publish()
    {
        var page = Editor();

        Cards(page, "General").ShouldBe(["Number", "Volume"]);
        Cards(page, "Dates").ShouldBe(["Day", "Due"]);
        page.Find("[data-property='Number']").TextContent.ShouldContain("Required");
        State(page).ShouldBe("clean");
        page.Find("[data-testid='schema-state']").TextContent.ShouldContain("No changes");
        page.FindAll("[data-testid='schema-publish']").ShouldBeEmpty();
        page.Find("[data-testid='schema-records']").GetAttribute("href").ShouldBe("/data/Moves");
    }

    [Fact]
    public async Task Dropping_a_property_on_another_group_saves_the_draft_with_its_new_group_and_order()
    {
        var page = Editor();

        await DropAsync(page, "Volume", "Dates", 0);

        var (draft, token) = _drafts.ShouldHaveSingleItem();
        token.ShouldBe(5u);
        draft.Properties.OrderBy(p => p.Group).ThenBy(p => p.Order).Select(p => (p.Name, p.Group, p.Order)).ShouldBe(
            [("Volume", "Dates", 0), ("Day", "Dates", 1), ("Due", "Dates", 2), ("Number", "General", 0)]);
        // the board shows what was saved, and the next save sends the token of the answer
        page.WaitForAssertion(() => Cards(page, "Dates").ShouldBe(["Volume", "Day", "Due"]));
        await DropAsync(page, "Due", "Dates", 0);
        _drafts[1].Token.ShouldBe(6u);
        page.WaitForAssertion(() => Cards(page, "Dates").ShouldBe(["Due", "Volume", "Day"]));
    }

    [Fact]
    public async Task A_cosmetic_edit_says_it_is_live_and_a_change_of_meaning_asks_for_a_publish()
    {
        var page = Editor();

        _cosmetic = true;
        await DropAsync(page, "Volume", "General", 0);

        page.WaitForAssertion(() => State(page).ShouldBe("cosmetic"));
        page.Find("[data-testid='schema-state']").TextContent.ShouldContain("Cosmetic changes are live.");
        page.FindAll("[data-testid='schema-publish']").ShouldBeEmpty();
        Cards(page, "General").ShouldBe(["Volume", "Number"]);

        _cosmetic = false;
        await DropAsync(page, "Volume", "Dates", 0);

        page.WaitForAssertion(() => State(page).ShouldBe("draft"));
        page.Find("[data-testid='schema-state']").TextContent.ShouldContain("The draft has changes that need a publish.");
        page.Find("[data-testid='schema-publish']");
        page.Find("[data-testid='schema-discard']");
    }

    [Fact]
    public async Task A_draft_changed_by_another_admin_shows_a_notice_and_reloads()
    {
        var page = Editor();

        // someone else: a new property in the draft
        var theirs = Definition(Schemas.Property(9, "Weight", DynamicPropertyType.Number) with { Group = "General", Order = 2 });
        Detail = Detail with { Schema = Detail.Schema with { Draft = theirs, ConcurrencyToken = 9 } };
        Realtime.Push(DynamicEntitiesTopics.Schemas);

        page.WaitForAssertion(() => Cards(page, "General").ShouldBe(["Number", "Volume", "Weight"]));
        State(page).ShouldBe("draft");
        Snackbar.ShownSnackbars.ShouldContain(s => s.Message!.ToString() == "Another administrator changed this schema. It was loaded again.");

        // the next save goes on from what they saved
        await DropAsync(page, "Weight", "Dates", 0);
        _drafts.ShouldHaveSingleItem().Token.ShouldBe(9u);

        // a signal about another schema, or about what this page saved itself, is no notice
        var notices = Snackbar.ShownSnackbars.Count();
        Realtime.Push(DynamicEntitiesTopics.Schemas);
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);
        Snackbar.ShownSnackbars.Count().ShouldBe(notices);
    }

    [Fact]
    public async Task A_save_that_meets_another_admins_change_is_told_and_nothing_is_overwritten()
    {
        var page = Editor();
        Api.SaveDraftAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new ApiException(409, "concurrency.conflict", null, "concurrency.conflict"));

        await DropAsync(page, "Volume", "Dates", 0);

        page.WaitForAssertion(() => page.Find("[data-testid='schema-conflict']").TextContent.ShouldContain("Another administrator changed this schema in the meantime. Reload it and repeat your change."));
        page.Markup.ShouldNotContain("concurrency.conflict");
        // the board waits for the reload: no second save over their change
        page.FindComponent<GroupBoard>().Instance.Disabled.ShouldBeTrue();

        Detail = Detail with { Schema = Detail.Schema with { Draft = Definition(Schemas.Property(9, "Weight", DynamicPropertyType.Number) with { Group = "Dates", Order = 2 }), ConcurrencyToken = 9 } };
        await page.Find("[data-testid='schema-reload']").ClickAsync(new());

        page.WaitForAssertion(() => page.FindAll("[data-testid='schema-conflict']").ShouldBeEmpty());
        Cards(page, "Dates").ShouldBe(["Day", "Due", "Weight"]);
        page.FindComponent<GroupBoard>().Instance.Disabled.ShouldBeFalse();
    }

    [Fact]
    public async Task Removing_a_group_with_properties_asks_for_their_new_group()
    {
        var definition = Definition();
        var shown = await OpenAsync(() => GroupDialog.ShowAsync(DialogService, L, definition,
            definition.Groups[1], remove: true), "schema-group-dialog");

        // the other group and "without group" are offered
        Dialogs.Find("[data-testid='schema-group-target']");
        await Dialogs.InvokeAsync(() => Dialogs.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("General"));
        await Dialogs.Find("[data-testid='schema-group-apply']").ClickAsync(new());

        var changed = (await Done(shown)).ShouldNotBeNull();
        changed.Groups.Select(g => g.Name).ShouldBe(["General"]);
        changed.Properties.OrderBy(p => p.Order).Select(p => (p.Name, p.Group, p.Order)).ShouldBe([("Number", "General", 0), ("Volume", "General", 1), ("Day", "General", 2), ("Due", "General", 3)]);

        // outside the groups, and a group moved up
        GroupBoard.RemoveGroup(definition, "Dates", null).Properties.Where(p => p.Group is null).Select(p => (p.Name, p.Order)).ShouldBe([("Day", 0), ("Due", 1)]);
        GroupBoard.MoveGroup(definition, "Dates", -1).Groups.OrderBy(g => g.Order).Select(g => g.Name).ShouldBe(["Dates", "General"]);
    }

    [Fact]
    public async Task A_group_is_added_with_a_name_no_other_has()
    {
        var definition = Definition();
        var shown = await OpenAsync(() => GroupDialog.ShowAsync(DialogService, L, definition, null),
            "schema-group-dialog");
        var name = () => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Name").Instance;

        await Dialogs.InvokeAsync(() => name().ValueChanged.InvokeAsync("dates"));
        Dialogs.Markup.ShouldContain("Another group has this name.");
        Dialogs.Find("[data-testid='schema-group-apply']").HasAttribute("disabled").ShouldBeTrue();

        await Dialogs.InvokeAsync(() => name().ValueChanged.InvokeAsync("Prices"));
        await Dialogs.InvokeAsync(() => Dialogs.FindComponent<LanguageTexts>().Instance.ValueChanged.InvokeAsync(new Dictionary<string, string> { ["en"] = "Prices and costs" }));
        await Dialogs.Find("[data-testid='schema-group-apply']").ClickAsync(new());

        var added = (await Done(shown)).ShouldNotBeNull().Groups[^1];
        (added.Name, added.Order, added.Titles["en"]).ShouldBe(("Prices", 2, "Prices and costs"));
    }

    [Fact]
    public async Task A_new_property_is_saved_into_the_draft_and_a_refusal_stays_in_its_dialog()
    {
        var page = Editor();
        _ = page.Find("[data-group='Dates'] [data-testid='schema-add-property']").ClickAsync(new());
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='schema-property-dialog']"));
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Name").Instance.ValueChanged.InvokeAsync("Weight"));

        Api.SaveDraftAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new ApiException(400, "dynamic.name_taken", new Dictionary<string, string[]> { ["Weight"] = ["The name is taken already."] }));
        await Dialogs.Find("[data-testid='schema-property-save']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-field='name']").TextContent.ShouldContain("The name is taken already."));
        Snackbar.ShownSnackbars.ShouldBeEmpty();

        Api.SaveDraftAsync(default!, default!, default, default).ReturnsForAnyArgs(call => Detail.Schema with { Draft = call.ArgAt<DynamicSchemaDefinition>(1), ConcurrencyToken = 6 });
        await Dialogs.Find("[data-testid='schema-property-save']").ClickAsync(new());

        page.WaitForAssertion(() => Cards(page, "Dates").ShouldBe(["Day", "Due", "Weight"]));
        Dialogs.FindAll("[data-testid='schema-property-dialog']").ShouldBeEmpty();
        State(page).ShouldBe("draft");
    }

    [Fact]
    public async Task Publish_shows_the_preview_first_and_the_page_follows_the_new_version()
    {
        Detail = Detail with { Schema = Detail.Schema with { Draft = Definition(Schemas.Property(9, "Weight", DynamicPropertyType.Number)) } };
        Api.PreviewPublishAsync("Move", Arg.Any<CancellationToken>()).Returns(new PublishPreviewDto(new DynamicDiff([new(DynamicChangeKind.Added, Schemas.Id(9), "Weight", null, null, false)]), ["Weight"], [], 3, []));
        Api.PublishAsync(default!, default!, default, default).ReturnsForAnyArgs(_ =>
        {
            var version = new DynamicSchemaVersionDto(2, Detail.Schema.Draft!, DateTimeOffset.UtcNow, null, null);
            Detail = Detail with { Schema = Detail.Schema with { Draft = null, CurrentVersion = 2, ConcurrencyToken = 6 }, Versions = [.. Detail.Versions, version] };
            // the signal of the publish reaches the page before the answer does
            Realtime.Push(DynamicEntitiesTopics.Schemas);
            return version;
        });
        var page = Editor();
        State(page).ShouldBe("draft");

        _ = page.Find("[data-testid='schema-publish']").ClickAsync(new());
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-change='Added']"));
        await Api.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default, default);
        await Dialogs.Find("[data-testid='schema-publish-confirm']").ClickAsync(new());

        page.WaitForAssertion(() => State(page).ShouldBe("clean"));
        await Api.Received(1).PublishAsync("Move", Arg.Any<PublishSchemaRequest>(), 5u, Arg.Any<CancellationToken>());
        // the versions tab counts the new one
        page.Find("[data-testid='schema-tabs']").TextContent.ShouldContain("2");
        Snackbar.ShownSnackbars.ShouldContain(s => s.Message!.ToString() == "Published");
        // found in the browser: the page took its own publish for the change of another administrator
        Snackbar.ShownSnackbars.ShouldNotContain(s => s.Message!.ToString()!.StartsWith("Another administrator"));
    }

    [Fact]
    public void An_archived_schema_is_shown_and_cannot_be_changed_until_it_is_restored()
    {
        Detail = Detail with { Schema = Detail.Schema with { ArchivedAt = DateTimeOffset.UtcNow } };
        Api.RestoreAsync(default!, default, default).ReturnsForAnyArgs(_ =>
        {
            Detail = Detail with { Schema = Detail.Schema with { ArchivedAt = null, ConcurrencyToken = 6 } };
            return Detail.Schema;
        });

        var page = Editor();

        page.Find("[data-testid='schema-archived']");
        page.FindAll("[data-testid='schema-state']").ShouldBeEmpty();
        page.FindComponent<GroupBoard>().Instance.Disabled.ShouldBeTrue();
        page.FindAll("[data-testid='schema-add-property'],[data-testid='schema-add-group'],[data-testid='schema-property-remove']").ShouldBeEmpty();

        page.Find("[data-testid='schema-restore']").Click();

        page.WaitForAssertion(() => page.Find("[data-testid='schema-state']"));
        page.FindComponent<GroupBoard>().Instance.Disabled.ShouldBeFalse();
    }

    [Fact]
    public void A_schema_that_does_not_exist_says_so()
    {
        Api.GetSchemaAsync("Nothing", Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(404, "dynamic.schema_not_found", null, "There is no such schema."));

        var page = Render<SchemaEditor>(p => p.Add(e => e.Key, "Nothing"));

        page.WaitForAssertion(() => page.Find("[data-testid='schema-missing']").TextContent.ShouldContain("There is no such schema."));
    }

    [Fact]
    public void The_jobs_follow_their_status_also_back_to_queued()
    {
        var job = new DynamicSchemaJobDto(Guid.NewGuid(), DynamicSchemaJobKind.Convert, "Move", DynamicSchemaJobStatus.Running, 10, 4, 0, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null);
        Jobs.Add(job);
        var jobs = Render<SchemaJobs>(p => p.Add(j => j.Key, "Move"));
        var status = () => jobs.Find("[data-job]").GetAttribute("data-status");
        jobs.WaitForAssertion(() => status().ShouldBe("Running"));
        jobs.Find("[data-job]").TextContent.ShouldContain("4 / 10");

        // the sweep queued it again: no one-way order
        Jobs[0] = job with { Status = DynamicSchemaJobStatus.Queued, Processed = 0, StartedAt = null };
        jobs.WaitForAssertion(() => status().ShouldBe("Queued"));

        Jobs[0] = job with { Status = DynamicSchemaJobStatus.Completed, Processed = 10, Failed = 2, FinishedAt = DateTimeOffset.UtcNow };
        jobs.WaitForAssertion(() => status().ShouldBe("Completed"));
        jobs.Find("[data-job]").TextContent.ShouldContain("2 not converted");

        // finished: the list stops asking
        var calls = Api.ReceivedCalls().Count();
        Thread.Sleep(150);
        Api.ReceivedCalls().Count().ShouldBe(calls);
        Jobs.Clear();
        Render<SchemaJobs>(p => p.Add(j => j.Key, "Move")).WaitForAssertion(() => Render<SchemaJobs>(p => p.Add(j => j.Key, "Move")).Find("[data-testid='schema-jobs-empty']"));
    }
}
