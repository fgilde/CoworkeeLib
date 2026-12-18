using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Coworkee.Contracts.Attachments;
using Coworkee.Contracts.Identity;
using Coworkee.Files.Attachments;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Files.Tests;

/// <summary>A record type that is not named with AddRecordAttachments takes attachments when an <see cref="IRecordAttachmentTypeSource"/> knows it.</summary>
public sealed class RuntimeAttachmentTests(FilesApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_source_names_a_record_type_while_the_app_runs()
    {
        var source = app.App.Services.GetRequiredService<RuntimeAttachments>();
        var ticket = await app.AddTicketAsync(_setup.AdminUserId, _setup.TenantId);
        var hidden = await app.AddTicketAsync(Guid.CreateVersion7(), _setup.TenantId, Ticket.Private);
        var papers = "/" + AttachmentUrls.Slot("Claims", ticket, "papers");
        (await UploadAsync(papers)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        source.Types["Claims"] = RecordAttachmentType.Create(typeof(Ticket), "Claims").MultiSlot("papers", 1024);
        try
        {
            (await UploadAsync(papers)).StatusCode.ShouldBe(HttpStatusCode.OK);
            var slots = (await Admin.GetFromJsonAsync<List<AttachmentSlotDto>>($"/api/v1/attachments/Claims/{ticket}", Ct))!;
            slots.Select(s => (s.Slot, s.Multiple, s.Items.Count)).ShouldBe([("papers", true, 1)]);
            // the record's visibility guards it like a type of the app's code, and the type of the app's code is what it was
            (await UploadAsync("/" + AttachmentUrls.Slot("Claims", hidden, "papers"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await UploadAsync("/" + AttachmentUrls.Slot("Claims", ticket, "docs"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await Admin.GetFromJsonAsync<List<AttachmentSlotDto>>($"/api/v1/attachments/Tickets/{ticket}", Ct))!.Select(s => s.Slot).ShouldBe(["proof", "docs"]);
        }
        finally
        {
            source.Types.Clear();
        }

        (await Admin.GetAsync($"/api/v1/attachments/Claims/{ticket}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public void A_type_named_at_runtime_needs_a_guid_id() =>
        Should.Throw<InvalidOperationException>(() => RecordAttachmentType.Create(typeof(string), "Texts")).Message.ShouldContain("Guid Id");

    private Task<HttpResponseMessage> UploadAsync(string slot)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes("a"));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        return Admin.PostAsync($"{slot}?name=a.txt", content, Ct);
    }
}

/// <summary>The record types a test names while the app runs.</summary>
public sealed class RuntimeAttachments : IRecordAttachmentTypeSource
{
    public Dictionary<string, RecordAttachmentType> Types { get; } = new(StringComparer.Ordinal);

    public RecordAttachmentType? Find(string entityType) => Types.GetValueOrDefault(entityType);
}
