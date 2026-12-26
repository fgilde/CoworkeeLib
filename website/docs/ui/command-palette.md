# Command palette

**Ctrl+K** (**Cmd+K** on a Mac) or the search button in the app bar opens the command palette: one box for pages, records, actions and the assistant. It works without a mouse: type, move with the arrow keys, open with **Enter**, close with **Esc**. On a phone it opens as a sheet at the top.

If you press **Enter** right after typing, the chosen entry opens only when it is exactly what you typed (ignoring case), such as a full shipment number or a command's name. Otherwise all results open (`/search?q=`), also while the search is still running or when nothing was found. Once you have chosen an entry with the arrows or the mouse, **Enter** opens it. **Ctrl+Enter** (**Cmd+Enter**) always opens all results; the footer shows the shortcut.

What it finds:

- **Pages**: the navigation entries the user sees, as the menu shows them. The administrator's arrangement, *Visible for*, own links and targets apply, and so do the rules for permission, feature and tenant. Each entry opens as it does in the menu, for example in a new tab, or on the frame page if it shows another site in the layout ([How an entry opens](client.md#how-an-entry-opens)).
- **Records** from the [global search](../web/global-search.md) of the server, once two letters are typed: users, files, reports and the sets your modules register with `AddGlobalSearch`. They appear group by group as the providers find them, and the entry you chose stays chosen. *Show all results* opens `/search?q=` with a filter per type. If a [client entity](client-entities.md) has its copy in the browser, its records appear at once, before the server answers, see [local copies first](../web/global-search.md#local-copies-first).
- **Actions**: dark or light mode, another theme, another language, another active role, and your own commands like *New product*.
- **Chat**: *Chat with…* picks a person and opens a [mini chat](../modules/chat.md#mini-chats); `@name` lists the matching people to chat with right away (with the Chat module and its permission).
- **Ask the assistant: …** as the last entry, when the [assistant](../modules/ai.md) is set up and the user may chat. It opens the assistant window with the text in the input.

The search is fuzzy: `nwprd` finds *New product*, and the matching letters are highlighted. As long as nothing is typed, the palette shows the links the user opened last (*Recent*, kept in the browser).

## Your own entries

```csharp
// an action: a link or any code
builder.Services.AddCommandPaletteCommand(new CommandPaletteCommand("New product", Icons.Material.Outlined.Add,
    CatalogPermissions.Products.Create, Href: "/catalog/products?new=1"));
```

`Permission` hides the command from users who don't have it, `Keywords` adds search words, and `Run` (it gets the `IServiceProvider`) runs code instead of opening `Href`. If a page has a `CoworkeeDataTable` with `OnCreate`, `?new=1` opens its create dialog once (with `CreatePermission`, only for users who have it). A *New ...* command therefore needs nothing more than that link. Records are registered on the server, next to their OData set, see [Global search](../web/global-search.md).

For anything else that lives in the browser, write a provider (data of the server belongs in a global search provider). It gets the text typed so far and returns items; the palette filters and ranks them unless you set `Matched = true` because you searched yourself.

```csharp
public sealed class HelpArticles(IHelpApi help) : ICommandPaletteProvider
{
    public async Task<IEnumerable<CommandPaletteItem>> GetItemsAsync(string query, CancellationToken cancellationToken) =>
        query.Length < 3 ? [] : (await help.SearchAsync(query, cancellationToken))
            .Select(a => new CommandPaletteItem("Help", a.Title) { Icon = Icons.Material.Outlined.HelpOutline, Href = a.Url, Matched = true });
}

builder.Services.AddCommandPaletteProvider<HelpArticles>();
```

`Order` sorts the groups by their smallest value (pages 0, records 10, actions 20, the assistant last), `Keywords` adds words the search looks at, `Subtitle` is a second line, and `Run` replaces the link with your own code. Items with a link appear under *Recent* after they have been used.
