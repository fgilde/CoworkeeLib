using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// Picks a person to chat with (one click), or several people for a group or to add to one. The server searches and pages: the dialog never holds
/// the whole organisation, which can be thousands of people.
/// </summary>
public partial class ChatPeopleDialog
{
    /// <summary>Milliseconds the search waits for the next key.</summary>
    public const int Debounce = 300;

    private readonly Dictionary<Guid, string> _selected = [];
    private List<ChatContactDto>? _people;
    private string? _filter;
    private string? _name;
    private bool _more;
    private bool _loading;
    private int _asked;
    private int _skip;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Parameter] public bool Multiple { get; set; }

    /// <summary>A new group: asks for its name too.</summary>
    [Parameter] public bool AskName { get; set; }

    [Parameter] public IReadOnlyCollection<Guid> Exclude { get; set; } = [];

    protected override Task OnInitializedAsync() => LoadAsync(false);

    private Task SearchAsync(string? text)
    {
        _filter = text;
        return LoadAsync(false);
    }

    private Task MoreAsync() => LoadAsync(true);

    // a page more than shown tells whether there is more; an answer to an older search is dropped
    private async Task LoadAsync(bool append)
    {
        var asked = ++_asked;
        var skip = append ? _skip : 0;
        _loading = true;
        await Snackbar.RunAsync(async () =>
        {
            var page = await Api.GetContactsAsync(string.IsNullOrWhiteSpace(_filter) ? null : _filter.Trim(), skip, IChatApi.PageSize + 1);
            if (asked != _asked)
            {
                return;
            }

            _more = page.Count > IChatApi.PageSize;
            _skip = skip + Math.Min(page.Count, IChatApi.PageSize);
            var shown = page.Take(IChatApi.PageSize).Where(p => !Exclude.Contains(p.UserId));
            _people = append && _people is not null ? [.. _people, .. shown.Where(p => _people.All(x => x.UserId != p.UserId))] : [.. shown];
        });
        _loading = false;
    }

    private void Pick(ChatContactDto person)
    {
        if (!Multiple)
        {
            Dialog.Close(DialogResult.Ok(new ChatPeoplePick([person.UserId])));
        }
        else if (!_selected.Remove(person.UserId))
        {
            _selected[person.UserId] = person.Name;
        }
    }

    private void Done() => Dialog.Close(DialogResult.Ok(new ChatPeoplePick([.. _selected.Keys], _name?.Trim())));

    private void Cancel() => Dialog.Cancel();
}
