using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Cms.Widgets;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace Coworkee.Client.Blazor.Cms.Pages.Admin;

/// <summary>
/// Creates (<c>admin/pages/new</c>) or edits (<c>admin/pages/{Id}</c>) a page: content with a live preview from the server, access, placement and
/// the versions. Validation messages of the API show at their fields. A save elsewhere reloads the form, or, with unsaved input, offers the newest
/// version; saving over it is refused by the server (409, <see cref="SaveCmsPageRequest.ExpectedVersion"/>). Leaving with unsaved input asks first.
/// HTML pages are written in the mail editor's visual and source modes and take web components (<see cref="WidgetInsertDialog"/>); Markdown pages in
/// the source only. Title and content can be written per language switched on (<see cref="CmsLanguagePicker"/>); the page's own are the default.
/// </summary>
public partial class CmsPageEditor : IDisposable
{
    private const int PreviewDelayMilliseconds = 400;

    private CmsPageDto? _loaded;
    // why the page cannot be edited (missing, refused); the form stays hidden then, so nothing empty is saved over it
    private string? _unavailable;
    private bool _busy;
    private int _version;
    // the form as loaded or saved last: anything else is unsaved input
    private string _baseline = string.Empty;
    // the page changed elsewhere while the form has unsaved input: the warning bar shows this message
    private string? _changedElsewhere;
    private bool _leaving;
    private Guid? _shownId;

    // title and content of the language shown (_culture, empty: the page's own); the other languages wait in _texts
    private string _culture = string.Empty;
    private Dictionary<string, (string Title, string Content)> _texts = [];
    private Dictionary<string, string> _translatedHtml = [];
    private string _title = string.Empty;
    private string _slug = string.Empty;
    private bool _slugEdited;
    private CmsFormat _format = CmsFormat.Markdown;
    private string _content = string.Empty;
    private string? _preview;
    private string? _icon;
    private bool _withLayout = true;
    private bool _fullWidth;
    private CmsAccess _access = CmsAccess.SignedIn;
    private List<Guid> _roleIds = [];
    private List<Guid> _groupIds = [];
    private bool _inFooter;
    private int _footerOrder;
    // one per line, as the fields show them
    private string _allowedIpRanges = string.Empty;
    private string _allowedDomains = string.Empty;

    // the web components the API describes; null while it serves none
    private IReadOnlyList<WidgetDto>? _widgets;
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _sets;
    private MailBodyEditor? _html;

    private IReadOnlyList<RoleDto> _roles = [];
    // until the roles are read every chosen role would show as unknown for a moment
    private bool _rolesLoaded;
    private IReadOnlyDictionary<Guid, string>? _groupNames;

    // the API's validation messages by field ("Slug", "Title", ...); the rest shows above the form
    private Dictionary<string, string[]> _errors = [];
    private List<string> _problems = [];

    private CancellationTokenSource? _previewing;

    /// <summary>The page to edit; none for a new page.</summary>
    [Parameter] public Guid? Id { get; set; }

    [Inject] private ICmsApi Api { get; set; } = null!;

    [Inject] private ICoworkeeApi Identity { get; set; } = null!;

