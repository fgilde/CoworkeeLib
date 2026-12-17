using System.Text.Json;
using Coworkee.Client.Blazor.Components.Files;
using Coworkee.Client.Blazor.Dialogs;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Pages.Admin.SignInDesignSections;
using Coworkee.Contracts.Files;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using MudBlazor.Extensions;
using MudBlazor.Utilities;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Edits a sign-in design on the page Sign-in, the default <see cref="SignInDesign"/> or a <see cref="NamedSignInDesign"/>, in sections: layout (a thumbnail
/// per built-in layout and registered template), background, panel, logo, card, text and fields, accent color, provider buttons, language and the loading
/// screen (default design only). A section shows only when the chosen layout or template supports one of its blocks (<see cref="SignInBlockSets.For"/>);
/// choices that mean "as before" write null. The page loads and saves the designs (one save bar for all its sections).
/// </summary>
public partial class SignInDesignCard
{
    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Blazor.Files.IFilesApi Files { get; set; } = null!;

    [Inject] private Security.PermissionStore Permissions { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Parameter, EditorRequired] public SignInLook? Value { get; set; }

    /// <summary>The default design whose texts and app name the preview of a named design shows.</summary>
    [Parameter] public SignInDesign? Defaults { get; set; }

    /// <summary>The sign-in templates the app registered in code.</summary>
    [Parameter] public IReadOnlyList<SignInTemplateDto> Templates { get; set; } = [];

    /// <summary>The section that opens with the layout, e.g. "buttons" when the page Methods sends the admin here.</summary>
    [Parameter] public string? ExpandedSection { get; set; }

    /// <summary>Whether visitors may register; the preview says so when not.</summary>
    [Parameter] public bool RegistrationOpen { get; set; }

    /// <summary>Instead of "Sign-in page".</summary>
    [Parameter] public string? Title { get; set; }

    [Parameter] public string? Description { get; set; }

    /// <summary>After every change of <see cref="Value"/>.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    /// <summary>Further buttons next to the preview.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    private bool _canPickFiles;
    private bool _showPreview;
    private bool _ownAccent;
    private string? _accentError;
    private ElementReference[] _layoutButtons = [];

    private string SelectedLayout => Value?.Layout is { Length: > 0 } layout ? layout : SignInLayouts.Default;

    // the registered template the design uses, null for a built-in layout
    private SignInTemplateDto? Template => Templates.FirstOrDefault(t => string.Equals(t.Name, SelectedLayout, StringComparison.OrdinalIgnoreCase));

    /// <summary>The layout of the design when it names a template the app no longer registers, else null; the pages show the default layout then.</summary>
    internal string? MissingTemplate => IsMissingTemplate(Value?.Layout, Templates) ? Value!.Layout : null;

    /// <summary>Whether <paramref name="layout"/> is neither a built-in layout nor one of <paramref name="templates"/>: a template that was removed.</summary>
    internal static bool IsMissingTemplate(string? layout, IReadOnlyList<SignInTemplateDto> templates) =>
        layout is { Length: > 0 } && !SignInLayouts.All.Contains(layout, StringComparer.OrdinalIgnoreCase) && !SignInLayouts.IsFormer(layout)
        && !templates.Any(t => string.Equals(t.Name, layout, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the chosen layout or template supports; the card shows the sections of these blocks only.</summary>
    internal SignInBlocks Blocks => SignInBlockSets.For(SelectedLayout, Templates);

    private bool OwnAccent => _ownAccent || Value?.Accent is not null;

    private LoadingScreenBackground LoadingScreen
    {
        get => (Value as SignInDesign)?.LoadingScreen ?? LoadingScreenBackground.Animated;
        set => ((SignInDesign)Value!).LoadingScreen = value;
    }

    /// <summary>The labels of the chosen layout (<see cref="SignInLayoutOptions.For"/>), for a template those of its base layout.</summary>
    internal SignInLayoutOptions LayoutOptions => SignInLayoutOptions.For(Template?.BaseLayout ?? SelectedLayout);

    // the loading screen shows the media even when the layout has no second background
    private bool ShowsLoadingMedia => Value is SignInDesign && LoadingScreen == LoadingScreenBackground.SignInMedia;

    private bool Shows(SignInBlocks blocks) => (Blocks & blocks) != 0;

    protected override async Task OnInitializedAsync() => _canPickFiles = await Permissions.HasAsync(FilePermissions.View);

    // the built-in layouts, then the templates
    private IReadOnlyList<string> LayoutChoices => [.. Options.SignInLayouts, .. Templates.Select(t => t.Name)];

    // a design stored with the former layouts Glass or Aurora shows as the card it became
    protected override void OnParametersSet()
    {
        Value?.Normalize();
        var count = Options.SignInLayouts.Count + Templates.Count;
        if (_layoutButtons.Length != count)
        {
            _layoutButtons = new ElementReference[count];
        }
    }

    private int LayoutTabIndex(int index) =>
        IsSelected(LayoutChoices[index]) || (index == 0 && !LayoutChoices.Any(IsSelected)) ? 0 : -1;

    private async Task LayoutKeyAsync(KeyboardEventArgs e, int index)
    {
        if (RadioGroupKeys.Target(e.Key, index, _layoutButtons.Length) is not { } target)
        {
            return;
        }

        await ChooseAsync(LayoutChoices[target]);
        await _layoutButtons[target].FocusAsync();
    }

    private Task NotifyAsync() => Changed.InvokeAsync();

    private Task ChooseAsync(string layout) => Set(() => Value!.Layout = layout);

    private async Task ChooseMediaAsync()
    {
        if (await ChooseFileAsync("image/*,video/*") is { } url)
        {
            await Set(() => Value!.MediaUrl = url);
        }
    }

    private Task<string?> ChooseFileAsync(string accept) => PublicFileChooser.ChooseAsync(Dialogs, Files, Snackbar, L, Navigation, accept);

    private async Task PickAsync(string accept, Func<string?, Task> changed)
    {
        if (await ChooseFileAsync(accept) is { } url)
        {
            await changed(url);
        }
    }

    private static string? Address(string? url) => string.IsNullOrWhiteSpace(url) ? null : url.Trim();

    private Task SetBackgroundVideoAsync(string? url) => Set(() => Value!.BackgroundVideoUrl = Address(url));

    private Task SetLogoAsync(string? url) => Set(() => Value!.LogoUrl = Address(url));

    private Task SetCardLogoAsync(string? url) => Set(() => Value!.CardLogoUrl = Address(url));

    private Task SetCardLogoDarkAsync(string? url) => Set(() => Value!.CardLogoDarkUrl = Address(url));

    private Task SetLogoPlacementAsync(SignInLogoPlacement? placement) => Set(() => Value!.LogoPlacement = placement);

    private Task SetCornersAsync(SignInCorners? corners) => Set(() => Value!.Corners = corners);

    private Task SetFieldStyleAsync(SignInFieldStyle? style) => Set(() => Value!.FieldStyle = style);

    private Task SetProviderPlacementAsync(SignInProviderPlacement? placement) => Set(() => Value!.ProviderPlacement = placement);

    private Task SetLanguageSwitchAsync(SignInLanguageSwitch? languageSwitch) => Set(() => Value!.LanguageSwitch = languageSwitch);

    private Task SetButtonsAsync(string? value) => Set(() => Value!.ProviderButtons = Enum.TryParse<ProviderButtons>(value, out var buttons) ? buttons : null);

    private Task SetButtonColorsAsync(string? value) =>
        Set(() => Value!.ProviderButtonColors = Enum.TryParse<ProviderButtonColors>(value, out var colors) ? colors : null);

    private Task SetOwnAccentAsync(bool on)
    {
        _ownAccent = on;
        _accentError = null;
        return on ? Task.CompletedTask : Set(() => Value!.Accent = null);
    }

    // any color the editor gives is stored as #rrggbb, the one form the sign-in pages take
    private Task SetAccentAsync(string? color)
    {
        _accentError = null;
        if (string.IsNullOrWhiteSpace(color))
        {
            return Set(() => Value!.Accent = null);
        }

        string? hex = null;
        try
        {
            hex = new MudColor(color.Trim()).ToString(MudColorOutputFormats.Hex).ToLowerInvariant();
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            // not a color: the hint below says what is
        }

        if (!SignInAccent.IsValid(hex))
        {
            _accentError = L["Choose a color like #1e88e5."];
            return Task.CompletedTask;
        }

        return Set(() => Value!.Accent = hex);
    }

    private Task SetBackgroundUrlAsync(string? url) => Set(() => Value!.BackgroundUrl = url);

    private Task SetMediaUrlAsync(string? url) => Set(() => Value!.MediaUrl = url);

    private Task SetPageFillAsync(SignInFill? fill) => Set(() => Value!.PageFill = fill);

    private Task SetPanelFillAsync(SignInFill? fill) => Set(() => Value!.PanelFill = fill);

    private Task SetSurfaceAsync(SignInSurface surface) => Set(() => Value!.Surface = surface == SignInSurface.Solid ? null : surface);

    private Task SetAuroraAsync(bool on) => Set(() => Value!.Animation = on ? SignInAnimation.Aurora : null);

    private Task SetDimAsync(int dim) => Set(() => Value!.BackgroundDim = dim == 0 ? null : dim);

    private Task SetTiltAsync(int tilt) => Set(() => Value!.Tilt = tilt);

    private Task SetCardWidthAsync(int? width) =>
        Set(() => Value!.CardWidth = width is { } w ? Math.Clamp(w, SignInLayoutOptions.MinCardWidth, SignInLayoutOptions.MaxCardWidth) : null);

    private Task SetLogoSizeAsync(SignInLogoSize size) => Set(() => Value!.LogoSize = size);

    private Task Set(Action change)
    {
        change();
        return NotifyAsync();
    }

    // what the card shows now, saved or not; a named design with the default design's texts, none with the list of designs (the address stays short)
    private SignInDesign Shown => (Value as SignInDesign ?? Defaults ?? new SignInDesign()).With(Value!);

    // the real sign-in page, large
    private Task PreviewAsync() => Dialogs.ShowExAsync<SignInPreviewDialog>(Title ?? L["Sign-in page"],
        new DialogParameters<SignInPreviewDialog> { { d => d.Design, JsonSerializer.Serialize(Shown, JsonSerializerOptions.Web) } },
        CoworkeeDialogOptions.For(DialogPart.Fullscreen));

    private bool IsSelected(string layout) => string.Equals(SelectedLayout, layout, StringComparison.OrdinalIgnoreCase);
}
