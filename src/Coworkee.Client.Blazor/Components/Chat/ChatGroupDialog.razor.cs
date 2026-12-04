using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>Picks one of the user's groups (organisation units) to open its chat; the server searches and pages.</summary>
public partial class ChatGroupDialog
{
    private List<ChatGroupDto>? _groups;
    private string? _filter;
    private bool _more;
    private int _asked;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    protected override Task OnInitializedAsync() => LoadAsync(false);

    private Task SearchAsync(string? text)
    {
        _filter = text;
        return LoadAsync(false);
    }

    private Task MoreAsync() => LoadAsync(true);

    // a page and one more tells whether there is more; an answer to an older search is dropped
    private async Task LoadAsync(bool append)
    {
        var asked = ++_asked;
        var skip = append ? _groups?.Count ?? 0 : 0;
        await Snackbar.RunAsync(async () =>
        {
            var page = await Api.GetChatGroupsAsync(string.IsNullOrWhiteSpace(_filter) ? null : _filter.Trim(), skip, IChatApi.PageSize + 1);
            if (asked == _asked)
            {
                _more = page.Count > IChatApi.PageSize;
                _groups = [.. append ? _groups ?? [] : [], .. page.Take(IChatApi.PageSize)];
            }
        });
    }
}