    [Inject] private CmsOptions Options { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private WidgetsInfoStore WidgetsInfo { get; set; } = null!;

    /// <summary>The form differs from the page as loaded or saved last.</summary>
    public bool Dirty => _unavailable is null && Snapshot() != _baseline;

    private string Topic => Id is { } id ? Coworkee.Contracts.Realtime.RealtimeTopics.Entity("CmsPage", id) : string.Empty;

    private string AccessHint => L[_access switch
    {
        CmsAccess.Anonymous => "Everyone can open the page, also without signing in, e.g. an imprint.",
        CmsAccess.SignedIn => "Every signed-in user of the tenant can open the page.",
        CmsAccess.Roles => "Users with one of the chosen roles can open the page.",
        _ => "Members of the chosen groups and of the groups above them can open the page; sub-groups only when chosen too.",
    }];

    protected override void OnInitialized()
    {
        _baseline = Snapshot();
        // beside the page, not before it
        _ = LoadPickersAsync();
    }

    // the pickers name roles and groups; an administrator without Roles.View or Groups.View still edits the rest
    private async Task LoadPickersAsync()
    {
        try
        {
            _roles = await Identity.GetRolesAsync();
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
        }

        _rolesLoaded = true;
        StateHasChanged();
        _groupNames = await VisibleFor.GroupNamesAsync(Identity);
        StateHasChanged();
        var info = await WidgetsInfo.GetAsync();
        (_widgets, _sets) = (info?.Manifest.Widgets, info?.Columns);
        StateHasChanged();
    }

    protected override async Task OnParametersSetAsync()
    {
        // the same instance serves new and edit: another address starts over
        if (Id == _shownId && (Id is null || _loaded?.Id == Id || _unavailable is not null))
        {
            return;
        }

        _shownId = Id;
        if (Id is not { } id)
        {
            Reset();
            return;
        }

        if (_loaded?.Id != id)
        {
            _loaded = null;
            _unavailable = null;
            await LoadAsync(id);
        }
    }

    private async Task LoadAsync(Guid id)
    {
        try
        {
            Show(await Api.GetPageAsync(id));
        }
        catch (ApiException e)
        {
            _unavailable = e.Status == 404 ? L["The page does not exist."] : L[e.Title ?? e.Message];
        }
        catch (HttpRequestException)
        {
            _unavailable = L["The server cannot be reached."];
        }
    }

    private void Reset()
    {
        _culture = string.Empty;
        _texts = [];
        _translatedHtml = [];
        _loaded = null;
        _unavailable = null;
        _version = 0;
        _title = _slug = _content = string.Empty;
        _slugEdited = false;
        _format = CmsFormat.Markdown;
        _preview = _icon = null;
        _withLayout = true;
        _fullWidth = false;
        _access = CmsAccess.SignedIn;
        _roleIds = [];
        _groupIds = [];
        _inFooter = false;
        _footerOrder = 0;
        _allowedIpRanges = _allowedDomains = string.Empty;
        ClearMessages();
        _baseline = Snapshot();
    }

    private void ClearMessages()
    {
        _errors = [];
        _problems = [];
        _changedElsewhere = null;
    }

    // a save elsewhere (also the echo of our own): reload unless the form has unsaved input
    private async Task ChangedAsync()
    {
        if (Id is not { } id || _busy || _unavailable is not null)
        {
            return;
        }

        CmsPageDto page;
        try
        {
            page = await Api.GetPageAsync(id);
        }
        catch (ApiException e) when (e.Status == 404)
        {
            _unavailable = L["The page does not exist."];
            return;
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
            return;
        }

        if (page.Version == _version)
        {
            return;
        }

        if (Dirty)
        {
            _changedElsewhere = L["This page was changed by someone else."];
        }
        else
        {
            Show(page);
        }
    }

    // the user chose the newest version over the unsaved input
    private async Task LoadNewestAsync()
    {
        if (Id is { } id)
        {
            await LoadAsync(id);
        }
    }

    private void Show(CmsPageDto page)
    {
        _previewing?.Cancel();
        _loaded = page;
        _version = page.Version;
        _slug = page.Slug;
        _slugEdited = true;
        _format = page.Format;
        // the language shown stays, so a save while writing a translation keeps it open
        _texts = (page.Translations ?? []).ToDictionary(t => t.Culture, t => (t.Title, t.Content), StringComparer.OrdinalIgnoreCase);
        _texts[string.Empty] = (page.Title, page.Content);
        _translatedHtml = (page.Translations ?? []).ToDictionary(t => t.Culture, t => t.Html ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        (_title, _content) = _texts.GetValueOrDefault(_culture, (string.Empty, string.Empty));
        _preview = _culture.Length == 0 ? page.Html : _translatedHtml.GetValueOrDefault(_culture);
        // MudIcon renders markup: a stored icon that is more than plain shapes (saved through the API) is dropped, not shown
        _icon = NavIcons.Safe(page.Icon, null!);
        _withLayout = page.WithLayout;
        _fullWidth = page.FullWidth;
        _access = page.Access;
        _roleIds = [.. page.RoleIds];
        _groupIds = [.. page.GroupIds];
        _inFooter = page.InFooter;
        _footerOrder = page.FooterOrder;
        _allowedIpRanges = string.Join('\n', page.AllowedIpRanges ?? []);
        _allowedDomains = string.Join('\n', page.AllowedDomains ?? []);
        ClearMessages();
        _baseline = Snapshot();
    }

    private string Snapshot() => JsonSerializer.Serialize(Request() with { ExpectedVersion = null });

    private void TitleChanged(string? title)
    {
        _title = title ?? string.Empty;
        if (!_slugEdited && _culture.Length == 0)
        {
            _slug = SuggestSlug(_title);
        }
    }

    private void SlugChanged(string? slug)
    {
        _slug = slug?.Trim() ?? string.Empty;
        // an emptied address follows the title again
        _slugEdited = _slug.Length > 0;
    }

    private void FormatChanged(CmsFormat format)
    {
        _format = format;
        SchedulePreview();
    }

    private void ContentChanged(string? content)
    {
        _content = content ?? string.Empty;
        SchedulePreview();
    }

    // one call per pause in typing, the last one wins
    private void SchedulePreview()
    {
        _previewing?.Cancel();
        _previewing?.Dispose();
        var previewing = _previewing = new CancellationTokenSource();
        var token = previewing.Token;
        var request = new CmsPreviewRequest(_format, _content);
        _ = InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(PreviewDelayMilliseconds, token);
                var html = string.IsNullOrWhiteSpace(request.Content) ? string.Empty : await Api.PreviewAsync(request, token);
                if (!token.IsCancellationRequested)
                {
                    _preview = html;
                    StateHasChanged();
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ApiException or HttpRequestException)
            {
            }
        });
    }

