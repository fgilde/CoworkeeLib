using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The default sign-in design and the named ones as tiles on the page Sign-in, with the active one marked and the themes that show each; a menu per tile
/// (edit, preview, duplicate, rename, make active, delete), new designs blank or from a registered template, and the <see cref="SignInDesignCard"/> for the
/// selected one. Changes stay in <see cref="Design"/> until the page saves.
/// </summary>
public partial class SignInDesignList
{
    private string? _selected;
    private IReadOnlyList<ThemeDto> _themes = [];

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public SignInDesign Design { get; set; } = null!;

    /// <summary>The sign-in templates the app registered in code (the page loads them once).</summary>
    [Parameter] public IReadOnlyList<SignInTemplateDto> Templates { get; set; } = [];

    /// <summary>The design selected when the list opens (null: the default design).</summary>
    [Parameter] public string? InitialKey { get; set; }

    /// <summary>The section of the editor that opens with the layout (see <see cref="SignInDesignCard.ExpandedSection"/>).</summary>
    [Parameter] public string? ExpandedSection { get; set; }

    /// <summary>Whether visitors may register; the preview says so when not.</summary>
    [Parameter] public bool RegistrationOpen { get; set; }

    /// <summary>After every change of <see cref="Design"/>.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    /// <summary>Further buttons of the design card.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    // a design deleted elsewhere (or discarded) selects the default again
    private string? SelectedKey => Design.Find(_selected)?.Key;

    private SignInLook Selected => (SignInLook?)Design.Find(_selected) ?? Design;

    // the default design (null) when none is set or it is gone
    private string? ActiveKey => Design.Active?.Key;

    private string SelectedName => Selected is NamedSignInDesign named ? NameOf(named) : L["Default design"];

    private IEnumerable<(string? Key, string Name, SignInLook Look)> Tiles =>
        Design.Designs.Select(d => ((string?)d.Key, NameOf(d), (SignInLook)d)).Prepend((null, L["Default design"], Design));

    protected override Task OnInitializedAsync()
    {
        _selected = InitialKey;
        return LoadThemesAsync();
    }

    private async Task LoadThemesAsync()
    {
        try
        {
            _themes = await Api.GetThemesAsync();
        }
        catch (ApiException)
        {
            _themes = [];
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>The themes that show the design <paramref name="key"/>: those naming it, for the active design also those naming none (or one that is gone).</summary>
    internal IReadOnlyList<string> ThemesOf(string? key) =>
        [.. _themes.Where(t => (Design.Find(SignInDesign.KeyOf(t.Options)) ?? Design.Active)?.Key == key).Select(t => t.Name).Order(StringComparer.CurrentCultureIgnoreCase)];

    private SignInTemplateDto? TemplateOf(string layout) => Templates.FirstOrDefault(t => string.Equals(t.Name, layout, StringComparison.OrdinalIgnoreCase));

    private string UsedBy(string? key) => ThemesOf(key) is { Count: > 0 } names ? L["Used by {0}", string.Join(", ", names)] : L["No theme uses it"];

    private string NameOf(NamedSignInDesign design) => string.IsNullOrWhiteSpace(design.Name) ? L["Unnamed design"] : design.Name;

    private Task NotifyAsync() => Changed.InvokeAsync();

    private void Select(string? key) => _selected = key;

    private Task AddAsync() => AddAsync(new NamedSignInDesign { Layout = SignInLayouts.Card, Surface = SignInSurface.Glass }, L["New design"]);

    private Task AddAsync(SignInTemplateDto template) => AddAsync(new NamedSignInDesign { Layout = template.Name }, template.DisplayName);

    private Task DuplicateAsync(SignInLook look, string name)
    {
        var copy = new NamedSignInDesign();
        copy.CopyLook(look);
        return AddAsync(copy, L["{0} (copy)", name]);
    }

    private Task AddAsync(NamedSignInDesign design, string name)
    {
        design.Key = NewKey();
        design.Name = UniqueName(name);
        Design.Designs.Add(design);
        _selected = design.Key;
        return NotifyAsync();
    }

    private Task ActivateAsync(string? key)
    {
        Design.ActiveDesign = key;
        return NotifyAsync();
    }

    private async Task RenameAsync(NamedSignInDesign design)
    {
        var name = await Dialogs.PromptAsync(L["Rename"], L["Name"], NameOf(design), L["Save"], L["Cancel"], canConfirm: n => !string.IsNullOrWhiteSpace(n) && n.Trim().Length <= 100);
        if (!string.IsNullOrWhiteSpace(name) && name.Trim() != design.Name)
        {
            design.Name = name.Trim();
            await NotifyAsync();
        }
    }

    // the real sign-in page with the design as it is now, saved or not, with the default design's texts
    private Task PreviewAsync(SignInLook look, string name) => Dialogs.ShowExAsync<SignInPreviewDialog>(name,
        new DialogParameters<SignInPreviewDialog> { { d => d.Design, JsonSerializer.Serialize(Design.With(look), JsonSerializerOptions.Web) } },
        Coworkee.Client.Blazor.Dialogs.CoworkeeDialogOptions.For(Coworkee.Client.Blazor.Dialogs.DialogPart.Fullscreen));

    private async Task DeleteAsync(NamedSignInDesign named)
    {
        var themes = ThemesOf(named.Key);
        var active = named.Key == ActiveKey;
        // a theme naming a design that is gone shows the active design, else the default design
        var message = themes.Count == 0 ? L["No theme uses this design. It goes away when the page is saved."]
            : !active && Design.Active is { } other ? L["{0} use this design and show the active design ({1}) once it is deleted (after saving).", string.Join(", ", themes), NameOf(other)]
            : L["{0} use this design and show the default design once it is deleted (after saving).", string.Join(", ", themes)];
        if (active)
        {
            message += " " + L["It is the active design; the default design shows instead."];
        }

        if (await Dialogs.ConfirmAsync(L["Delete {0}", NameOf(named)], message, L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete))
        {
            Design.Designs.Remove(named);
            if (active)
            {
                Design.ActiveDesign = null;
            }

            if (_selected == named.Key)
            {
                _selected = null;
            }

            await NotifyAsync();
        }
    }

    // what themes store: short and stable, the name may change
    private string NewKey()
    {
        string key;
        do
        {
            key = "design-" + Guid.NewGuid().ToString("N")[..6];
        }
        while (Design.Find(key) is not null);

        return key;
    }

    private string UniqueName(string name)
    {
        var unique = name;
        for (var i = 2; Design.Designs.Any(d => string.Equals(d.Name, unique, StringComparison.CurrentCultureIgnoreCase)); i++)
        {
            unique = $"{name} {i}";
        }

        return unique;
    }
}
