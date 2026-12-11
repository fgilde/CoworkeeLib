using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Chat;
using Coworkee.Contracts.Chat;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The people picker of an organisation with 20 000 people, the chats of groups and the members of a group chat.</summary>
public sealed class ChatGroupsTests : ClientTestBase
{
    private const int People = 20_000;
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Bob = Guid.CreateVersion7();
    private static readonly Guid SalesId = Guid.CreateVersion7();
    private static readonly Guid SalesChatId = Guid.CreateVersion7();
    private readonly List<ChatContactDto> _everyone = [.. Enumerable.Range(0, People).Select(i => new ChatContactDto(Guid.NewGuid(), $"Person {i:00000}", null, null, 0))];

    public ChatGroupsTests()
    {
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Me.ToString())).SetPolicies(Security.PermissionPolicy.For(ChatPermissions.Use));
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ChatPermissions.Use]);
        // a server that searches and pages like the real one
        ChatApi.GetContactsAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var search = call.ArgAt<string?>(0);
            return _everyone.Where(p => search is null || p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).Skip(call.ArgAt<int>(1)).Take(call.ArgAt<int>(2)).ToList();
        });
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs([]);
        ChatApi.GetChatGroupsAsync(null, 0, 0, default).ReturnsForAnyArgs([new ChatGroupDto(SalesId, "Sales", null)]);
        ChatApi.OpenGroupChatAsync(SalesId, Arg.Any<CancellationToken>()).Returns(SalesChat());
        ChatApi.GetChatAsync(SalesChatId, Arg.Any<CancellationToken>()).Returns(SalesChat());
        ChatApi.GetMessagesAsync(SalesChatId, null, null, default).ReturnsForAnyArgs([]);
        ChatApi.GetMembersAsync(SalesChatId, null, 0, 0, default).ReturnsForAnyArgs(
            [new ChatMemberDto(Bob, "Bob Builder", null, false), new ChatMemberDto(Me, "Ada", null, false)]);
    }

    private static ChatConversationDto SalesChat() =>
        new(SalesChatId, true, "Sales", [], null, null, 0) { GroupId = SalesId, MemberCount = 4_812 };

    [Fact]
    public async Task The_people_picker_shows_a_page_of_twenty_thousand_people_and_asks_the_server_while_typing()
    {
        var dialogs = Render<MudDialogProvider>();
        var picked = dialogs.InvokeAsync(() => Services.GetRequiredService<IDialogService>().PickPeopleAsync("Chat with…"));

        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-person]").Count.ShouldBe(IChatApi.PageSize));
        await ChatApi.Received(1).GetContactsAsync(null, 0, IChatApi.PageSize + 1, Arg.Any<CancellationToken>());
        dialogs.Find("[data-testid='chat-people-more']");

        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='chat-people-more'] button, button[data-testid='chat-people-more']").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-person]").Count.ShouldBeInRange(IChatApi.PageSize + 1, 2 * IChatApi.PageSize));
        await ChatApi.Received(1).GetContactsAsync(null, IChatApi.PageSize, IChatApi.PageSize + 1, Arg.Any<CancellationToken>());

        dialogs.Find("input[data-testid='chat-people-filter'], [data-testid='chat-people-filter'] input").Input("Person 12345");
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-person]").Count.ShouldBe(1), TimeSpan.FromSeconds(3));
        await ChatApi.Received(1).GetContactsAsync("Person 12345", 0, IChatApi.PageSize + 1, Arg.Any<CancellationToken>());
        dialogs.FindAll("[data-testid='chat-people-more']").ShouldBeEmpty();

        await dialogs.InvokeAsync(() => dialogs.Find("[data-person]").Click());
        (await picked)!.UserIds.ShouldBe([_everyone[12345].UserId]);
    }

    [Fact]
    public async Task A_group_chat_opens_from_the_groups_of_the_user_and_lists_its_members_from_the_server()
    {
        var dialogs = Render<MudDialogProvider>();
        Render<MudPopoverProvider>();
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.Find("[data-testid='chat-open-group']"));
        page.FindAll("[data-testid='chat-new-group']").ShouldBeEmpty();

        // the click waits for the dialog
        var picking = page.Find("[data-testid='chat-open-group']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find($"[data-group='{SalesId}']"));
        await dialogs.InvokeAsync(() => dialogs.Find($"[data-group='{SalesId}']").ClickAsync(new()));
        await picking;

        page.WaitForAssertion(() => page.Find("[data-testid='chat-title']").TextContent.ShouldBe("Sales"));
        await ChatApi.Received(1).OpenGroupChatAsync(SalesId, Arg.Any<CancellationToken>());
        page.Find("[data-testid='chat-member-count']").TextContent.ShouldContain("4812");

        _ = page.Find("[data-testid='chat-members-open']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-member]").Count.ShouldBe(2));
        dialogs.FindAll("[data-testid='chat-member-menu']").ShouldBeEmpty();
        dialogs.FindAll("[data-testid='chat-members-add']").ShouldBeEmpty();
    }

    [Fact]
    public void New_messages_move_a_chat_up_without_reloading_the_list()
    {
        var other = Guid.CreateVersion7();
        ChatApi.GetChatsAsync(default).ReturnsForAnyArgs(
        [
            new ChatConversationDto(other, true, "Lunch", [], "old", DateTimeOffset.UtcNow.AddMinutes(-5), 0),
            SalesChat() with { LastAt = DateTimeOffset.UtcNow.AddMinutes(-10) },
        ]);
        var page = Render<Pages.Chat>();
        page.WaitForAssertion(() => page.FindAll("[data-conversation]").Count.ShouldBe(2));
        ChatApi.ClearReceivedCalls();

        Services.GetRequiredService<FakeRealtimeConnection>().Push($"user:{Me}", ChatEvents.Message,
            new ChatMessageDto(Guid.CreateVersion7(), Bob, null, "Kick-off at 9", DateTimeOffset.UtcNow, null) { ConversationId = SalesChatId });

        page.WaitForAssertion(() =>
        {
            var first = page.FindAll("[data-conversation]")[0];
            first.GetAttribute("data-conversation").ShouldBe(SalesChatId.ToString());
            first.TextContent.ShouldContain("Kick-off at 9");
            first.TextContent.ShouldContain("1");
        });
        ChatApi.DidNotReceiveWithAnyArgs().GetChatsAsync(default);
    }
}
