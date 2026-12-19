using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

public sealed class PublishDialogTests : AdminTestBase
{
    private static readonly Guid Volume = Schemas.Id(2);

    private PublishPreviewDto _preview = new(
        new DynamicDiff(
        [
            new(DynamicChangeKind.Added, Schemas.Id(9), "Weight", null, null, false),
            new(DynamicChangeKind.Retyped, Volume, "Volume", "Text", "Number", false),
            new(DynamicChangeKind.TitleChanged, Schemas.Id(1), "Number", null, null, true),
        ]),
        ["Weight", "Volume_2"],
        [new(Volume, "Volume", DynamicPropertyType.Text, DynamicPropertyType.Number, 12, 10, [new(Guid.NewGuid(), "abc"), new(Guid.NewGuid(), "n/a")])],
        40, []);

    private async Task<Task<bool>> OpenAsync()
    {
        Api.PreviewPublishAsync("Move", Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_preview));
        var shown = await OpenAsync(() => PublishDialog.ShowAsync(DialogService, L, "Move", "Moves", 5),
            "schema-publish-dialog");
        Dialogs.WaitForAssertion(() => Dialogs.FindAll("[data-testid='schema-publish-records'],[data-testid='schema-publish-problems']").Count.ShouldBe(1));
        return shown;
    }

    private bool PublishDisabled => Dialogs.Find("[data-testid='schema-publish-confirm']").HasAttribute("disabled");

    [Fact]
    public async Task The_preview_shows_changes_new_columns_and_unconvertible_samples()
    {
        await OpenAsync();

        Dialogs.FindAll("[data-change]").Select(c => (c.GetAttribute("data-change"), System.Text.RegularExpressions.Regex.Replace(c.TextContent.Trim(), @"\s+", " "))).ShouldBe(
        [
            ("Added", "Added Weight"), ("Retyped", "Type changed Volume: Text → Number"), ("TitleChanged", "Cosmetic change Number"),
        ]);
        Dialogs.Find("[data-testid='schema-publish-columns']").TextContent.ShouldContain("Weight, Volume_2");
        Dialogs.Find("[data-testid='schema-publish-records']").TextContent.ShouldContain("40 records exist");
        var conversion = Dialogs.Find("[data-conversion='Volume']");
        conversion.TextContent.ShouldContain("10 of 12 values can be converted.");
        conversion.QuerySelector("[data-testid='schema-publish-samples']")!.TextContent.ShouldContain("\"abc\", \"n/a\"");
        PublishDisabled.ShouldBeFalse();
    }

    [Fact]
    public async Task Publish_is_disabled_while_problems_exist()
    {
        _preview = new(new DynamicDiff([]), [], [], 0, [new("dynamic.type_not_available", "Value lists are not available yet.", "Category")]);

        await OpenAsync();

        Dialogs.Find("[data-testid='schema-publish-problems']").TextContent.ShouldContain("Category: Value lists are not available yet.");
        Dialogs.FindAll("[data-testid='schema-publish-note']").ShouldBeEmpty();
        PublishDisabled.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Publish_sends_the_note_and_the_chosen_conversions(bool convert)
    {
        Api.PublishAsync(default!, default!, default, default).ReturnsForAnyArgs(new DynamicSchemaVersionDto(2, Definition(), DateTimeOffset.UtcNow, null, null));
        var shown = await OpenAsync();
        await Dialogs.InvokeAsync(() => Dialogs.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync(" weight added "));
        if (!convert)
        {
            await Dialogs.InvokeAsync(() => Dialogs.FindComponent<MudSwitch<bool>>().Instance.ValueChanged.InvokeAsync(false));
        }

        await Dialogs.Find("[data-testid='schema-publish-confirm']").ClickAsync(new());

        (await Done(shown)).ShouldBeTrue();
        await Api.Received(1).PublishAsync("Move",
            Arg.Is<PublishSchemaRequest>(r => r.Note == "weight added" && r.Convert!.SequenceEqual(convert ? new[] { Volume } : Array.Empty<Guid>())), 5u, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("dynamic.stale", "Another administrator changed this schema in the meantime.")]
    [InlineData("concurrency.conflict", "Another administrator changed this schema in the meantime.")]
    [InlineData("dynamic.busy", "The table of this schema is being changed right now.")]
    [InlineData("dynamic.duplicate_values", "Records have the same value in a property that is to be unique.")]
    [InlineData("dynamic.ddl_failed", "The database refused the change of the table.")]
    public async Task A_refused_publish_is_told_in_plain_words_and_the_dialog_stays(string code, string text)
    {
        Api.PublishAsync(default!, default!, default, default).ThrowsAsyncForAnyArgs(new ApiException(409, code, null, code));
        var shown = await OpenAsync();

        await Dialogs.Find("[data-testid='schema-publish-confirm']").ClickAsync(new());

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='schema-publish-problem']").TextContent.ShouldContain(text));
        Dialogs.Markup.ShouldNotContain(code);
        shown.IsCompleted.ShouldBeFalse();
        await Dialogs.Find("[data-testid='schema-publish-cancel']").ClickAsync(new());
        (await Done(shown)).ShouldBeFalse();
    }
}
