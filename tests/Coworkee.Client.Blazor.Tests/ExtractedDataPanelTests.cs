using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Components.Extraction;
using Coworkee.Client.Blazor.Extraction;
using Coworkee.Contracts.Extraction;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class ExtractedDataPanelTests : ClientTestBase
{
    private static readonly ExtractionSchema Schema = new()
    {
        Key = "invoice",
        Title = "Invoice",
        Fields =
        [
            new ExtractionField { Name = "number", Label = "Invoice number", Required = true },
            new ExtractionField { Name = "total", Label = "Total", Type = ExtractionFieldType.Money },
            new ExtractionField
            {
                Name = "lines", Label = "Lines", Type = ExtractionFieldType.Items,
                Fields = [new ExtractionField { Name = "text", Label = "Text" }, new ExtractionField { Name = "amount", Label = "Amount", Type = ExtractionFieldType.Number }, new ExtractionField { Name = "day", Label = "Day", Type = ExtractionFieldType.Date }],
            },
        ],
    };

    private readonly IExtractionApi _api = Substitute.For<IExtractionApi>();
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    public ExtractedDataPanelTests()
    {
        Services.AddSingleton(_api);
        _popovers = Render<MudPopoverProvider>();
        Render<MudSnackbarProvider>();
        Status(new ExtractionAvailabilityDto(Ai: true, TextReader: true, Ocr: true, CanView: true, CanRun: true, CanCorrect: true));
    }

    private void Status(ExtractionAvailabilityDto status) => _api.StatusAsync(Arg.Any<CancellationToken>()).Returns(status);

    private static DocumentExtraction Extraction(ExtractionStatus status, object? values = null, string? error = null, object? corrected = null) => new()
    {
        Id = Guid.CreateVersion7(), SourceKind = "memo", SourceId = "m1", SchemaKey = "invoice", Schema = Schema, Status = status, Error = error, Model = "claude-test",
        Values = values is null ? null : JsonSerializer.SerializeToElement(values),
        Corrected = corrected is null ? null : JsonSerializer.SerializeToElement(corrected),
        Evidence = [new ExtractionEvidence("number", 0.95, 1, "Invoice no. RE-42"), new ExtractionEvidence("total", 0.4, 2, "Total 119,00"), new ExtractionEvidence("lines[0].amount", 0.5)],
        FinishedAt = status == ExtractionStatus.Done ? DateTimeOffset.UtcNow : null,
    };

    private static readonly object Values = new { number = "RE-42", total = 119.0, lines = new[] { new { text = "Bolts", amount = 100.0 } } };

    private IRenderedComponent<ExtractedDataPanel> Render(bool readOnly = false) =>
        Render<ExtractedDataPanel>(p => p.Add(x => x.SourceKind, "memo").Add(x => x.SourceId, "m1").Add(x => x.SchemaKey, "invoice").Add(x => x.ReadOnly, readOnly));

    [Fact]
    public void Extract_starts_the_extraction_shows_it_running_and_the_fields_when_the_topic_says_it_is_done()
    {
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns((DocumentExtraction?)null, Extraction(ExtractionStatus.Done, Values));
        _api.StartAsync("memo", "m1", "invoice", false, Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Queued));
        var panel = Render();
        panel.WaitForAssertion(() => panel.Find("[data-testid='extract']"));

        panel.Find("[data-testid='extract']").Click();

        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-running']").TextContent.ShouldContain("Waiting to read the document"));
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        realtime.Invocations.ShouldContain(("Subscribe", ExtractionTopics.Source("memo", "m1")));

        realtime.Push(ExtractionTopics.Source("memo", "m1"));

        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-data-panel']").GetAttribute("data-status").ShouldBe("done"));
        panel.Find("[data-field='number'] input").GetAttribute("value").ShouldBe("RE-42");
        panel.Find("[data-field='number']").GetAttribute("data-low").ShouldBe("false");
        panel.Find("[data-field='number'] [data-testid='extracted-confidence']").TextContent.ShouldContain("95");
        panel.Find("[data-field='total']").GetAttribute("data-low").ShouldBe("true");
        panel.Find("[data-field='total'] input").GetAttribute("value").ShouldBe("119.00");
        panel.Find("[data-field='lines[0].amount']").GetAttribute("data-low").ShouldBe("true");
        panel.FindAll("[data-testid='extracted-row']").Count.ShouldBe(1);
        // a date with its clear and calendar buttons needs a wider cell than a number, or the year is cut
        panel.FindAll("[data-testid='extracted-row'] td.extracted-date").Count.ShouldBe(1);
        panel.Find("[data-testid='extracted-low-count']").TextContent.ShouldContain("2 values are uncertain");
        panel.Find("[data-testid='extracted-origin']").TextContent.ShouldContain("claude-test");
    }

    [Fact]
    public void A_host_names_the_fields_in_the_users_language_and_the_schemas_label_stays_where_it_has_none()
    {
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Done, Values));
        var labels = new Dictionary<string, string> { ["number"] = "Rechnungsnummer", ["lines"] = "Positionen", ["text"] = "Beschreibung" };
        var panel = Render<ExtractedDataPanel>(p => p.Add(x => x.SourceKind, "memo").Add(x => x.SourceId, "m1").Add(x => x.SchemaKey, "invoice")
            .Add(x => x.FieldLabel, f => labels.GetValueOrDefault(f.Name)));

        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-data-panel']").GetAttribute("data-status").ShouldBe("done"));
        panel.Find("[data-field='number']").TextContent.ShouldContain("Rechnungsnummer");
        panel.Find("[data-field='total']").TextContent.ShouldContain("Total");
        panel.Find("[data-testid='extracted-items']").TextContent.ShouldContain("Positionen");
        panel.FindAll("[data-testid='extracted-items'] th").Select(th => th.TextContent.Trim()).ShouldContain("Beschreibung");
        panel.FindAll("[data-testid='extracted-items'] th").Select(th => th.TextContent.Trim()).ShouldContain("Amount");
    }

    [Fact]
    public async Task The_quote_and_page_show_on_hover()
    {
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Done, Values));
        var panel = Render();
        panel.WaitForAssertion(() => panel.Find("[data-field='total'] [data-testid='extracted-confidence']"));

        await panel.Find("[data-field='total'] .extracted-evidence").TriggerEventAsync("onpointerenter", new PointerEventArgs());

        _popovers.WaitForAssertion(() => _popovers.Find("[data-testid='extracted-evidence']").TextContent.ShouldSatisfyAllConditions(
            text => text.ShouldContain("Total 119,00"), text => text.ShouldContain("Page 2"), text => text.ShouldContain("Confidence 40")));
    }

    [Fact]
    public void Corrections_are_saved_with_the_changed_values()
    {
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Done, Values));
        JsonElement saved = default;
        _api.SaveCorrectionsAsync("memo", "m1", "invoice", Arg.Do<JsonElement>(v => saved = v.Clone()), Arg.Any<CancellationToken>())
            .Returns(call => Extraction(ExtractionStatus.Done, Values, corrected: JsonSerializer.Deserialize<object>(call.ArgAt<JsonElement>(3).GetRawText())));
        var panel = Render();
        panel.WaitForAssertion(() => panel.Find("[data-field='number'] input"));
        panel.Find("[data-testid='extracted-save']").HasAttribute("disabled").ShouldBeTrue();

        panel.Find("[data-field='number'] input").Change("RE-43");
        panel.Find("[data-testid='extracted-add-row']").Click();
        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-save']").HasAttribute("disabled").ShouldBeFalse());
        panel.Find("[data-testid='extracted-save']").Click();

        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-corrected']"));
        saved.GetProperty("number").GetString().ShouldBe("RE-43");
        saved.GetProperty("total").GetDecimal().ShouldBe(119m);
        saved.GetProperty("lines").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public void A_failed_extraction_shows_its_reason_and_can_be_tried_again()
    {
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Failed, error: "The AI provider could not answer: quota"));
        _api.StartAsync("memo", "m1", "invoice", true, Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Queued));
        var panel = Render();
        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-failed']").TextContent.ShouldContain("quota"));

        panel.Find("[data-testid='extract-retry']").Click();

        panel.WaitForAssertion(() => panel.Find("[data-testid='extracted-running']"));
        _api.Received(1).StartAsync("memo", "m1", "invoice", true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Without_an_ai_model_it_says_so_and_read_only_offers_no_actions()
    {
        Status(new ExtractionAvailabilityDto(Ai: false, TextReader: false, Ocr: false, CanView: true, CanRun: true, CanCorrect: true));
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns((DocumentExtraction?)null);
        var none = Render();
        none.WaitForAssertion(() => none.Find("[data-testid='extracted-no-ai']").TextContent.ShouldContain("No AI model is configured"));
        none.FindAll("[data-testid='extract']").ShouldBeEmpty();

        Status(new ExtractionAvailabilityDto(true, true, true, true, true, true));
        _api.GetAsync("memo", "m1", "invoice", Arg.Any<CancellationToken>()).Returns(Extraction(ExtractionStatus.Done, Values));
        var readOnly = Render(readOnly: true);
        readOnly.WaitForAssertion(() => readOnly.Find("[data-field='number'] input").HasAttribute("readonly").ShouldBeTrue());
        readOnly.FindAll("[data-testid='extracted-save'], [data-testid='extract-again'], [data-testid='extracted-add-row']").ShouldBeEmpty();
    }
}
