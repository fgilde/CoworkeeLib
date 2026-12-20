using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.Extraction;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class DocumentImportDialogTests : DynamicTestBase
{
    private static readonly Guid Document = Guid.Parse("0d1e2f3a-4b5c-4d6e-8f70-819203a4b5c6");
    private static readonly Guid Express = Guid.Parse("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");

    private readonly IExtractionApi _extraction = Substitute.For<IExtractionApi>();
    private DynamicImportSaveRequest? _saved;

    public DocumentImportDialogTests()
    {
        Services.AddSingleton(_extraction);
        _extraction.StatusAsync(Arg.Any<CancellationToken>()).Returns(new ExtractionAvailabilityDto(true, true, false, true, true, true));
        _extraction.GetAsync(default!, default!, default!, default).ReturnsForAnyArgs((DocumentExtraction?)null);
        Granted.Add(DynamicEntitiesPermissions.Import("Move"));
        Grant();
        Described[0] = Schemas.Move(more: [Schemas.Property(40, "Service", DynamicPropertyType.ValueList) with { ValueList = "Services", Ai = new DynamicPropertyAi { FromDocuments = true } }])
            with { ValueLists = [new DynamicValueListDescriptionDto("Services", new Dictionary<string, string>(), [new(Express, "Express", new Dictionary<string, string>(), null, null)])] };
        Api.GetImportDocumentsAsync("Move", Arg.Any<CancellationToken>()).Returns([new DynamicImportDocumentDto(Document, "invoice.pdf", 10, null, "dynamic-import", Document.ToString(), "dynamic-move-2", DateTimeOffset.UtcNow)]);
        Api.CheckImportAsync("Move", Arg.Any<DynamicImportCheckRequest>(), Arg.Any<CancellationToken>()).Returns(call => new DynamicImportCheckDto(
            [new DynamicImportRowDto(Document, 0, new Dictionary<string, JsonElement>(), [], null)],
            call.Arg<DynamicImportCheckRequest>().Choices is { Count: > 0 } ? [] : [new DynamicUnmatchedValueDto("Service", "Services", "Expres", 1)],
            [new DynamicImportDocumentStateDto(Document, "invoice.pdf", ExtractionStatus.Done, null)]));
        Api.SaveImportAsync("Move", Arg.Any<DynamicImportSaveRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _saved = call.Arg<DynamicImportSaveRequest>();
            return new DynamicImportResultDto(1, 0, 0, [Guid.NewGuid()], []);
        });
    }

    private int PermissionReads() => Core.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(Coworkee.Client.Blazor.Api.ICoworkeeApi.GetMyPermissionsAsync));

    private IRenderedComponent<DocumentImportButton> Button() =>
        Render<DocumentImportButton>(p => p.Add(b => b.Schema, Described[0]));

    [Fact]
    public void The_button_needs_a_property_from_documents_create_and_import_and_the_extraction()
    {
        var shown = Button();
        shown.WaitForAssertion(() => shown.Find("[data-testid='document-import']"));

        Granted.Remove(DynamicEntitiesPermissions.Import("Move"));
        var reads = PermissionReads();
        Services.GetRequiredService<Security.PermissionStore>().Reset();
        var withoutImport = Button();
        withoutImport.WaitForAssertion(() => PermissionReads().ShouldBe(reads + 1));
        withoutImport.FindAll("[data-testid='document-import']").ShouldBeEmpty();

        Granted.Add(DynamicEntitiesPermissions.Import("Move"));
        Services.GetRequiredService<Security.PermissionStore>().Reset();
        var statuses = _extraction.ReceivedCalls().Count();
        _extraction.StatusAsync(Arg.Any<CancellationToken>()).Returns(new ExtractionAvailabilityDto(false, true, false, true, true, true));
        var withoutAi = Button();
        withoutAi.WaitForAssertion(() => _extraction.ReceivedCalls().Count().ShouldBeGreaterThan(statuses));
        withoutAi.FindAll("[data-testid='document-import']").ShouldBeEmpty();

        // a schema without a property read from documents offers no import
        DocumentImportDialog.Offered(Schemas.Move()).ShouldBeFalse();
    }

    [Fact]
    public void The_read_values_are_named_like_the_edit_dialog_not_with_the_labels_written_for_the_ai()
    {
        // the server labels a property without an English title with any language it has ("Dienst"); an English user reads "Service"
        var schema = new ExtractionSchema
        {
            Key = "dynamic-move-2", Title = "Move",
            Fields = [new ExtractionField { Name = "records", Label = "Records", Type = ExtractionFieldType.Items, Fields = [new ExtractionField { Name = "Service", Label = "Dienst" }] }],
        };
        _extraction.GetAsync(default!, default!, default!, default).ReturnsForAnyArgs(new DocumentExtraction
        {
            Id = Guid.CreateVersion7(), SourceKind = "dynamic-import", SourceId = Document.ToString(), SchemaKey = "dynamic-move-2", Schema = schema, Status = ExtractionStatus.Done,
            Values = JsonSerializer.SerializeToElement(new { records = new[] { new { Service = "Expres" } } }), FinishedAt = DateTimeOffset.UtcNow,
        });
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        _ = dialogs.InvokeAsync(() => DocumentImportDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), Services.GetRequiredService<Localization.CoworkeeLocalizer>(), Described[0], null));

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='extracted-items'] th"));
        dialogs.FindAll("[data-testid='extracted-items'] th").Select(th => th.TextContent.Trim()).ShouldContain("Service");
        dialogs.Find("[data-testid='extracted-items']").TextContent.ShouldNotContain("Dienst");
    }

    [Fact]
    public async Task The_dialog_checks_lets_the_user_pick_a_value_for_an_unmatched_text_and_saves()
    {
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        // the dialog's task ends with the dialog: never awaited here
        _ = dialogs.InvokeAsync(() => DocumentImportDialog.ShowAsync(Services.GetRequiredService<IDialogService>(), Services.GetRequiredService<Localization.CoworkeeLocalizer>(), Described[0], null));
        dialogs.WaitForAssertion(() => dialogs.Find("[data-document]"));

        await dialogs.Find("[data-testid='document-import-check']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("[data-unmatched='Expres']"));
        dialogs.Find("[data-testid='document-import-save']").HasAttribute("disabled").ShouldBeFalse();
        // counts without a plural to get wrong ("1 new records")
        dialogs.Find("[data-testid='document-import-summary']").TextContent.Trim().ShouldStartWith("New records: 1, existing records: 0.");
        // the panel's table of the records needs the room of a side sheet, not of the narrow right sheet
        dialogs.Find(".mud-dialog").ClassList.ShouldContain("mud-dialog-width-md");

        var choice = dialogs.FindComponents<MudSelect<Guid?>>().Single();
        await dialogs.InvokeAsync(() => choice.Instance.ValueChanged.InvokeAsync(Express));
        await dialogs.Find("[data-testid='document-import-save']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='document-import-result']"));
        _saved.ShouldNotBeNull();
        _saved.Documents.ShouldBe([Document]);
        _saved.Choices!.Single().ShouldBe(new DynamicImportChoice("Service", "Expres", Express));
        _saved.Strategy.ShouldBe(DynamicDuplicateStrategy.Skip);
    }
}
