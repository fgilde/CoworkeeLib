using Bunit;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Contracts.Localization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class LocalizedTextFieldTests : ClientTestBase
{
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private IReadOnlyDictionary<string, string>? _changed;

    public LocalizedTextFieldTests()
    {
        Localization.GetLanguagesAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([new LanguageDto(null, "en", "English", true, true), new LanguageDto(null, "de", "Deutsch", true, false), new LanguageDto(null, "fr", "Français", true, false)]);
        _popovers = Render<MudPopoverProvider>();
    }

    private async Task<IRenderedComponent<LocalizedTextField>> RenderAsync(Dictionary<string, string> value, bool translate = false)
    {
        Localization.CanTranslateAsync(Arg.Any<CancellationToken>()).Returns(translate);
        await Services.GetRequiredService<Blazor.Localization.CoworkeeLocalizer>().RefreshAsync();
        return Render<LocalizedTextField>(p => p.Add(f => f.Value, value).Add(f => f.Label, "Title")
            .Add(f => f.ValueChanged, texts => _changed = texts));
    }

    private static string[] Chips(IRenderedComponent<LocalizedTextField> field, bool filled) =>
        [.. field.FindAll($".mud-chip[data-filled='{(filled ? "true" : "false")}']").Select(c => c.GetAttribute("data-culture")!)];

    [Fact]
    public async Task One_input_shows_the_language_of_the_ui_and_the_flags_switch_with_the_fallback_as_placeholder()
    {
        var field = await RenderAsync(new() { ["en"] = "Order" });

        field.Find("[data-testid='localized-text-field']").GetAttribute("data-culture").ShouldBe("en");
        field.FindAll("input[data-testid='localized-text']").ShouldHaveSingleItem().GetAttribute("value").ShouldBe("Order");
        Chips(field, true).ShouldBe(["en"]);
        Chips(field, false).ShouldBe(["de", "fr"]);
        field.FindAll(".cw-localized-dot").Count.ShouldBe(2);

        await field.Find(".mud-chip[data-culture='de']").ClickAsync(new());

        var input = field.Find("input[data-testid='localized-text']");
        (input.GetAttribute("value") ?? string.Empty).ShouldBeEmpty();
        input.GetAttribute("placeholder").ShouldBe("Order");
        input.Input("Auftrag");
        _changed.ShouldNotBeNull();
        (_changed["en"], _changed["de"], _changed.ContainsKey("fr")).ShouldBe(("Order", "Auftrag", false));
    }

    [Fact]
    public async Task The_flag_menu_marks_the_filled_languages_and_an_emptied_text_leaves_the_value()
    {
        var field = await RenderAsync(new() { ["en"] = "Order", ["de"] = "Auftrag" });

        field.Find("[data-testid='localized-flag']").Click();
        _popovers.WaitForAssertion(() => _popovers.FindAll("[data-testid='localized-filled']").Count.ShouldBe(2));
        _popovers.FindAll("[data-testid='localized-missing']").Count.ShouldBe(1);
        _popovers.FindAll("[data-testid='localized-translate']").ShouldBeEmpty();

        await field.Find(".mud-chip[data-culture='de']").ClickAsync(new());
        field.Find("input[data-testid='localized-text']").Input("  ");
        _changed!.Keys.ShouldBe(["en"]);
    }

    [Fact]
    public async Task With_a_translation_service_the_missing_languages_are_translated_from_the_one_shown()
    {
        Localization.TranslateAsync("Order", "en", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { ["de"] = "Auftrag", ["fr"] = "Commande" });
        var field = await RenderAsync(new() { ["en"] = "Order" }, translate: true);

        field.Find("[data-testid='localized-flag']").Click();
        _popovers.WaitForAssertion(() => _popovers.Find("[data-testid='localized-translate']"));
        await _popovers.Find("[data-testid='localized-translate']").ClickAsync(new());

        await Localization.Received(1).TranslateAsync("Order", "en", Arg.Is<IReadOnlyList<string>>(to => to.SequenceEqual(new[] { "de", "fr" })), Arg.Any<CancellationToken>());
        (_changed!["de"], _changed["fr"], _changed["en"]).ShouldBe(("Auftrag", "Commande", "Order"));
        field.WaitForAssertion(() => Chips(field, false).ShouldBeEmpty());
    }
}
