using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components.Chat;

public static class ChatPeopleDialogs
{
    public static async Task<ChatPeoplePick?> PickPeopleAsync(
        this IDialogService dialogs, string title, bool multiple = false, bool askName = false, IReadOnlyCollection<Guid>? exclude = null)
    {
        var reference = await dialogs.ShowExAsync<ChatPeopleDialog>(title, new DialogParameters<ChatPeopleDialog>
        {
            { d => d.Multiple, multiple },
            { d => d.AskName, askName },
            { d => d.Exclude, exclude ?? [] },
        }, Data.EditDialogExtensions.Small());
        return await reference.Result is { Canceled: false, Data: ChatPeoplePick pick } ? pick : null;
    }

    /// <summary>One of the user's groups whose chat to open; null when he cancels.</summary>
    public static async Task<Contracts.Chat.ChatGroupDto?> PickChatGroupAsync(this IDialogService dialogs, string title)
    {
        var reference = await dialogs.ShowExAsync<ChatGroupDialog>(title, new DialogParameters<ChatGroupDialog>(), Data.EditDialogExtensions.Small());
        return await reference.Result is { Canceled: false, Data: Contracts.Chat.ChatGroupDto group } ? group : null;
    }

    /// <summary>The people in a chat; admins of a free group chat manage them there.</summary>
    public static async Task ShowChatMembersAsync(this IDialogService dialogs, string title, Contracts.Chat.ChatConversationDto chat, Guid me)
    {
        var reference = await dialogs.ShowExAsync<ChatMembersDialog>(title, new DialogParameters<ChatMembersDialog>
        {
            { d => d.Chat, chat },
            { d => d.Me, me },
        }, Data.EditDialogExtensions.Small());
        await reference.Result;
    }
}
