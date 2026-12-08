using CommunityToolkit.Mvvm.ComponentModel;
using Coworkee.Studio.Localization;

namespace Coworkee.Studio.ViewModels;

public sealed partial class OptionGroupViewModel(string name, string description, string icon, IReadOnlyList<OptionViewModel> options) : ObservableObject
{
    private readonly IReadOnlyList<OptionViewModel> _options = options;

    public string Name => name;

    public string Icon => icon;

    public IReadOnlyList<OptionViewModel> Options => _options;

    public string Title => L.Get(name);

    public string Text => L.Get(description);

    /// <summary>The options the filter of the page lets through; all without a filter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    public partial IReadOnlyList<OptionViewModel> Shown { get; set; } = options;

    public bool IsShown => Shown.Count > 0;

    public void Filter(string? query)
    {
        foreach (var option in _options)
        {
            option.Query = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        }

        Shown = [.. _options.Where(o => o.Matches(query))];
    }
}
