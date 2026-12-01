using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Cms.Pages.Admin;

/// <summary>
/// Creates (<c>admin/pages/new</c>) or edits (<c>admin/pages/{Id}</c>) a page: content with a live preview from the server, access, placement and
/// the versions. Validation messages of the API show at their fields.
/// </summary>
public partial class CmsPageEditor : IDisposable
{
    private const int PreviewDelayMilliseconds = 400;

    private CmsPageDto? _loaded;
    // why the page cannot be edited (missing, refused); the form stays hidden then, so nothing empty is saved over it
    private string? _unavailable;
    private bool _busy;
    private int _version;

    private string _title = string.Empty;
    private string _slug = string.Empty;
    private bool _slugEdited;
    private CmsFormat _format = CmsFormat.Markdown;
    private string _content = string.Empty;
    private string? _preview;
    private string? _icon;
    private bool _withLayout = true;
    private CmsAccess _access = CmsAccess.SignedIn;
    private List<Guid> _roleIds = [];
    private List<Guid> _groupIds = [];
    private bool _inFooter;
    private int _footerOrder;

    private IReadOnlyList<RoleDto> _roles = [];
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

    private string AccessHint => L[_access switch
    {
        CmsAccess.Anonymous => "Everyone can open the page, also without signing in, e.g. an imprint.",
        CmsAccess.SignedIn => "Every signed-in user of the tenant can open the page.",
        CmsAccess.Roles => "Users with one of the chosen roles can open the page.",
        _ => "Members of the chosen groups and of the groups above them can open the page; sub-groups only when chosen too.",
    }];

    protected override async Task OnInitializedAsync()
    {
        // the pickers name roles and groups; an administrator without Roles.View or Groups.View still edits the rest
        try
        {
            _roles = await Identity.GetRolesAsync();
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
        }

        _groupNames = await VisibleFor.GroupNamesAsync(Identity);
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Id is { } id && _loaded?.Id != id)
        {
            try
            {
                Show(await Api.GetPageAsync(id));
            }
            catch (ApiException e)
            {
                _unavailable = e.Status == 404 ? L["The page does not exist."] : L[e.Title ?? e.Message];
            }
        }
    }

    private void Show(CmsPageDto page)
    {
        _loaded = page;
        _version = page.Version;
        _title = page.Title;
        _slug = page.Slug;
        _slugEdited = true;
        _format = page.Format;
        _content = page.Content;
        _preview = page.Html;
        _icon = page.Icon;
        _withLayout = page.WithLayout;
        _access = page.Access;
        _roleIds = [.. page.RoleIds];
        _groupIds = [.. page.GroupIds];
        _inFooter = page.InFooter;
        _footerOrder = page.FooterOrder;
    }

    private void TitleChanged(string? title)
    {
        _title = title ?? string.Empty;
        if (!_slugEdited)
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
        var previewing = _previewing = new CancellationTokenSource();
        var request = new CmsPreviewRequest(_format, _content);
        _ = InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(PreviewDelayMilliseconds, previewing.Token);
                var html = string.IsNullOrWhiteSpace(request.Content) ? string.Empty : await Api.PreviewAsync(request, previewing.Token);
                if (!previewing.IsCancellationRequested)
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

    private SaveCmsPageRequest Request() => new(
        _slug, _title.Trim(), _format, _content, string.IsNullOrWhiteSpace(_icon) ? null : _icon, _withLayout, _access,
        _access == CmsAccess.Roles ? _roleIds : [], _access == CmsAccess.Groups ? _groupIds : [], _inFooter, _footerOrder);

    private async Task SaveAsync()
    {
        _busy = true;
        try
        {
            var request = Request();
            var saved = Id is { } id ? await Api.UpdatePageAsync(id, request) : await Api.CreatePageAsync(request);
            _errors = [];
            _problems = [];
            Snackbar.Add(L["Saved as version {0}", saved.Version], Severity.Success);
            if (Id is null)
            {
                Nav.NavigateTo(Links.Href($"/admin/pages/{saved.Id}") ?? string.Empty, replace: true);
            }

            Show(saved);
        }
        catch (ApiException e)
        {
            ShowErrors(e);
        }
        finally
        {
            _busy = false;
        }
    }

    private void ShowErrors(ApiException e)
    {
        _errors = [];
        _problems = [];
        if (e.Errors is not { Count: > 0 } errors)
        {
            _problems.Add(L[e.Title ?? e.Message]);
            return;
        }

        foreach (var (key, messages) in errors)
        {
            // the request is validated as "Page": Page.Slug, Page.Title, ...
            var field = key.StartsWith("Page.", StringComparison.Ordinal) ? key["Page.".Length..] : key;
            if (field is "Title" or "Slug" or "Content" or "RoleIds" or "GroupIds")
            {
                _errors[field] = [.. _errors.GetValueOrDefault(field, []), .. messages];
            }
            else
            {
                _problems.AddRange(messages.Select(m => L[m]));
            }
        }
    }

    private string? Error(string field) => _errors.TryGetValue(field, out var messages) ? string.Join(" ", messages.Select(m => L[m])) : null;

    private void Restored(CmsPageDto page)
    {
        Show(page);
        _errors = [];
        _problems = [];
        Snackbar.Add(L["Restored as version {0}", page.Version], Severity.Success);
    }

    private async Task DeleteAsync()
    {
        if (_loaded is { } page
            && await Dialogs.ConfirmAsync(L["Delete page"], L["Delete {0} with all its versions? This cannot be undone.", page.Title], L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever)
            && await Snackbar.RunAsync(() => Api.DeletePageAsync(page.Id), L["{0} deleted", page.Title]))
        {
            Nav.NavigateTo(Links.Href("/admin/pages") ?? string.Empty);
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

    public void Dispose() => _previewing?.Cancel();
}
