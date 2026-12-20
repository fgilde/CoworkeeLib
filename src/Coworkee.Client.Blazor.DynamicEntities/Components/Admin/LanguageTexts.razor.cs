using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>A text per language of the app: English first (the fallback), then the others, then what the value has beyond them.</summary>
public partial class LanguageTexts
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public IReadOnlyDictionary<string, string> Value { get; set; } = new Dictionary<string, string>();

    [Parameter] public EventCallback<IReadOnlyDictionary<string, string>> ValueChanged { get; set; }

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public int Lines { get; set; } = 1;

    [Parameter] public int MaxLength { get; set; } = 200;

    [Parameter] public bool Required { get; set; }

    [Parameter] public bool Disabled { get; set; }

    private IEnumerable<string> Cultures =>
        new[] { CoworkeeLocalizer.English }.Concat(L.Languages.Select(l => l.Culture)).Concat(Value.Keys).Distinct(StringComparer.OrdinalIgnoreCase);

    private Task SetAsync(string culture, string? text)
    {
        var texts = Value.Where(t => t.Key != culture).ToDictionary(t => t.Key, t => t.Value);
        if (!string.IsNullOrWhiteSpace(text))
        {
            texts[culture] = text.Trim();
        }

        return ValueChanged.InvokeAsync(texts);
    }
}
