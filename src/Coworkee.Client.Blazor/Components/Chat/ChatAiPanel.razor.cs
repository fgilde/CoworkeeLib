using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Ai;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// An AI chat on the chat page: one conversation of the assistant (the same as in the assistant window, <see cref="AssistantConversation"/>), with
/// the AI's avatar and mark, renamed or deleted from its menu. The chat page keeps <see cref="Session"/> current and takes it away on <see cref="Gone"/>.
/// </summary>
public partial class ChatAiPanel
{
    /// <summary>The title the server gives a conversation before its first question.</summary>
    public const string NewTitle = "New conversation";

    [Inject] private IAssistantApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ChatDock Dock { get; set; } = null!;

    [Parameter, EditorRequired] public AiSessionDto Session { get; set; } = null!;

    /// <summary>
    /// <see cref="Session"/> does not exist yet: the first message creates it with its id. Until then there is nothing to rename, delete or open in a
    /// window of its own.
    /// </summary>
    [Parameter] public bool Draft { get; set; }

    /// <summary>The AI chat opened in a window of its own; offered only when set.</summary>
    [Parameter] public EventCallback<Guid> PoppedOut { get; set; }

    /// <summary>Shows the back arrow (one chat at a time on a phone).</summary>
    [Parameter] public EventCallback Back { get; set; }

    /// <summary>The conversation changed here: renamed, or a new title after the first answer.</summary>
    [Parameter] public EventCallback<AiSessionDto> Changed { get; set; }

    /// <summary>The user deleted it.</summary>
    [Parameter] public EventCallback<Guid> Gone { get; set; }

    /// <summary>The title to show: the first question, or "New conversation" in the user's language.</summary>
    public static string TitleOf(AiSessionDto session, CoworkeeLocalizer l) => session.Title == NewTitle ? l[NewTitle] : session.Title;

    private async Task PopOutAsync()
    {
        if (await Dock.PopOutAiAsync(Session.Id))
        {
            await PoppedOut.InvokeAsync(Session.Id);
        }
        else
        {
            Snackbar.Add(L["The window could not be opened. Allow pop-ups for this site."], Severity.Warning);
        }
    }

    private async Task RenameAsync()
    {
        var session = Session;
        var title = await Dialogs.PromptAsync(L["Rename"], L["Title"], TitleOf(session, L), L["Save"], L["Cancel"], canConfirm: t => !string.IsNullOrWhiteSpace(t));
        if (!string.IsNullOrWhiteSpace(title) && await Snackbar.RunAsync(() => Api.RenameSessionAsync(session.Id, title.Trim())))
        {
            await Changed.InvokeAsync(session with { Title = title.Trim() });
        }
    }

    private async Task DeleteAsync()
    {
        var session = Session;
        if (await Dialogs.ConfirmAsync(L["Delete AI chat"], L["Delete {0}? This cannot be undone.", TitleOf(session, L)], L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever)
            && await Snackbar.RunAsync(() => Api.DeleteSessionAsync(session.Id)))
        {
            await Gone.InvokeAsync(session.Id);
        }
    }
}
