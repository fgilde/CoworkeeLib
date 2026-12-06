using System.Text.Json;
using System.Text.Json.Nodes;

namespace Coworkee.Client.Blazor.Chat;

/// <summary>
/// The arrangement of the chat page's panels as dockview saved it (chat.js keeps it per user and browser): which chats are open, side by side or
/// as tabs, and how big. <see cref="Restore"/> takes out every panel the page cannot show any more (a chat that was hidden, left or taken away).
/// </summary>
/// <param name="Json">The arrangement for <c>MudExDockLayout.InitialLayoutJson</c>.</param>
/// <param name="Panels">The panels left, in the order of the arrangement.</param>
/// <param name="Active">The panel that was in front last.</param>
public sealed record ChatPanelLayout(string Json, IReadOnlyList<string> Panels, string? Active)
{
    /// <summary>
    /// The saved arrangement without the panels <paramref name="keep"/> says no to; null when nothing is saved, it cannot be read, the list
    /// (<paramref name="required"/>) is not in it or no other panel is left.
    /// </summary>
    public static ChatPanelLayout? Restore(string? json, string required, Func<string, bool> keep)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(json) is not JsonObject layout || layout["grid"]?["root"] is not JsonObject root || layout["panels"] is not JsonObject panels)
            {
                return null;
            }

            bool Keeps(string? id) => id is not null && (id == required || keep(id)) && panels.ContainsKey(id);
            var order = new List<string>();
            if (!Prune(root, Keeps, order) || !order.Contains(required) || order.Count < 2)
            {
                return null;
            }

            foreach (var id in panels.Select(p => p.Key).Where(id => !order.Contains(id)).ToList())
            {
                panels.Remove(id);
            }

            // the page shows no floating groups and no windows of dockview's own
            layout.Remove("floatingGroups");
            layout.Remove("popoutGroups");
            var active = FindGroup(root, layout["activeGroup"]?.GetValue<string>()) is { } group ? group["activeView"]?.GetValue<string>() : null;
            if (active is null)
            {
                layout.Remove("activeGroup");
            }

            return new ChatPanelLayout(layout.ToJsonString(), order, active);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    // false: nothing of the node is left and it goes
    private static bool Prune(JsonObject node, Func<string?, bool> keeps, List<string> order)
    {
        switch (node["type"]?.GetValue<string>())
        {
            case "leaf" when node["data"] is JsonObject group && group["views"] is JsonArray views:
                foreach (var view in views.ToList())
                {
                    var id = view?.GetValue<string>();
                    if (keeps(id) && !order.Contains(id!))
                    {
                        order.Add(id!);
                    }
                    else
                    {
                        views.Remove(view);
                    }
                }

                if (views.Count == 0)
                {
                    return false;
                }

                if (!views.Any(v => v?.GetValue<string>() == group["activeView"]?.GetValue<string>()))
                {
                    group["activeView"] = views[0]!.GetValue<string>();
                }

                return true;
            case "branch" when node["data"] is JsonArray children:
                foreach (var child in children.ToList())
                {
                    if (child is not JsonObject childNode || !Prune(childNode, keeps, order))
                    {
                        children.Remove(child);
                    }
                }

                return children.Count > 0;
            default:
                return false;
        }
    }

    private static JsonObject? FindGroup(JsonObject node, string? groupId)
    {
        if (groupId is null)
        {
            return null;
        }

        if (node["data"] is JsonObject group)
        {
            return group["id"]?.GetValue<string>() == groupId ? group : null;
        }

        return node["data"] is JsonArray children ? children.OfType<JsonObject>().Select(c => FindGroup(c, groupId)).FirstOrDefault(g => g is not null) : null;
    }
}
