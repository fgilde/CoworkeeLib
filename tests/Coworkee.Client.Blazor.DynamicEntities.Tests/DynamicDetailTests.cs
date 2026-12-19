using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.DynamicEntities.Pages;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

/// <summary>The page of a customer: contacts belong to it, moves refer to it.</summary>
public sealed class DynamicDetailTests : DynamicTestBase
{
    private static readonly Guid Id = Guid.Parse("6f1b7c1e-3a59-4c43-9d55-0d7c3f0c2a11");
    private static readonly Guid Contact = Guid.Parse("7a1b7c1e-3a59-4c43-9d55-0d7c3f0c2a12");

    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private string _name = "Acme";
    private int _contacts = 3;

    private readonly Coworkee.Client.Blazor.History.IEntityHistoryApi _historyApi = Substitute.For<Coworkee.Client.Blazor.History.IEntityHistoryApi>();
    private readonly Coworkee.Client.Blazor.Attachments.IAttachmentsApi _attachmentsApi = Substitute.For<Coworkee.Client.Blazor.Attachments.IAttachmentsApi>();

    public DynamicDetailTests()
    {
        Services.AddSingleton(_historyApi);
        Services.AddSingleton(_attachmentsApi);
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
        Described[1] = Schemas.CustomerSchema() with { ReferredBy = [new("Moves", "Customer", false), new("Contacts", "Customer", true)] };
        Described.Add(Schemas.Contact());
        Granted.UnionWith([DynamicEntitiesPermissions.Edit("Customer"), DynamicEntitiesPermissions.Delete("Customer"), DynamicEntitiesPermissions.Create("Customer")]);
        Grant();
        Api.GetRecordAsync("Customers", Id, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(Customer()));
        Api.GetRelatedAsync("Customers", Id, Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<RelatedSetDto>>([new("Contacts", "Customer", true, _contacts), new("Moves", "Customer", false, 0)]));
        Api.LookupAsync(default!, default, default, default, default).ReturnsForAnyArgs([new ReferenceTitleDto(Id, "Acme")]);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private ISnackbar Snackbar => Services.GetRequiredService<ISnackbar>();

    private int RecordCalls => Api.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(Api.GetRecordAsync));

    private DynamicRecordDto Customer(int version = 1, bool? behind = null) => new(Id, version, 7, _name, null, new Dictionary<string, JsonElement> { ["Name"] = JsonSerializer.SerializeToElement(_name) }, [],
        new Dictionary<string, int> { ["Contact"] = 1 }, behind ?? version < Described[1].CurrentVersion);

    private IRenderedComponent<DynamicDetail> Page(string set = "Customers", Guid? id = null)
    {
        var page = Render<DynamicDetail>(p => p.Add(d => d.Set, set).Add(d => d.Id, id ?? Id));
        page.WaitForAssertion(() => page.FindAll(".mud-progress-linear").ShouldBeEmpty());
        return page;
    }

    private static string[] Tabs(IRenderedComponent<DynamicDetail> page) => [.. page.FindAll(".mud-tab").Select(t => t.TextContent.Trim())];

    private static Task ShowAsync(IRenderedComponent<DynamicDetail> page, int tab) => page.InvokeAsync(() => page.FindComponent<MudTabs>().Instance.ActivatePanelAsync(tab));

