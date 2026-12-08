using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Coworkee.Studio.Views;

/// <summary>
/// Text of a TextBlock with every occurrence of a query marked (the filter of the architecture page):
/// <c>v:Highlight.Text="{Binding Title}" v:Highlight.Query="{Binding Query}"</c> in place of Text.
/// </summary>
public static class Highlight
{
    public static readonly AttachedProperty<string?> TextProperty = AvaloniaProperty.RegisterAttached<TextBlock, string?>("Text", typeof(Highlight));

    public static readonly AttachedProperty<string?> QueryProperty = AvaloniaProperty.RegisterAttached<TextBlock, string?>("Query", typeof(Highlight));

    static Highlight()
    {
        TextProperty.Changed.AddClassHandler<TextBlock>((block, _) => Update(block));
        QueryProperty.Changed.AddClassHandler<TextBlock>((block, _) => Update(block));
    }

    public static string? GetText(TextBlock block) => block.GetValue(TextProperty);

    public static void SetText(TextBlock block, string? value) => block.SetValue(TextProperty, value);

    public static string? GetQuery(TextBlock block) => block.GetValue(QueryProperty);

    public static void SetQuery(TextBlock block, string? value) => block.SetValue(QueryProperty, value);

    /// <summary>The text cut into the parts before, at and after each match; at is true for a match.</summary>
    public static IEnumerable<(string Part, bool At)> Parts(string text, string? query)
    {
        query = query?.Trim();
        var start = 0;
        for (var at = string.IsNullOrEmpty(query) ? -1 : text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
             at >= 0;
             at = text.IndexOf(query!, start, StringComparison.CurrentCultureIgnoreCase))
        {
            if (at > start)
            {
                yield return (text[start..at], false);
            }

            yield return (text.Substring(at, query!.Length), true);
            start = at + query.Length;
        }

        if (start < text.Length)
        {
            yield return (text[start..], false);
        }
    }

    private static void Update(TextBlock block)
    {
        var text = GetText(block) ?? string.Empty;
        var query = GetQuery(block);
        if (string.IsNullOrWhiteSpace(query) || !text.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase))
        {
            block.Inlines = null;
            block.Text = text;
            return;
        }

        var marked = block.TryFindResource("Highlight", block.ActualThemeVariant, out var brush) ? brush as IBrush : null;
        var inlines = new InlineCollection();
        foreach (var (part, at) in Parts(text, query))
        {
            inlines.Add(at ? new Run(part) { Background = marked ?? Brushes.Gold, Foreground = Brushes.Black, FontWeight = FontWeight.SemiBold } : new Run(part));
        }

        block.Inlines = inlines;
    }
}