    private SaveCmsPageRequest Request()
    {
        var texts = Texts();
        var (title, content) = texts.GetValueOrDefault(string.Empty, (string.Empty, string.Empty));
        // an emptied translation is gone: its language shows the default again
        var translations = texts.Where(t => t.Key.Length > 0 && (!string.IsNullOrWhiteSpace(t.Value.Title) || !string.IsNullOrWhiteSpace(t.Value.Content)))
            .OrderBy(t => t.Key, StringComparer.OrdinalIgnoreCase).Select(t => new CmsPageTranslationDto(t.Key, t.Value.Title.Trim(), t.Value.Content)).ToList();
        return new(_slug, title.Trim(), _format, content, string.IsNullOrWhiteSpace(_icon) ? null : _icon, _withLayout, _access,
            _access == CmsAccess.Roles ? _roleIds : [], _access == CmsAccess.Groups ? _groupIds : [], _inFooter, _footerOrder, _version > 0 ? _version : null,
            Lines(_allowedIpRanges), Lines(_allowedDomains), translations, _fullWidth);
    }

    // every language with the one shown as typed
    private Dictionary<string, (string Title, string Content)> Texts() => new(_texts, StringComparer.OrdinalIgnoreCase) { [_culture] = (_title, _content) };

    /// <summary>The languages switched on, and those the page has a translation for although switched off (to edit or remove it).</summary>
    private IReadOnlyList<(string Culture, string Name)> EditLanguages
    {
        get
        {
            var translated = Translated;
            var languages = L.Languages.Select(l => (l.Culture, l.Name)).ToList();
            languages.AddRange(translated.Where(c => languages.All(l => !string.Equals(l.Culture, c, StringComparison.OrdinalIgnoreCase))).Select(c => (c, NativeName(c))));
            // one language and no translation: nothing to choose
            return languages.Count > 1 || translated.Count > 0 ? languages : [];
        }
    }

