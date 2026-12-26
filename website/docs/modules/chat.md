# Chat

`Coworkee.Chat` adds direct and group chats between the people of a tenant. Messages can be formatted, mention people and records, contain files and pictures, and be replied to, edited and deleted. There are reactions and read marks, and members see who is typing. Everything reaches the members over the [realtime hub](realtime.md) on their `user:{id}` topic, so every open tab updates at once.

![Chat page](../assets/screenshots/chat-light.webp){ .shot }

```csharp
[DependsOn(typeof(CoworkeeChatModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

The module depends on the identity, realtime, storage and background job modules. Files go to the [blob storage](storage.md), and a job deletes files that were never sent. If the app has the notifications module, mentions send notifications (see [Realtime and notifications](realtime.md#notifications)). The template adds the chat with the option `chat` (on by default).

To chat, users need the permission `Chat.Use` (*Chat with people of the tenant*). With it, the page *Chat* appears in the navigation (`/chat`; `?c={id}` opens a chat). In the library's layout the page fills the window below its header, in a layout of your own 75% of the window; see [Panels, windows and the chat app](#panels-windows-and-the-chat-app). Creating free group chats needs `Chat.Groups.Create` (*Create group chats*, includes `Chat.Use`). For the chats of a user's own groups, `Chat.Use` is enough. The [global search](../web/global-search.md) also finds chats (provider `chats`).

Only its members can read a chat. No permission, not even an administrator's, opens the messages of others.

## Panels, windows and the chat app

![Chat page with two chats side by side](../assets/screenshots/chat-panels-light.webp){ .shot }

On wide screens (from the `md` breakpoint, 960 px) the chat page is a [`MudExDockLayout`](https://www.mudex.org/) of MudBlazor.Extensions: the list and every open chat are panels.

- A chat you pick in the list opens as a tab next to the one in front; if it is already open, it comes to the front. Drag a tab to the side of another panel to show chats side by side, resize panels at their borders, and close a chat with the cross on its tab. The list cannot be closed. It starts at 340 px and leaves the rest to the chats. Narrow panels hide the member avatars and the member count in the head but keep its buttons.
- A chat in a background tab marks nothing as read. Its messages stay unread until it comes to the front, and the tab shows their number (*Bob (2)*).
- *Open in own window* in the head of a chat moves it from the dock into its own browser window. That window shows only this chat (`/chat/app?c={id}&solo=1`); if you open the same chat again, its window comes to the front. *Open the chat in its own window* above the list opens the whole chat there (`/chat/app`). When you hide or leave the chat, its window closes.
- The arrangement survives a reload: the open chats, whether they are side by side or tabs, the sizes and the tab in front. It is kept per user and browser (`localStorage`), separately for the page and for `/chat/app`. A chat the user can no longer see (hidden, left or removed from it) is left out without a message. The chat in the address (`?c=`) comes to the front. Closing the last chat clears the arrangement.
- On phones the page shows either the list or one chat with a back arrow.

The windows are separate pages of the app and not detached parts of the chat page. Each one signs in with the same cookie, has its own realtime connection and receives every message, read mark and change live, even after the window that opened it has moved on or closed. Dialogs, menus and the mention list open in the window itself. If the browser blocks pop-ups, the message is *The window could not be opened. Allow pop-ups for this site.*

A new message only shows a snackbar if the user is not already looking at the chat. For this, the windows of a user in the same browser tell each other which chats they show, over one `BroadcastChannel` per user. What counts are the panels in front, the open mini chats, a chat in its own window and the chat app, and only while the window is visible. A minimised window or a background tab does not count, and a window that closes signs off. So if a chat is open in its own window beside the app, the app shows no snackbars for it.

![The chat on its own, installed as an app](../assets/screenshots/chat-app-dark.webp){ .shot }

### The chat as an app of its own

`/chat/app` (library page key `chat-app`) shows only the chat and fills the window: no app bar, navigation, footer, mini chats or assistant.

Its pages link a web manifest of their own, `/bff/pwa/chat.webmanifest`. It sets the id, `start_url` and `scope` to `/chat/app`, the name to *{App} Chat* and the short name to *Chat*; the icon from `/bff/pwa/chat-icon` is a speech bubble on the colour of the app bar. This is why Chrome and Edge can install the chat as a second app beside the app itself. Use the install icon in the address bar on `/chat/app`, or *Install the chat as an app* above the list once the browser offers it. The installed chat has its own window, taskbar icon and start menu entry and opens straight into the chat.

Installing requires the [installable app](../ui/phones-and-pwa.md#installable-app) (`CoworkeePwa` in `App.razor`, template option `pwa`). Without it, `/chat/app` works in the browser but cannot be installed. If you turn the page off (`Pages.Disable("chat-app")`), the window buttons of the chat page and the mini chats disappear too.

## Finding people

*Chat with…*, *New group*, *Add people* and `@name` in the command palette all search on the server, one page at a time. People with a direct chat come first (newest first), then the others by name. The search covers first name, last name and email and runs while you type, after a pause of 300 ms. The picker never loads the whole tenant, so it stays fast with tens of thousands of people. *Show more* loads the next page, and long lists are virtualized.

In a chat, `@` suggests its **members** except the writer, searched by name (`GET /api/v1/chat/chats/{id}/members`), because only they can read the message and are notified of the mention.

Without a chat (`ChatMentionSource` without one), `@` searches the same people as the pickers, eight at a time and best matches first (`GET /api/v1/chat/people`):

1. first and last names that start with the first word,
2. names that contain it,
3. matches by email only.

This way, a recent chat partner whose email merely contains the word (the company domain, say) never pushes the person you mean out of the list. Every word must match, so `@anna sm` narrows down by first and last name.

The editor waits for a pause of 150 ms between keys, and the results of a newer search replace those of older ones still running. With TipTap a space ends the mention, so search by either first or last name there; Quill also accepts spaces.

Who can be found:

- By default, everyone active in the tenant.
- With the setting *Chat only with people of my groups* (`Chat.PeopleOfMyGroupsOnly`, global or per tenant, off by default), only people who share a group with the user. These are the members of the user's groups and, while `Groups.MembershipIncludesSubgroups` is on, of the groups above and below them. The default group does not count, because every new user joins it. Holders of `Identity.Groups.ScopeAll` still find everyone. Existing chats stay.

## Writing

- The composer is the library's `RichTextEditor` with a short toolbar: bold, italic, strike, code, quote, lists, link. It uses TipTap or Quill, depending on the admin's choice in the setting *Rich text editor* (see [Mailing](mailing.md#editing-a-template)). TipTap also understands markdown shortcuts while typing (`**bold**`, `*italic*`, `- ` list, `> ` quote, `` ` `` code).
- **Enter** sends the message, **Shift+Enter** starts a new line. While a mention list is open, Enter picks the entry.
- **`@`** suggests the members of the chat. A mention is a link to the person's page (`/people/{id}`, library page key `person`) and always shows the person's current name.
- **`#`** suggests records from the [global search](../web/global-search.md), from every provider the writer may use except chats. The mention links to the record's page. Readers see it only if their own search finds the record; otherwise it appears as *#restricted* with a lock, without label or link. A message that mentions a record the writer cannot see is refused.
- **Files** are added with the clip button, by dragging them onto the composer or by pasting a picture. Uploads show their progress and can be opened in the file viewer once they are complete. Pictures appear inline as a small WebP made by the server (`/thumbnail`, at most 480 px, turned upright), other files as a chip. A click opens the file in `MudExFileDisplay` (see [Showing files](files.md#showing-files)). Only members of the chat can load the files (`GET /api/v1/chat/attachments/{id}`). They are served as in the files module (no sniffing, sandboxed inline). Files that were uploaded but never sent are deleted after `Coworkee:Chat:UnsentAttachmentLifetime` (default `1.00:00:00`; a job checks every hour).
- **Reply**, **react** (👍 ❤️ 😂 🎉 😮 😢; click a reaction to add or take back your own), **edit** and **delete** are in the menu of each message. Only the sender can edit or delete. An edited message shows *edited*. A deleted one shows *This message was deleted.* and loses its files and reactions.
- The check marks under your own messages show who has read them (names in the tooltip).
- The magnifier searches in a chat and finds the messages that contain every word.

The server sanitizes every message. Only formatting, lists, quotes, code and links (`http`, `https`, `mailto`, opened in a new tab) remain; scripts, styles, pictures and event attributes are removed. Mentions are stored in one canonical form and rendered for each reader.

## Group chats

There are two kinds of group chats: free ones with a name and the people you choose, and the chats of the groups a user belongs to. A direct chat exists once per pair, and its two people never change.

### Free group chats

*New group* (with `Chat.Groups.Create`) asks for a name and the people. You can add those you can find, at most 100 in a chat. The creator is the first **admin**. Admins rename the chat, add and remove people and make others admins (*Members* in the group menu, or `PUT …/members/{userId}/owner`). A chat always has at least one admin. Everyone can leave; when the last admin leaves, the member who has been in the chat longest becomes admin. Check marks show the members who has read a message.

### Chats of groups

*Chat of a group* lists the user's groups and opens the chat of one. These chats are not created in advance: the chat of a group exists from the moment its first member opens it. From then on, everyone in the group sees it in their list (live).

- **Members** are the members of the group, read at every request. Whoever joins the group is in the chat, and whoever leaves it is out at once; this also applies to imports, moves and user changes. The list of chats and the unread badge reload when group memberships change (the realtime topic `tenant:permissions`).
- **Sub-groups** follow the setting `Groups.MembershipIncludesSubgroups`, as data access does. While it is on, members of a group are also in the chats of all its sub-groups. While it is off, only direct members are in a group's chat. The default group has no chat.
- The **name** is that of the group and changes with it. You cannot rename the chat or add and remove people (`chat.follows_group`); to leave it, a user leaves the group.
- Thousands of members are fine. For the chat of a group, `ChatConversationDto.Members` is empty and `MemberCount` has their number; *Members* loads them from the server page by page. Read marks are kept per reader but not shown to others, so reading sends nothing to the other members. For a member who never opened the chat, all its messages are unread.
- `Identity.Groups.ScopeAll` applies to data, not to chats: administrators only see the chats of groups they are members of.

## Hiding and leaving chats

The menu of the open chat (⋮) depends on the kind of chat:

- **Hide chat** (direct chats and chats of groups) removes the chat from the user's own list and marks it as read; the others keep it.
    - A direct chat comes back with the next message, since every message there is meant for the user.
    - The chat of a group comes back when someone mentions the user. The user may not leave the group, and a busy group would otherwise bring the chat back with every message. Until then, its messages do not count as unread, show no snackbar and are not sent to the user live.
    - Both also come back when the user opens them again (*Chat with…*, *Chat of a group*) or writes in them. A link (`/chat?c={id}`, a notification) still opens a hidden chat, but does not put it back on the list.
- **Leave group** (free group chats) removes the user from the chat, who then no longer sees its messages. A free group chat cannot be hidden, because there would be no picker to find it again.

Hiding and leaving take effect in the user's other tabs at once: the chat disappears from the list, and the open chat and its mini chat close (`chat.hidden`, see [Live events](#live-events)).

## Mini chats

![Mini chat dock](../assets/screenshots/chat-dock-light.webp){ .shot }

Chats can also be opened as mini chats, up to three at once. They sit in a dock at the bottom right, to the left of the assistant button:

- a click on the header minimizes a window to its bar (with the number of new messages), *Open in the chat* moves it to the chat page, and the cross closes it;
- *Open in own window* moves it into a browser window of its own (see [Panels, windows and the chat app](#panels-windows-and-the-chat-app));
- the browser remembers the open windows per user, so they come back after a reload;
- on a phone an open mini chat fills the screen.

You can open one in several ways:

- *Open as mini chat* on the chat page
- the command palette (**Chat with…** picks a person; `@name` lists matching people directly)
- a click on the avatar of another person (*Chat* or *Profile*)
- the *Chat* button on the person page
- the snackbar of a new message or the notification of a mention

If there is no dock on the screen (in a layout of your own), these open the chat page instead.

With `ChatDock` (scoped) you open chats from your own components, as a mini chat or in a window of their own:

```csharp
@inject ChatDock Dock
<MudButton OnClick="() => Dock.OpenWithAsync(customer.ContactUserId)">Chat</MudButton>
<MudButton OnClick="() => Dock.PopOutAsync(chatId)">Open in own window</MudButton> @* false: the browser blocked the window *@
```

## Mentions and notifications

Only **members** of the chat are notified of a mention (type `chat.mention`, link `/chat?c={id}`, which opens the mini chat). If you mention someone outside the chat, the mention links to that person but sends nothing, because they could not read the message anyway. New messages without a mention show a snackbar in the app and create no persistent notification. The snackbar is left out if the chat is on screen in one of the user's windows (see [Panels, windows and the chat app](#panels-windows-and-the-chat-app)).

## The assistant in a chat

![The assistant answers in a chat of people](../assets/screenshots/chat-ai-mention-light.webp){ .shot }

If the [assistant](ai.md) is active, `@AI` brings it into any chat. The mention list shows *AI* first (with a sparkle in the Quill editor) to everyone who may use the assistant (`Ai.Chat`), and to nobody else. For these users, `@AI` also counts when it is typed and sent without picking it from the list, as long as it is a word of its own and not part of code, links or addresses. For everyone else it stays text.

The assistant answers **in the chat**, as a reply to the question. The sender is *Assistant*, with an *AI* chip and its own avatar, and all members get the answer live in every open tab. While it works, they see *Thinking…* and then the answer as it is written. If it cannot answer (no connection, the model fails, the asker left the chat), a message with a warning sign says why.

The assistant reads the question with its files (see [Files for the AI](ai.md#files-for-the-ai)) and the last 30 messages before it, at most about 20,000 characters. Of files in earlier messages it only sees the names. The answer is Markdown, rendered to the safe HTML of the chat: no raw HTML, no mentions, links checked as in any message.

An answer counts as a new message like any other, but nobody can edit it. It can be deleted by the person who asked, by the admins of a free group chat and, in the chat of a group, by the owners of that group; the chat has no moderation permission of its own. Everyone else does not see *Delete* on it, and the server refuses them (`403`, `chat.not_your_answer`). Admins can only delete the assistant's answers this way, never the messages of others.

!!! warning "The assistant answers with the permissions of the person who mentioned it"
    The answer runs as the user who wrote `@AI`, with that user's permissions, groups and data filters, and every member of the chat reads it. Someone with more permissions can therefore show data in a group chat that others there could not open themselves. The assistant is told to share only what the question needs, but the responsibility lies with the person who mentions it. In chats with people who have fewer permissions, only ask for what everyone may see. In a chat the assistant only **reads** (queries and searches). It has no tools that change data there, because nobody could confirm the change; for changes it points to an AI chat of one's own. Its tool calls are audited as the mentioning user (channel `chat`).

A new message with the mention triggers an answer, and so does an edit that adds `@AI` to a message the assistant has not answered yet. There is **one answer per message**. Editing a question asks nothing again if it has been answered, is being answered or had its answer deleted. The text `@AI` without the mention item never triggers the assistant.

`@AI` counts against the [rate limit](../security/rate-limiting.md) of the assistant (policy `ai`, 30 a minute per user by default), together with the questions in the assistant window. Over the limit, the model is not asked, and the answer is the warning *Too many questions to the assistant in a short time. Please wait a moment and ask again.* You change the limit on the *Rate limits* page, like any rule of the policy.

If the model does not read pictures, the question is sent again without them. The answer then ends with *The picture could not be read: the AI model does not understand pictures.* (see [Files for the AI](ai.md#files-for-the-ai)).

The answer runs in the API process after the message has been saved. It holds the distributed lock (`IDistributedLock`), so a message gets one answer even with several API instances. A restart in the middle loses the answer. At the next start, the API therefore looks for mentions of the last 7 days that have no answer and that no other instance is answering right now, and answers them with *Answer aborted, please ask again.* Open chats reload once their connection is back, so no chat keeps showing *Thinking…*. Warnings of the assistant appear in the reader's language.

### AI chats

![An AI chat as a panel beside a chat of people](../assets/screenshots/chat-ai-panel-dark.webp){ .shot }

The conversations of the [assistant window](ai.md#the-assistant-window) also appear in the chat list, sorted in by date and marked with the *AI* chip. They are the same conversations (`AiChatSession`) and not copies: a question asked in the window shows up here and the other way round.

*New AI chat* above the list opens a draft. It is a panel of the dock like any chat (its title has a sparkle), with the assistant's tools, confirmations for changes and [files](ai.md#files-for-the-ai). Only the first message creates the conversation and puts it on the list. It keeps the id of the draft, so the panel stays where it is. If you close the draft before that, nothing is left of it; if it is still open, *New AI chat* brings it to the front.

Once created, an AI chat behaves like the others:

- It has `?ai={id}` in the address and is part of the saved arrangement.
- It opens in a window of its own (`/chat/app?ai={id}&solo=1`, one window per AI chat) and then leaves the dock.
- Its menu renames and deletes it. When it is deleted, its window closes. A rename or delete in another tab or window reaches the panel at once.
- On phones it opens full screen with a back arrow.

Without the assistant (switched off, or no `Ai.Chat`), neither the button nor AI chats appear. The floating button of the assistant is not shown on the chat page, where it would cover the send button; `Ctrl+I` still opens the assistant window.

## Calls

Every chat can hold an audio or video call with screen sharing. Calls run over the open-source media server [LiveKit](https://github.com/livekit/livekit), which the app hosts itself (see [Hosting LiveKit](#hosting-livekit)). A chat has one call at a time, open to its members. The head of the chat (panel, window, pop-out window, installed app) shows *Start a call* and *Start a video call*. While a call runs, a green *Join* with the number of people in it takes their place, and the chat list marks the chat with a phone. Mini chats show the same as an icon.

![A video call in the chat page: the stage beside the chat, the phone in the chat list](../assets/screenshots/chat-call-light.webp){ .shot }

![An incoming video call rings on any page: Decline, Accept, Accept with video](../assets/screenshots/chat-call-ring-dark.webp){ .shot }

![A group call running: phone in the list, Join in the head of the chat](../assets/screenshots/chat-call-join-light.webp){ .shot }

- **Ringing.** A call in a direct chat or a free group chat rings for the other members in every open tab. They see a card with the caller, *Decline*, *Accept* and *Accept with video* and hear a soft tone; browsers only allow the tone once the page has been clicked. The call rings for `RingTimeout` (45 seconds). It stops in every tab once the user has answered or declined in one of them, and for everyone when the call ends. It does not ring for people whose [status](user-status.md#do-not-disturb) is set to do not disturb (*Busy*). The chats of groups do not ring, because they can have thousands of members; they only show that a call is running.
- **The call.** The call appears on a dark stage at the bottom of the window. Each person has a tile with the camera picture or the initials. The tile also shows who is speaking (a ring), a muted microphone and a weak connection. Shared screens come first and are larger. The controls are microphone, camera, *Share screen*, *Devices* (microphone, camera and speaker, where the browser lets you choose), full screen, *Smaller*/*Larger* and *Leave call*; they become active once the connection is up. Minimized, the stage shrinks to a bar with the time and the people. It stays while the user moves between pages. There is one call per window: starting another one leaves the first. A call in a direct chat ends when one of the two hangs up after it was answered, as on the phone. Any other call ends when the last person leaves.
- **Messages.** When a call ends, the chat shows *Call ended (3:05)*. A call that nobody answered ends as *Missed call*, after `RingTimeout`, or in a direct chat as soon as the other person declines or is busy. The people it rang for are notified (*Missed call from Ada*), except those who declined. Both lines appear in the reader's language and cannot be edited or deleted.
- **How a missed call ends.** The server ends the call, even if the caller has closed the window. Starting a call schedules a [background job](background-jobs.md) at the ring timeout. The job takes the lock of the chat and ends the call if it is still ringing, so it ends only once with several API instances. The sweep ends calls whose job was lost.
- **What the caller sees.** If nobody answers, the caller's window shows *Ada is not answering* (in a group: *Nobody answered*). As soon as Ada declines, it shows *Ada declined*, and *Ada is busy* if their status is set to do not disturb. With it come a short falling tone, *Write a message* (opens the chat) and *Call again*.
- **Another window.** If you join the same call in a second window, the call moves there, because LiveKit keeps only one connection per person. The first window then says *The call continues in another window.* While you are in the call, every other window (also one that was reloaded) shows *Move here* instead of *Join*.

![A group call of three in the chat app window, enlarged](../assets/screenshots/chat-call-app-dark.webp){ .shot }

![A group call of three on the chat page](../assets/screenshots/chat-call-group-light.webp){ .shot }

![A mini chat with the running call and its join button](../assets/screenshots/chat-call-mini-dark.webp){ .shot }

![A group call nobody answered: the caller is told, with Write a message and Call again](../assets/screenshots/chat-call-outcome-light.webp){ .shot }

Calls need the permission `Chat.Calls` (*Start and join calls in chats*, includes `Chat.Use`) and the setting `Chat.CallsEnabled` (*Calls in chats*, on by default, Global and Tenant). For leaving and declining, `Chat.Use` is enough. If LiveKit is not configured or the setting is off, the buttons are hidden and the server answers `403` (`chat.calls_off`). When you turn the setting off, nobody can start or join calls any more, but running calls continue until their people leave.

Whoever leaves, declines or is removed from the chat (or from the group of a group's chat) is disconnected from LiveKit's room at once, and the room closes when the call ends. The server has to do this: an access token is only valid for 5 minutes (`TokenLifetime`), but LiveKit renews it for as long as its user is connected.

### Hosting LiveKit

Audio and video go through [LiveKit](https://github.com/livekit/livekit), the open-source media server (Apache-2.0), which the app hosts itself; no paid service is involved. Browsers connect to it with a short-lived access token that the API issues to members. The token is signed with the API secret and contains the room `chat-{conversationId:N}`, the user id as identity, the display name, and the permission to publish and subscribe. The API key and secret never leave the server.

With Aspire, `UseChatCalls()` does everything (the template's option `calls`, on by default with `chat`):

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.UseChatCalls();
});
```

| Where | LiveKit server | Key and secret |
|---|---|---|
| `coworkee run` | container `livekit` (`livekit/livekit-server --dev`), signalling behind Aspire's proxy, media on the fixed ports **7881/tcp and 7882/udp** (must be free: one app with calls per machine at a time) | `devkey` / `secret` of `--dev`, local only |
| `coworkee deploy azure` | Azure Container Instance `livekit` in the app's resource group: public IP with the DNS name `livekit-<hash>.<region>.azurecontainer.io`, LiveKit with **7882/udp** and **7881/tcp** for the media and TURN on **3478/udp** and over TLS on **443**, [Caddy](https://caddyserver.com/) on 80/443 with a Let's Encrypt certificate (ZeroSSL as fallback) for `wss://` and TURN | parameters `<app>-livekit-key` and `<app>-livekit-secret`, generated by the deploy and kept with its other secrets; the API gets them as Container App secrets, the container as secure values |
| `coworkee deploy compose` | container `livekit` with the public IP of the host (found over STUN): signalling on `127.0.0.1:8105` for your TLS proxy, **7881/tcp** and **7882/udp** published on the host | generated into `.env` (`<APP>_LIVEKIT_KEY`, `<APP>_LIVEKIT_SECRET`); `<APP>_LIVEKIT_URL` is the public `wss://` address your proxy serves |
| Kubernetes | none (it would need UDP host ports per node): use a server of your own through the parameters below | |

Every service with Coworkee.Chat gets `Coworkee:Chat:Calls:Url`, `ApiKey` and `ApiSecret`. In a deployment, the web host's Content-Security-Policy allows the browser to connect to that address over `wss://`, and to the same host over `https://`, which livekit-client uses for its check after a failed connection.

**Why a container instance on Azure.** Azure Container Apps have no UDP. They accept outside traffic on TCP ports other than 80/443 only with a virtual network, which cannot be added to an existing environment. The container instance has a public IP with UDP, so calls get the full quality of WebRTC over UDP and fall back to TCP 7881 in networks that block UDP.

**Restrictive networks.** Some networks let nothing out except 443 (or the TURN port 3478). There the media goes over LiveKit's built-in TURN server. livekit-client receives the TURN addresses with the room and uses them on its own when the direct ways fail. Port 443 serves both TURN and signalling: Caddy ends TLS and looks at the first byte, which is 0 or 1 for TURN and a capital letter for HTTP. It passes TURN on to LiveKit with the PROXY protocol, so LiveKit sees the client's address. The TURN server relays to the SFU over the instance's internal IP, which LiveKit announces too. That is the only private address TURN may reach; the Azure host address `168.63.129.16` is refused as a peer. None of this needs an extra container or costs extra.

**Public IP.** LiveKit announces the IP its DNS name resolves to and looks it up at every start. STUN would return the instance's outgoing IP, which is not the one it takes calls on.

**Cost and certificate.** You pay for a container instance with 1.5 vCPU and 1.5 GB, which runs all the time. The certificate is issued at the first start; it takes a minute until `wss://` answers. Caddy renews it and keeps it on an Azure Files share (`caddy` in a storage account `livekit<hash>` of the same resource group, a few cents a month), so it is still there after a restart. The share is mounted with the account key. A policy that forbids shared key access on storage accounts therefore blocks the deployment.

#### Another LiveKit server

Any LiveKit server works, including one on a machine of your own. Give the app host its address, key and secret as parameters; the app then does not start its own LiveKit:

```bash
dotnet user-secrets set "Parameters:myapp-chat-calls-url" "wss://livekit.example.com" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:myapp-chat-calls-key" "APIxxxxxxxx" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:myapp-chat-calls-secret" "<at least 32 characters>" --project src/MyApp.AppHost
```

Without Aspire, set the options and allow the address in the web host's Content-Security-Policy:

```json
{
  "Coworkee": {
    "Chat": {
      "Calls": {
        "Url": "wss://livekit.example.com",
        "ApiKey": "APIxxxxxxxx",
        "ApiSecret": "<at least 32 characters>",
        "TokenLifetime": "00:05:00",
        "JoinGrace": "00:00:45"
      }
    },
    "Bff": { "SecurityHeaders": { "Sources": { "connect-src": [ "wss://livekit.example.com" ] } } }
  }
}
```

The following sets up a LiveKit server on a VM with Docker Compose. Caddy gets the certificates, and LiveKit's built-in TURN over TLS (port 5349) helps in networks that block UDP and other ports. Point two DNS names at the VM (`livekit.example.com`, `turn.example.com`) and open 80/tcp, 443/tcp, 5349/tcp, 7881/tcp, 7882/udp and 3478/udp:

```yaml
# docker-compose.yml
services:
  caddy:
    image: caddy:2
    network_mode: host
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy-data:/data
  livekit:
    image: livekit/livekit-server:v1.13
    command: --config /etc/livekit.yaml
    network_mode: host
    volumes:
      - ./livekit.yaml:/etc/livekit.yaml:ro
      - caddy-data:/certs:ro
volumes:
  caddy-data:
```

```text
# Caddyfile: wss://livekit.example.com to LiveKit; the second name only to get the certificate of the TURN server
livekit.example.com {
    reverse_proxy 127.0.0.1:7880
}
turn.example.com {
    respond 404
}
```

```yaml
# livekit.yaml
port: 7880
bind_addresses: ["127.0.0.1"]
rtc:
  tcp_port: 7881
  udp_port: 7882
  use_external_ip: true
turn:
  enabled: true
  domain: turn.example.com
  tls_port: 5349
  udp_port: 3478
  cert_file: /certs/caddy/certificates/acme-v02.api.letsencrypt.org-directory/turn.example.com/turn.example.com.crt
  key_file: /certs/caddy/certificates/acme-v02.api.letsencrypt.org-directory/turn.example.com/turn.example.com.key
keys:
  APIxxxxxxxx: <at least 32 characters>
```

Start Caddy first (`docker compose up -d caddy`) so that the certificate exists, then LiveKit. LiveKit only reads the TURN certificate at its start, so restart it after Caddy has renewed it (every 60 days), for example with a monthly `docker compose restart livekit`. If you do not need TURN, drop the `turn` blocks; calls then work wherever UDP 7882 or TCP 7881 is open. LiveKit's [self-hosting guide](https://docs.livekit.io/home/self-hosting/deployment/) describes more setups.

### How the state is kept

The API keeps a record of each call (`cw.ChatCalls`, `cw.ChatCallParticipants`): who started it, who is in it, who declined, and when it started, was answered and ended. A unique index (one running call per chat) and a distributed lock prevent two simultaneous starts from opening two calls.

The browsers report what they do (join, leave, decline). In addition, a job (`coworkee-chat-call-sweep`, every minute) compares every running call with the people LiveKit has in its room:

- Whoever left without reporting it (a closed tab, a lost connection) is marked as gone after `JoinGrace`.
- Whoever is no longer a member is removed from the call.
- Anyone in the room who is not in the call according to the API (left, declined, removed, a token from elsewhere) is disconnected and never let back in. A reloaded page joins again through the join request.
- A call with nobody left ends with its message.

The job reads up to 8 rooms at a time, each under the lock of its chat, with 5 seconds per request. If LiveKit cannot be reached, it logs a warning and leaves the call as it is.

LiveKit's webhooks are not used. They need an address of the API that LiveKit can reach and a webhook entry in the LiveKit server's configuration for each environment. Local runs and short-lived deployments per branch have neither, while the sweep works the same everywhere.

Every change of a call is sent to all members of the chat as `chat.call` (`ChatCallDto`), so lists, chat heads and ringing cards update at once in every tab.

### Own layouts

`CoworkeeLayout` contains the ringing card and the stage. If you have a layout of your own, add them once:

```razor
<ChatCallHost />
```

`ChatCallButton` (`Chat`, `Compact`) is the button in the head of the chat. `ChatCalls` (scoped) holds the call of the window: `Active`, `Media`, `Ringing`, `Outcome` (why the user's own call ended unanswered, shown by `ChatCallHost`), `Changed`, `JoinAsync`, `LeaveAsync`, `DeclineAsync`, `DismissOutcome`. The LiveKit client (`livekit-client` 2.x, Apache-2.0) ships with `Coworkee.Client.Blazor` under `_content/Coworkee.Client.Blazor/lib/livekit-client/`. It is loaded only when a call starts and does not come from a CDN.

## Settings and hooks

| Setting | |
|---|---|
| `Chat.MaxAttachmentMb` | largest file in MB, default 25 (Global, visible to the client, which checks before uploading) |
| `Chat.CallsEnabled` | *Calls in chats*, default on (Global and Tenant); calls also need LiveKit configured (see [Calls](#calls)) |
| `Chat.PeopleOfMyGroupsOnly` | *Chat only with people of my groups*: who can be found and added (see [Finding people](#finding-people)), default off (Global and Tenant) |
| `Coworkee:Chat:Calls:RingTimeout` | configuration: how long a call rings before it ends as missed, default `00:00:45` |
| `Coworkee:Chat:UnsentAttachmentLifetime` | configuration: how long an uploaded file waits for its message, default `1.00:00:00` |

| Limit | |
|---|---|
| Text of a message | 4,000 characters (plain text), 16,000 as HTML |
| Files per message | 10 |
| Name of a group or file | 200 characters |
| People in a free group chat | 100 |
| Messages per page | 50 |
| People, groups and members per page | 50 (at most 200 with `take`) |

Every file first goes through the [virus scan](storage.md#virus-scan) (`IVirusScanner`); if it finds something, the file is refused with the name of the finding. Add other checks as `IChatAttachmentScanner`. If any scanner says no, the upload is rejected:

```csharp
services.AddScoped<IChatAttachmentScanner, NoExecutablesScanner>();
```

## API

| Endpoint | |
|---|---|
| `GET /api/v1/chat/chats` | the user's chats, newest first, with members (not for chats of groups), member count, last message and unread count |
| `POST /api/v1/chat/chats` | create a free group chat `{ "name", "memberIds" }` (`Chat.Groups.Create`) |
| `POST /api/v1/chat/chats/direct/{userId}` | open the direct chat with a person (created on first use) |
| `GET /api/v1/chat/groups?search=&skip=&take=` | the user's groups whose chat they may open, by name, with the chat's id once it exists |
| `POST /api/v1/chat/chats/group/{groupId}` | open the chat of one of the user's groups (created on first use) |
| `GET /api/v1/chat/chats/{id}` | one chat |
| `GET /api/v1/chat/chats/{id}/members?search=&skip=&take=` | the people in a chat by name, a page at a time |
| `PUT /api/v1/chat/chats/{id}/name` | rename a free group chat (admins) |
| `POST /api/v1/chat/chats/{id}/members` · `DELETE …/members/{userId}` | add people (admins) · remove people (admins) or leave |
| `PUT /api/v1/chat/chats/{id}/members/{userId}/owner` | make an admin or take it back `{ "isOwner" }` (admins) |
| `GET /api/v1/chat/chats/{id}/messages?before=&search=` | 50 messages, newest last |
| `POST /api/v1/chat/chats/{id}/messages` | send `{ "html", "replyToId", "attachmentIds" }` |
| `POST /api/v1/chat/chats/{id}/attachments?name=` | upload a file (body = file, `Content-Type` = its type), then send its id |
| `POST /api/v1/chat/chats/{id}/read` · `…/typing` | mark read · tell the others you are writing |
| `POST /api/v1/chat/chats/{id}/hide` | take a direct chat or the chat of a group off the own list (see [Hiding and leaving chats](#hiding-and-leaving-chats)); a free group chat answers `400` (`chat.leave_instead`) |
| `GET` · `PUT` · `DELETE /api/v1/chat/messages/{id}` | read (rendered for the reader) · edit · delete |
| `POST /api/v1/chat/messages/{id}/reactions` | add or take back `{ "emoji" }` |
| `GET /api/v1/chat/attachments/{id}?download=` | a file, members only |
| `GET /api/v1/chat/attachments/{id}/thumbnail` | the small WebP of a picture (`hasThumbnail` of the attachment), members only |
| `GET /api/v1/chat/calls/status` | `{ "available" }`: LiveKit configured, the setting on and the user has `Chat.Calls` |
| `POST /api/v1/chat/chats/{id}/call` | start or join the call of the chat `{ "video" }` (`Chat.Calls`): `{ "url", "token", "room", "call" }`; `404` for non-members, `409` (`chat.call_busy`) while another start holds the chat |
| `POST /api/v1/chat/chats/{id}/call/leave` · `…/call/decline` | leave the call · decline its ring (`Chat.Use`) |
| `GET /api/v1/chat/unread-count` | unread messages of all chats |
| `GET /api/v1/chat/contacts?search=&skip=&take=` | people to chat with, a page (default 50): those with a direct chat first, then by name |
| `GET /api/v1/chat/people?search=&take=` | people to mention among the same people, best matches first (default 8, at most 50); without `search` like `contacts` |
| `GET`/`POST /api/v1/chat/conversations/{userId}`, `POST …/{userId}/read` | the plain text direct chat API by person (AirWorks chat app, assistant) |

`ChatMessageDto.Html` is safe HTML for display. `Text` is plain text (record mentions only as `#`) for previews, notifications and the search. The assistant can list chats and read and send messages ([AI tools](ai.md)). `ChatConversationDto.OwnsGroup` says whether the reader owns the group of a group's chat and so may delete the assistant's answers there. It is only set in what readers load themselves; the `chat.conversation` event that goes to all members always has `false`.

## Live events

| Type on `user:{id}` | Payload |
|---|---|
| `chat.message` | `ChatMessageDto`: new, edited, deleted or with a changed reaction. Record mentions are not resolved in it (`HasEntityMentions`); load the message to see them with the reader's permissions. |
| `chat.read` | `ChatReadDto` with `ConversationId`; in the chat of a group only to the reader's own tabs |
| `chat.typing` | `ChatTypingDto` |
| `chat.conversation` | `ChatConversationDto` after name, member or admin changes, when the chat of a group is opened for the first time, and to the user alone when they reopen a chat they had hidden |
| `chat.hidden` | `ChatHiddenDto` to the user alone after they hid a chat, so that their other tabs remove it. Messages of a hidden chat are not sent to the user until it is back. |
| `chat.call` | `ChatCallDto` when a call starts, someone joins, leaves or declines, and when it ends (`EndedAt`); `ChatConversationDto.Call` is the running call, `LastCall` the last ended one, `ChatMessageDto.Call` marks the message of a call |
| `chat.ai` | `ChatAiStateDto` while the assistant answers an `@AI` question (`ReplyToId` = the question, `Text` = the answer so far, `Done`); its answer then comes as `chat.message` from `ChatAi.UserId` |

Each event is sent to the topic of each member, also in the chat of a group with thousands of members. The chat page and the badge count new messages themselves instead of asking the server for every message.

```csharp
await realtime.SubscribeAsync(RealtimeTopics.User(me), envelope =>
{
    if (envelope.Type == ChatEvents.Message) { /* envelope.Payload is a ChatMessageDto */ }
});
```

## Personal data

The personal data export has a section `chat` with `messages` (everything the user sent and what they received in direct chats), `memberships`, `reactions` and the `attachments` they uploaded (listed, without content). Erasing the user removes those messages with their files, the reactions and the memberships. Group chats the user created stay for the others.

The section `calls` lists the calls the user was in. Erasing removes the user from calls and deletes the calls of their direct chats. Calls they started elsewhere keep a placeholder as the starter.

## Upgrading

**Since the user status (ring timeout):** apps with chat add a migration for the column `cw.ChatCallParticipants.Busy` together with `cw.UserStatuses` (`coworkee migrations add UserStatus`, see [User status](user-status.md#upgrading)). `ChatCallDto` has `Busy` and `Answered`, and `ChatCallStatusDto` has `RingTimeout`, so regenerate OpenAPI snapshots and SDKs.

**Since 0.1.37 (calls):** apps with chat add a migration for `cw.ChatCalls`, `cw.ChatCallParticipants` and the column `cw.ChatMessages.CallId` (`coworkee migrations add ChatCalls`). Calls need `options.UseChatCalls()` in the app host for the app's own LiveKit server, or `Coworkee:Chat:Calls` for another one, and `Chat.Calls` for the roles that may call. Without these, nothing changes. `ChatConversationDto` and `ChatMessageDto` have new members, so regenerate OpenAPI snapshots and SDKs.

**Since 0.1.31 (hiding chats):** apps with chat add a migration for the column `cw.ChatMembers.HiddenAt` (`coworkee migrations add ChatHidden`). Existing chats are not hidden. If you implement `IChatApi` yourself, add `FindPeopleAsync` and `HideAsync`.

**Since 0.1.25 (group chats):** apps with chat add a migration for the column `cw.ChatConversations.GroupId` (`coworkee migrations add ChatGroups`).

- Creating free group chats needs `Chat.Groups.Create`. Give it to the roles that had `Chat.Use` and should still be able to create groups; the template's `DemoSeed` does.
- Only admins of a free group chat can now rename it and add people; before, every member could. Existing chats keep their creator as admin.
- `GET /api/v1/chat/contacts` returns a page (50) instead of everyone, and `IChatApi.GetContactsAsync` takes `search`, `skip` and `take`. `IChatApi` has new members, which your own implementations have to add.

**Since the thumbnails:** apps need a migration for the column `cw.ChatAttachments.ThumbnailKey`. Pictures sent before that still show the full file in the list.

**From the old direct messages:** apps need a migration (`cw.ChatConversations`, `cw.ChatMembers`, `cw.ChatReactions`, `cw.ChatAttachments`, new columns of `cw.ChatMessages`). Existing direct messages are moved into conversations at the next start (`ChatLegacyMessages`). What the recipient had read stays read.
