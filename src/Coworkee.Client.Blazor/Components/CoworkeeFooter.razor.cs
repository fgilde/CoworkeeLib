using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Components;

/// <summary>The footer of <see cref="CoworkeeLayout"/>: the links of every <see cref="IFooterContributor"/>, nothing when there are none.</summary>
public partial class CoworkeeFooter : IDisposable
{
    private readonly CancellationTokenSource _gone = new();
    private IReadOnlyList<IFooterContributor> _contributors = [];
    private IReadOnlyList<FooterLink> _links = [];

    // overlapping reloads (two changes close together): only the newest one writes the links, an older answer that lands last is dropped
    private int _load;

    [Inject] private IEnumerable<IFooterContributor> Contributors { get; set; } = null!;

    [Inject] private CoworkeePages Pages { get; set; } = null!;

    // a new tab, the frame page for another site in the layout (as the navigation), or the address
    private (string Href, bool Tab) Target(FooterLink link) =>
        link.Opens == Coworkee.Contracts.Settings.NavOpenMode.Standalone ? (NavigationItems.StandaloneHref(link.Href, false), true)
        : NavigationItems.InFrame(link.Opens, link.Href, false) && Pages.Href(NavigationItems.FrameHref(FooterLink.FrameKey(link.Href))) is { } frame ? (frame, false)
        : (link.Href, false);

    [Inject] private ILogger<CoworkeeFooter> Logger { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        _contributors = Contributors.ToList();
        foreach (var contributor in _contributors)
        {
            contributor.Changed += Reload;
        }

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var load = ++_load;
        var links = await Task.WhenAll(_contributors.Select(LinksOfAsync));
        if (load != _load)
        {
            return;
        }

        _links = links.SelectMany(l => l).OrderBy(l => l.Order).ThenBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // a contributor that fails leaves its links out, the others still show
    private async Task<IReadOnlyList<FooterLink>> LinksOfAsync(IFooterContributor contributor)
    {
        try
        {
            return await contributor.LinksAsync(_gone.Token) ?? [];
        }
        catch (Exception e)
        {
            if (!_gone.IsCancellationRequested)
            {
                Logger.LogWarning(e, "The footer contributor {Contributor} failed", contributor.GetType().Name);
            }

            return [];
        }
    }

    private void Reload() => InvokeAsync(async () =>
    {
        await LoadAsync();
        StateHasChanged();
    });

    public void Dispose()
    {
        foreach (var contributor in _contributors)
        {
            contributor.Changed -= Reload;
        }

        _gone.Cancel();
    }
}