    private IReadOnlySet<string> Translated =>
        Texts().Where(t => t.Key.Length > 0 && (!string.IsNullOrWhiteSpace(t.Value.Title) || !string.IsNullOrWhiteSpace(t.Value.Content))).Select(t => t.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private string DefaultTitle => _texts.GetValueOrDefault(string.Empty).Title ?? string.Empty;

    // the culture's own name; a culture this runtime does not know (a stored translation from a newer server) shows its code
    internal static string NativeName(string culture)
    {
        try
        {
            return CultureInfo.GetCultureInfo(culture).NativeName;
        }
        catch (CultureNotFoundException)
        {
            return culture;
        }
    }

    private void SwitchCulture(string? culture)
    {
        _texts[_culture] = (_title, _content);
        _culture = culture ?? string.Empty;
        (_title, _content) = _texts.GetValueOrDefault(_culture, (string.Empty, string.Empty));
        _preview = _culture.Length == 0 ? _loaded?.Html : _translatedHtml.GetValueOrDefault(_culture);
        SchedulePreview();
    }

    private void RemoveTranslation()
    {
        (_title, _content) = (string.Empty, string.Empty);
        _preview = null;
    }

    private static string[] Lines(string text) => text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // the plain tag at the cursor: the visual editor shows it as a chip, the preview as the web component
    private async Task InsertWidgetAsync()
    {
        if (_widgets is { Count: > 0 } widgets && await WidgetInsertDialog.ShowAsync(Dialogs, L, widgets, _sets) is { } tag && _html is not null)
        {
            await _html.InsertHtmlAsync(tag);
        }
    }

    // a web component's chip clicked in the visual editor: the dialog with its attributes; Apply rewrites only those in the element's start tag, its
    // other attributes (class, id, style, data-*), its children and its end tag stay as written; other chips (tables, logic) stay
    private async Task<string?> EditWidgetAsync(string raw) =>
        _widgets is { Count: > 0 } widgets && CmsWidgetSegments.ReadTag(raw) is { } tag
            && widgets.FirstOrDefault(w => string.Equals(w.Tag, tag.Name, StringComparison.OrdinalIgnoreCase)) is { } widget
            && await WidgetInsertDialog.ShowAsync(Dialogs, L, widgets, _sets, widget, WidgetPropertyEditor.FromAttributes(widget, tag.Attributes)) is { } edited
            ? CmsWidgetSegments.WithAttributes(raw, widget, edited)
            : null;

    private async Task SaveAsync()
    {
        _busy = true;
        try
        {
            var request = Request();
            var saved = Id is { } id ? await Api.UpdatePageAsync(id, request) : await Api.CreatePageAsync(request);
            Snackbar.Add(L["Saved as version {0}", saved.Version], Severity.Success);
            var created = Id is null;
            // saved first, so going to the new address asks nothing
            Show(saved);
            if (created)
            {
                _shownId = saved.Id;
                Nav.NavigateTo(Links.Href($"/admin/pages/{saved.Id}") ?? string.Empty, replace: true);
            }
        }
        catch (ApiException e) when (e.Status == 409)
        {
            Conflict();
        }
        catch (ApiException e)
        {
            ShowErrors(e);
        }
        catch (HttpRequestException)
        {
            ClearMessages();
            _problems.Add(L["The server cannot be reached."]);
        }
        finally
        {
            _busy = false;
        }
    }

    // another save came first: the input stays, the warning bar offers the newest version
    private void Conflict() => _changedElsewhere = L[SaveCmsPageRequest.ChangedMeanwhile];

    private void ShowErrors(ApiException e)
    {
        ClearMessages();
        if (e.Errors is not { Count: > 0 } errors)
        {
            _problems.Add(L[e.Title ?? e.Message]);
            return;
        }

        foreach (var (key, messages) in errors)
        {
            // the request is validated as "Page": Page.Slug, Page.Title, ...
            var field = key.StartsWith("Page.", StringComparison.Ordinal) ? key["Page.".Length..] : key;
            // an entry of a list (AllowedIpRanges[2]) shows at its field
            field = field.Split('[')[0];
            if (field is "Title" or "Slug" or "Content" or "RoleIds" or "GroupIds" or "AllowedIpRanges" or "AllowedDomains")
            {
                _errors[field] = [.. _errors.GetValueOrDefault(field, []).Concat(messages).Distinct()];
            }
            else
            {
                _problems.AddRange(messages.Select(m => L[m]));
            }
        }

        ShowOwnErrors();
    }

    // a message about the page's own title or content shows at its field: the default language comes back into view
    private void ShowOwnErrors()
    {
        if (_culture.Length > 0 && (_errors.ContainsKey("Title") || _errors.ContainsKey("Content")))
        {
            SwitchCulture(string.Empty);
        }
    }

    private string? Error(string field) => _errors.TryGetValue(field, out var messages) ? string.Join(" ", messages.Select(m => L[m])) : null;

    private void Restored(CmsPageDto page)
    {
        Show(page);
        Snackbar.Add(L["Restored as version {0}", page.Version], Severity.Success);
    }

    private async Task DeleteAsync()
    {
        if (_loaded is { } page
            && await Dialogs.ConfirmAsync(L["Delete page"], L["Delete {0} with all its versions? This cannot be undone.", page.Title], L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever)
            && await Snackbar.RunAsync(() => Api.DeletePageAsync(page.Id), L["{0} deleted", page.Title]))
        {
            _leaving = true;
            Nav.NavigateTo(Links.Href("/admin/pages") ?? string.Empty);
        }
    }

    private async Task ConfirmLeaveAsync(LocationChangingContext context)
    {
        if (!_leaving && Dirty && !await Dialogs.ConfirmAsync(L["Unsaved changes"], L["Leave without saving? Your changes to this page are lost."], L["Leave"], L["Stay"],
                Icons.Material.Outlined.EditNote))
        {
            context.PreventNavigation();
        }
    }

    /// <summary>An address from a title: lower case, umlauts spelled out, accents dropped, everything else a hyphen ("Über uns" is "ueber-uns").</summary>
    internal static string SuggestSlug(string title)
    {
        var text = title.Trim().ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var plain = string.Concat(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        var slug = NotSlug().Replace(plain, "-").Trim('-');
        return slug.Length > SaveCmsPageRequest.SlugLength ? slug[..SaveCmsPageRequest.SlugLength].TrimEnd('-') : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();

    public void Dispose()
    {
        _previewing?.Cancel();
        _previewing?.Dispose();
    }
}
