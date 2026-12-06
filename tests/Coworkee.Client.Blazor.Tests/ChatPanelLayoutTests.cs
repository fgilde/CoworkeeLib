using System.Text.Json.Nodes;
using Coworkee.Client.Blazor.Chat;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The saved arrangement of the chat page's panels: what comes back after a reload, and what is left out.</summary>
public sealed class ChatPanelLayoutTests
{
    // the list, a group with two chats as tabs (the hidden one in front) and a group with one more chat beside it; the last group was in front
    private const string Saved = """
        {"grid":{"root":{"type":"branch","data":[
            {"type":"leaf","data":{"views":["chat-list"],"activeView":"chat-list","id":"1"},"size":300},
            {"type":"leaf","data":{"views":["chat-a","chat-hidden"],"activeView":"chat-hidden","id":"2"},"size":500},
            {"type":"leaf","data":{"views":["chat-gone"],"activeView":"chat-gone","id":"3"},"size":400}],"size":700},
          "width":1200,"height":700,"orientation":"HORIZONTAL"},
         "panels":{"chat-list":{"id":"chat-list","title":"Chats"},"chat-a":{"id":"chat-a","title":"A"},"chat-hidden":{"id":"chat-hidden","title":"Hidden (2)"},
                   "chat-gone":{"id":"chat-gone","title":"Gone"}},
         "activeGroup":"3","floatingGroups":[],"popoutGroups":[]}
        """;

    [Fact]
    public void A_restored_arrangement_leaves_out_the_chats_the_user_cannot_see_and_the_groups_they_leave_empty()
    {
        var layout = ChatPanelLayout.Restore(Saved, "chat-list", id => id == "chat-a")!;

        layout.Panels.ShouldBe(["chat-list", "chat-a"]);
        var json = JsonNode.Parse(layout.Json)!;
        var groups = json["grid"]!["root"]!["data"]!.AsArray();
        groups.Count.ShouldBe(2);
        groups[1]!["data"]!["views"]!.AsArray().Select(v => v!.GetValue<string>()).ShouldBe(["chat-a"]);
        // the tab in front went: the one left comes to the front
        groups[1]!["data"]!["activeView"]!.GetValue<string>().ShouldBe("chat-a");
        json["panels"]!.AsObject().Select(p => p.Key).ShouldBe(["chat-list", "chat-a"]);
        // the group in front went with its chat
        json["activeGroup"].ShouldBeNull();
        layout.Active.ShouldBeNull();
        json["floatingGroups"].ShouldBeNull();
        json["popoutGroups"].ShouldBeNull();
        layout.Json.ShouldNotContain("hidden");
        layout.Json.ShouldNotContain("gone");
    }

    [Fact]
    public void A_restored_arrangement_keeps_the_tab_that_was_in_front()
    {
        var layout = ChatPanelLayout.Restore(Saved, "chat-list", _ => true)!;

        layout.Panels.ShouldBe(["chat-list", "chat-a", "chat-hidden", "chat-gone"]);
        layout.Active.ShouldBe("chat-gone");
        JsonNode.Parse(layout.Json)!["activeGroup"]!.GetValue<string>().ShouldBe("3");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"grid":{},"panels":{}}""")]
    public void Nothing_readable_saved_restores_nothing(string? saved) => ChatPanelLayout.Restore(saved, "chat-list", _ => true).ShouldBeNull();

    [Fact]
    public void Without_the_list_or_without_a_chat_left_nothing_is_restored()
    {
        ChatPanelLayout.Restore(Saved, "chat-list", _ => false).ShouldBeNull();
        ChatPanelLayout.Restore(Saved.Replace("\"chat-list\"", "\"other\""), "chat-list", _ => true).ShouldBeNull();
    }
}
