using System.Globalization;
using System.Runtime.CompilerServices;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Fields;

/// <summary>
/// A text per language in one input: it shows the text of one language (the language of the UI first), a flag button at its start opens the languages
/// with a mark for those that have a text, and a row of flags below switches between them (a dot: no text yet). An empty language shows the text that
/// stands in for it (English, else the first one there is) greyed as placeholder. Where the app has a translation service, the menu offers to translate
/// the missing languages from the one shown. The value has no entry for a language without text.
/// </summary>
public partial class LocalizedTextField
{
    // one question per API client: every input of a dialog would ask again
    private static readonly ConditionalWeakTable<ILocalizationApi, Task<bool>> Available = [];

    private string _culture = CoworkeeLocalizer.English;
    private bool _canTranslate;
    private bool _translating;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ILocalizationApi Localization { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    /// <summary>The texts by language code; a language without text has no entry.</summary>
    [Parameter] public IReadOnlyDictionary<string, string>? Value { get; set; }

    [Parameter] public EventCallback<IReadOnlyDictionary<string, string>> ValueChanged { get; set; }

    [Parameter] public string? Label { get; set; }

    [Parameter] public string? HelperText { get; set; }

    /// <summary>Lines of the input; more than one makes it grow with the text.</summary>
    [Parameter] public int Lines { get; set; } = 1;

    [Parameter] public int MaxLength { get; set; } = 200;

    /// <summary>At least one language needs a text.</summary>
    [Parameter] public bool Required { get; set; }

    /// <summary>Shown only; the languages still switch.</summary>
    [Parameter] public bool Disabled { get; set; }

    /// <summary>The language that stands in for a missing one (default English).</summary>
    [Parameter] public string Fallback { get; set; } = CoworkeeLocalizer.English;

    /// <summary>Offer to translate the missing languages when the app has a translation service (default on).</summary>
    [Parameter] public bool Translate { get; set; } = true;

    [Parameter] public string? Class { get; set; }

    [Parameter] public string TestId { get; set; } = "localized-text-field";

    private IReadOnlyDictionary<string, string> Texts => Value ?? new Dictionary<string, string>();

    /// <summary>The languages of the app, the fallback and any the value has besides.</summary>
    private List<string> Cultures =>
    [
        .. L.Languages.Where(l => l.IsEnabled).Select(l => l.Culture).Prepend(Fallback).Concat(Texts.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => Index(c)),
    ];

    private List<string> Missing => [.. Cultures.Where(c => !Filled(c))];

    // where a translation starts from: the language shown, else the fallback, else the first one with text
    private string? Source => Filled(_culture) ? _culture : Filled(Fallback) ? Fallback : Cultures.FirstOrDefault(Filled);

    private string? Placeholder =>
        Filled(_culture) ? null : Text(Fallback) is { Length: > 0 } fallback ? fallback : Cultures.Select(Text).FirstOrDefault(t => t is { Length: > 0 });

    protected override async Task OnInitializedAsync()
    {
        _culture = Cultures.FirstOrDefault(c => string.Equals(c, L.Culture, StringComparison.OrdinalIgnoreCase))
            ?? Cultures.FirstOrDefault(c => string.Equals(c, L.Culture.Split('-')[0], StringComparison.OrdinalIgnoreCase))
            ?? Fallback;
        if (Translate)
        {
            try
            {
                _canTranslate = await Available.GetValue(Localization, api => api.CanTranslateAsync());
            }
            catch (Exception exception) when (exception is ApiException or HttpRequestException)
            {
                _canTranslate = false;
            }
        }
    }

    private int Index(string culture)
    {
        var index = L.Languages.ToList().FindIndex(l => string.Equals(l.Culture, culture, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }

    private string? Text(string culture) => Texts.FirstOrDefault(t => string.Equals(t.Key, culture, StringComparison.OrdinalIgnoreCase)).Value;

    private bool Filled(string culture) => !string.IsNullOrWhiteSpace(Text(culture));

    private static string Code(string culture) => culture.ToUpperInvariant();

    private string LanguageName(string culture) =>
        L.Languages.FirstOrDefault(l => string.Equals(l.Culture, culture, StringComparison.OrdinalIgnoreCase))?.Name ?? Native(culture) ?? culture;

    private static string? Native(string culture)
    {
        try
        {
            return CultureInfo.GetCultureInfo(culture, predefinedOnly: true).NativeName;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }

    private void Switch(string culture) => _culture = culture;

    private Task SetAsync(string? text) => ChangeAsync(texts =>
    {
        texts.Remove(Texts.Keys.FirstOrDefault(k => string.Equals(k, _culture, StringComparison.OrdinalIgnoreCase)) ?? _culture);
        if (!string.IsNullOrWhiteSpace(text))
        {
            texts[_culture] = text;
        }
    });

    private async Task TranslateMissingAsync()
    {
        if (Source is not { } source)
        {
            return;
        }

        _translating = true;
        try
        {
            var translated = await Localization.TranslateAsync(Text(source)!, source, Missing);
            if (translated.Count == 0)
            {
                Snackbar.Add(L["The translation service gave no text."], Severity.Warning);
                return;
            }

            await ChangeAsync(texts =>
            {
                foreach (var (culture, text) in translated.Where(t => !string.IsNullOrWhiteSpace(t.Value) && !Filled(t.Key)))
                {
                    texts[culture] = text;
                }
            });
        }
        catch (ApiException exception)
        {
            Snackbar.Add(L[exception.Message], Severity.Error);
        }
        finally
        {
            _translating = false;
        }
    }

    private async Task ChangeAsync(Action<Dictionary<string, string>> change)
    {
        var texts = new Dictionary<string, string>(Texts.Where(t => !string.IsNullOrWhiteSpace(t.Value)), StringComparer.OrdinalIgnoreCase);
        change(texts);
        Value = texts;
        await ValueChanged.InvokeAsync(texts);
    }
}
