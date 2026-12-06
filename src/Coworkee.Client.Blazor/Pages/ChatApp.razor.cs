using Coworkee.Client.Blazor.Components;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// The chat without the app's navigation (/chat/app, page key <c>chat-app</c>): the whole chat, or with <c>?c={id}&amp;solo=1</c> one chat. The windows
/// the chat page and the mini chats pop out show it; browsers install it as an app of its own.
/// </summary>
public partial class ChatApp
{
    [Inject] private LayoutState Layout { get; set; } = null!;

    protected override void OnInitialized() => Layout.SetBare(true);
}