    [Fact]
    public void The_record_shows_with_its_title_version_values_and_a_tab_per_set_that_belongs_or_refers_to_it()
    {
        var page = Page();

        page.Find("[data-testid='record-title']").TextContent.ShouldBe("Acme");
        page.Find("[data-testid='record-version']").TextContent.Trim().ShouldBe("Version 1");
        page.Find("[data-testid='back']").GetAttribute("href").ShouldBe("/data/Customers");
        // what belongs to it first, then who refers to it (with the property that does); the number of records on the tab
        Tabs(page).ShouldBe(["Details", "Contacts3", "Moves (Customer)"]);
        // the values as the edit dialog shows them, none to change
        var name = page.FindComponents<DynamicField>().ShouldHaveSingleItem();
        (name.Instance.Name, name.Instance.Value, name.Instance.ReadOnly).ShouldBe(("Name", "Acme", true));
        // nobody above it, on the current version
        page.FindAll("[data-testid='record-owner']").ShouldBeEmpty();
        page.FindAll("[data-testid='record-raise']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_child_tab_lists_only_what_belongs_to_the_record_and_a_new_one_gets_the_owner_and_its_pinned_version()
    {
        var page = Page();

        await ShowAsync(page, 1);

        page.WaitForAssertion(() => OData.Queries.Last(q => q.Set == "Contacts").Query.Filter.ShouldBe($"OwnerId eq {Id}"));
        var table = page.FindComponent<DynamicTable>().Instance;
        (table.OwnerId, table.NewVersion).ShouldBe((Id, 1));
        // the open tab is in the address
        Nav.Uri.ShouldEndWith("?tab=contacts.customer");

        // who refers to it without belonging to it: by the key of the reference
        await ShowAsync(page, 2);
        page.WaitForAssertion(() => OData.Queries.Last(q => q.Set == "Moves").Query.Filter.ShouldBe($"CustomerId eq {Id}"));
        page.FindComponent<DynamicTable>().Instance.OwnerId.ShouldBeNull();

        await ShowAsync(page, 0);
        Nav.Uri.ShouldNotContain("tab=");
    }

    [Fact]
    public void The_tab_of_the_address_is_open()
    {
        Nav.NavigateTo("/data/Customers/" + Id + "?tab=contacts.customer");

        var page = Page();

        page.WaitForAssertion(() => page.FindComponent<DynamicTable>().Instance.Set.ShouldBe("Contacts"));
    }

    [Fact]
    public void A_new_record_under_an_owner_is_on_the_version_the_owner_pins()
    {
        var set = Client.Of(Schemas.Move());

        // version 1 has Note where version 2 has Reference, and no default for Day
        var pinned = Client.Row(set, ownerId: Id, version: 1);

        (pinned.SchemaVersion, pinned.OwnerId).ShouldBe((1, Id));
        Client.Values(pinned, 1).Keys.ShouldContain("Note");
        Client.Row(set).SchemaVersion.ShouldBe(2);
    }

    [Fact]
    public async Task A_change_of_the_record_of_its_children_or_of_the_schema_shows_without_reload()
    {
        var page = Page();

        // the record, in another session
        _name = "Acme Ltd";
        Realtime.Push(RealtimeTopics.Entity("Customer", Id), new EntityChangedPayload("Customer", Id.ToString(), EntityChangedPayload.Updated, ["Name"]));
        page.WaitForAssertion(() => page.Find("[data-testid='record-title']").TextContent.ShouldBe("Acme Ltd"));

        // a record that belongs to it
        _contacts = 4;
        Realtime.Push(RealtimeTopics.Type("Contact"));
        page.WaitForAssertion(() => Tabs(page)[1].ShouldBe("Contacts4"));

        // the schema: contacts are archived, their tab goes
        Described.RemoveAt(2);
        Described[1] = Schemas.CustomerSchema() with { ReferredBy = [new("Moves", "Customer", false)] };
        Realtime.Push(DynamicEntitiesTopics.Schemas);
        page.WaitForAssertion(() => Tabs(page).ShouldBe(["Details", "Moves (Customer)"]));
        await Task.CompletedTask;
    }

    [Fact]
    public void A_record_deleted_elsewhere_says_so_and_the_page_goes_back_to_the_list()
    {
        var page = Page();

        Realtime.Push(RealtimeTopics.Entity("Customer", Id), new EntityChangedPayload("Customer", Id.ToString(), EntityChangedPayload.Deleted, []));

        page.WaitForAssertion(() => Nav.Uri.ShouldEndWith("/data/Customers"));
        Snackbar.ShownSnackbars.ShouldHaveSingleItem().Message!.ToString().ShouldBe("This item was deleted in the meantime.");
    }

    [Fact]
    public void A_record_the_user_cannot_see_is_none_and_a_set_the_user_may_not_read_is_not_allowed()
    {
        Api.GetRecordAsync("Customers", Id, Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(404, "dynamic.record_not_found", null, "There is no such record."));

        var page = Page();

        page.Find("[data-testid='record-missing']").TextContent.ShouldContain("There is no such record.");
        page.Find("[data-testid='back']").GetAttribute("href").ShouldBe("/data/Customers");
        page.FindAll("[data-testid='record-tabs']").ShouldBeEmpty();

        var hidden = Page("Secrets");
        hidden.Find("[data-testid='not-allowed']");
        Api.ReceivedCalls().ShouldNotContain(c => c.GetMethodInfo().Name == nameof(Api.GetRecordAsync) && (string)c.GetArguments()[0]! == "Secrets");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Raise_edit_and_delete_follow_the_permissions_and_raise_only_a_record_behind_the_current_version(bool granted)
    {
        Described[1] = Described[1] with { CurrentVersion = 2, Versions = [Described[1].Versions[0], Described[1].Versions[0] with { Number = 2 }] };
        if (!granted)
        {
            Granted.Remove(DynamicEntitiesPermissions.Edit("Customer"));
            Granted.Remove(DynamicEntitiesPermissions.Delete("Customer"));
            Grant();
        }

        var page = Page();

        foreach (var action in new[] { "record-raise", "record-edit", "record-delete" })
        {
            page.FindAll($"[data-testid='{action}']").Count.ShouldBe(granted ? 1 : 0, action);
        }

        if (!granted)
        {
            return;
        }

        // raised: the page shows the record as it is now, and has nothing to raise any more
        var job = Guid.NewGuid();
        Api.PreviewRaiseAsync("Customers", Id, null, Arg.Any<CancellationToken>()).Returns(new RaisePreviewDto(1, 2, [], [], [], [], [new("Contacts", 1, 1, 3)]));
        Api.RaiseAsync("Customers", Id, null, Arg.Any<CancellationToken>()).Returns(job);
        Api.GetJobAsync(job, Arg.Any<CancellationToken>())
            .Returns(new DynamicSchemaJobDto(job, DynamicSchemaJobKind.Raise, "Customer", DynamicSchemaJobStatus.Completed, 1, 1, 0, null, DateTimeOffset.UtcNow, null, null));
        _ = page.Find("[data-testid='record-raise']").ClickAsync(new());
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").ShouldContain(b => b.TextContent.Trim() == "Raise version"));
        Api.GetRecordAsync("Customers", Id, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(Customer(2)));
        await _dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Raise version").ClickAsync(new());

        page.WaitForAssertion(() => page.Find("[data-testid='record-version']").TextContent.Trim().ShouldBe("Version 2"));
        page.FindAll("[data-testid='record-raise']").ShouldBeEmpty();
    }

    [Fact]
    public void A_record_on_the_current_version_with_a_record_behind_under_it_can_be_raised()
    {
        // what the server says, not the record's own version: a contact under it that its version refused stays behind
        Api.GetRecordAsync("Customers", Id, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(Customer(behind: true)));

        Page().Find("[data-testid='record-raise']");
    }

    [Fact]
    public void A_record_that_belongs_to_another_links_to_it_and_is_raised_with_it()
    {
        Described[2] = Described[2] with { CurrentVersion = 2, Versions = [Described[2].Versions[0], Described[2].Versions[0] with { Number = 2 }] };
        Granted.Add(DynamicEntitiesPermissions.Edit("Customer"));
        Api.GetRecordAsync("Contacts", Contact, Arg.Any<CancellationToken>())
            .Returns(new DynamicRecordDto(Contact, 1, 3, "Ada", Id, new Dictionary<string, JsonElement> { ["Name"] = JsonSerializer.SerializeToElement("Ada") }, [], Behind: true));
        Api.GetRelatedAsync("Contacts", Contact, Arg.Any<CancellationToken>()).Returns([]);

        var page = Page("Contacts", Contact);

        page.WaitForAssertion(() => page.Find("[data-testid='record-owner-link']").TextContent.Trim().ShouldBe("Acme"));
        page.Find("[data-testid='record-owner-link']").GetAttribute("href").ShouldBe($"/data/Customers/{Id}");
        // not alone: the server refuses it, the page says with whom
        page.FindAll("[data-testid='record-raise']").ShouldBeEmpty();
        page.Find("[data-testid='record-raise-with-owner']").TextContent.ShouldBe("Its version is raised together with the record it belongs to.");
        // what it belongs to is no input of its own
        page.FindComponents<DynamicField>().Select(f => f.Instance.Name).ShouldBe(["Name"]);
    }

    [Fact]
    public async Task Edit_opens_the_dialog_and_the_page_shows_what_was_saved()
    {
        Api.UpdateRecordAsync(default!, default, default!, default, default).ReturnsForAnyArgs(_ =>
        {
            _name = "Acme Ltd";
            return Customer();
        });
        var page = Page();
        var before = RecordCalls;

        _ = page.Find("[data-testid='record-edit']").ClickAsync(new());
        _dialogs.WaitForAssertion(() => _dialogs.Find("form"));
        await _dialogs.Find("form").SubmitAsync();

        page.WaitForAssertion(() => page.Find("[data-testid='record-title']").TextContent.ShouldBe("Acme Ltd"));
        // read for the dialog and again for the page
        RecordCalls.ShouldBe(before + 2);
    }

    [Fact]
    public async Task Delete_asks_names_what_goes_with_it_and_leaves_the_page_without_the_notice_of_a_foreign_delete()
    {
        var page = Page();

        _ = page.Find("[data-testid='record-delete']").ClickAsync(new());
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("Delete Acme? This cannot be undone. What belongs to the record is deleted with it."));
        Api.DeleteRecordAsync("Customers", Id, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            // the signal of the own delete is faster than the answer
            Realtime.Push(RealtimeTopics.Entity("Customer", Id), new EntityChangedPayload("Customer", Id.ToString(), EntityChangedPayload.Deleted, []));
            return Task.CompletedTask;
        });
        await _dialogs.FindAll("button").Last(b => b.TextContent.Trim() == "Delete").ClickAsync(new());

        page.WaitForAssertion(() => Nav.Uri.ShouldEndWith("/data/Customers"));
        Snackbar.ShownSnackbars.Select(s => s.Message!.ToString()).ShouldBe(["Deleted"]);
    }

    [Fact]
    public async Task A_files_property_and_the_history_are_tabs_of_the_library_components()
    {
        var history = _historyApi;
        history.GetAsync("Customers", Id, Arg.Any<CancellationToken>()).Returns(new Contracts.Auditing.EntityHistoryDto(true, false, []));
        var attachments = _attachmentsApi;
        attachments.GetSlotAsync("Customers", Id, "Papers", Arg.Any<CancellationToken>()).Returns(new Contracts.Attachments.AttachmentSlotDto("Papers", 1024, [], true, true, []));
        var customer = Described[1];
        DynamicPropertyDefinition[] properties = [.. customer.Versions[0].Definition.Properties, Schemas.Property(21, "Papers", DynamicPropertyType.Files)];
        Described[1] = customer with { History = true, Versions = [customer.Versions[0] with { Definition = new DynamicSchemaDefinition(properties: properties) }] };

        // the history needs the audit trail
        Granted.Add(Contracts.Auditing.AuditPermissions.View);
        Grant();
        var page = Page();
        Tabs(page).ShouldBe(["Details", "Contacts3", "Moves (Customer)", "Papers", "History"]);

        await ShowAsync(page, 3);
        page.WaitForAssertion(() => page.FindComponent<Coworkee.Client.Blazor.Components.Attachments.RecordAttachment>().Instance.Slot.ShouldBe("Papers"));
        Nav.Uri.ShouldEndWith("?tab=files.papers");
        await attachments.Received().GetSlotAsync("Customers", Id, "Papers", Arg.Any<CancellationToken>());

        await ShowAsync(page, 4);
        page.WaitForAssertion(() => page.FindComponent<Coworkee.Client.Blazor.Components.CoworkeeEntityHistory>().Instance.EntitySet.ShouldBe("Customers"));
        Nav.Uri.ShouldEndWith("?tab=history");
        await history.Received().GetAsync("Customers", Id, Arg.Any<CancellationToken>());
    }
}
