using Bunit;
using Coworkee.Client.Blazor.Backup;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Backup;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class BackupsPageTests : ClientTestBase
{
    private readonly IBackupApi _api = Substitute.For<IBackupApi>();

    public BackupsPageTests()
    {
        Services.AddSingleton(_api);
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Security.PermissionPolicy.For(BackupPermissions.Manage));
    }

    [Fact]
    public async Task Lists_backups_and_restores_one_after_confirmation()
    {
        var backup = new BackupDto(Guid.CreateVersion7(), "backup-20261008-120000.zip", 2048, 12, "20261008_Init", DateTimeOffset.UtcNow);
        _api.GetAsync(default).ReturnsForAnyArgs([backup]);
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var page = Render<Backups>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("backup-20261008-120000.zip"));
        page.Markup.ShouldContain("2 KB");

        var restoring = page.Find("[data-testid='restore-backup']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Restore").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Restore").ClickAsync(new()));
        await restoring;

        await _api.Received(1).RestoreAsync(backup.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void An_uploaded_zip_goes_to_the_api_and_the_list_reloads()
    {
        _api.GetAsync(default).ReturnsForAnyArgs([]);
        long? sent = null;
        _api.UploadAsync("old.zip", Arg.Do<Stream>(s => sent = s.Length), Arg.Any<CancellationToken>()).Returns(new BackupDto(Guid.CreateVersion7(), "old.zip", 2, 1, "x", DateTimeOffset.UtcNow));
        Render<MudPopoverProvider>();
        var page = Render<Backups>();

        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2], "old.zip", contentType: "application/zip"));

        page.WaitForAssertion(() => _api.ReceivedWithAnyArgs(2).GetAsync(default));
        sent.ShouldBe(2);
    }

    [Fact]
    public void Upload_and_create_stand_in_one_row_and_the_whole_list_takes_a_dropped_backup()
    {
        _api.GetAsync(default).ReturnsForAnyArgs([]);
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        Render<MudPopoverProvider>();
        var page = Render<Backups>();

        // same parent, no drop zone of its own around the upload button: both buttons line up
        var actions = page.Find("[data-testid='backup-actions']");
        actions.QuerySelector("[data-testid='upload-backup']")!.ParentElement.ShouldBe(actions);
        actions.QuerySelector("[data-testid='create-backup']")!.ParentElement.ShouldBe(actions);
        page.FindComponents<MudExUploadEdit<UploadableFile>>().ShouldBeEmpty();

        // the drop area holds the buttons and the list; dropped files go to the upload's file input
        var area = page.Find("[data-testid='backups-drop']");
        area.QuerySelector("[data-testid='backup-actions']").ShouldNotBeNull();
        area.QuerySelector("[data-testid='backups']").ShouldNotBeNull();
        page.Find("label[data-testid='upload-backup']").GetAttribute("for").ShouldBe(page.Find("input[type='file']").Id);
        page.WaitForAssertion(() => module.VerifyInvoke("dropFilesOn"));
    }
}
