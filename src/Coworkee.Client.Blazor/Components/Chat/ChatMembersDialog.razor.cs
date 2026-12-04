using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// The people in a chat, searched and paged by the server (the chat of a group can have thousands); admins of a free group chat add and remove
/// people and make others admins here.
/// </summary>
public partial class ChatMembersDialog
{
    private List<ChatMemberDto>? _members;
    private string? _filter;
    private bool _more;
    private int _asked;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Parameter, EditorRequired] public ChatConversationDto Chat { get; set; } = null!;

    [Parameter] public Guid Me { get; set; }

    private bool IsAdmin => Chat.GroupId is null && Chat.IsGroup && Chat.Members.Any(m => m.UserId == Me && m.IsOwner);

    protected override Task OnInitializedAsync() => LoadAsync(false);

    private Task SearchAsync(string? text)
    {
        _filter = text;
        return LoadAsync(false);
    }

    private Task MoreAsync() => LoadAsync(true);

    private async Task LoadAsync(bool append)
    {
        var asked = ++_asked;
        var skip = append ? _members?.Count ?? 0 : 0;
        await Snackbar.RunAsync(async () =>
        {
            var page = await Api.GetMembersAsync(Chat.Id, string.IsNullOrWhiteSpace(_filter) ? null : _filter.Trim(), skip, IChatApi.PageSize + 1);
            if (asked == _asked)
            {
                _more = page.Count > IChatApi.PageSize;
                _members = [.. append ? _members ?? [] : [], .. page.Take(IChatApi.PageSize)];
            }
        });
    }

    private async Task SetOwnerAsync(ChatMemberDto member, bool isOwner)
    {
        if (await Snackbar.RunAsync(async () => Chat = await Api.SetOwnerAsync(Chat.Id, member.UserId, isOwner)))
        {
            await LoadAsync(false);
        }
    }

    private async Task RemoveAsync(ChatMemberDto member)
    {
        if (await Dialogs.ConfirmAsync(L["Remove"], L["Remove {0} from the group?", member.Name], L["Remove"], L["Cancel"], Icons.Material.Outlined.PersonRemove)
            && await Snackbar.RunAsync(() => Api.RemoveMemberAsync(Chat.Id, member.UserId)))
        {
            _members?.Remove(member);
        }
    }

    private async Task AddAsync()
    {
        var present = _members?.Select(m => m.UserId).ToList() ?? [];
        if (await Dialogs.PickPeopleAsync(L["Add people"], multiple: true, exclude: present) is { } pick
            && await Snackbar.RunAsync(async () => Chat = await Api.AddMembersAsync(Chat.Id, pick.UserIds)))
        {
            await LoadAsync(false);
        }
    }
}
