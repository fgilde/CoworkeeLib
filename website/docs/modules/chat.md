# Chat

`Coworkee.Chat` adds direct and group chats between the people of a tenant: formatted messages, mentions of people and records, replies, reactions, files and pictures, edits and deletes, read marks and who is writing. Everything reaches the members over the [realtime hub](realtime.md) on their `user:{id}` topic, so every open tab updates at once.

![Chat page](../assets/screenshots/chat-light.webp){ .shot }

```csharp
[DependsOn(typeof(CoworkeeChatModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

The module depends on the identity, realtime, storage and background job modules (files go to the [blob storage](storage.md), a job deletes unsent files). Mentions notify through the notifications module (see [Realtime and notifications](realtime.md#notifications)) when the app has it. The template adds it with the option `chat` (on by default).

Chatting needs the permission `Chat.Use` (*Chat with people of the tenant*); it shows the page *Chat* (`/chat`, `?c={id}` opens a chat) in the navigation. The page fills the window below its header in the library's layout (in an own layout 75% of the window); see [Panels, windows and the chat app](#panels-windows-and-the-chat-app). Creating free group chats needs `Chat.Groups.Create` (*Create group chats*, implies `Chat.Use`); the chats of the user's own groups need nothing more than `Chat.Use`. Chats are also found by the [global search](../web/global-search.md) (provider `chats`).

Nobody reads a chat he is not in: no permission (not even an administrator's) opens the messages of others.

## Panels, windows and the chat app

![Chat page with two chats side by side](../assets/screenshots/chat-panels-light.webp){ .shot }

On wide screens (from the `md` breakpoint, 960 px) the chat page is a [`MudExDockLayout`](https://www.mudex.org/) of MudBlazor.Extensions: the list and every open chat are panels.

- A chat picked in the list opens as a tab beside the chat in front; a chat already open comes to the front. Drag a tab to the side of another panel to show chats side by side, resize panels at their borders, close a chat with the cross of its tab. The list cannot be closed; it starts at 340 px and leaves the rest to the chats, narrow panels drop the member avatars and count from the head and keep its buttons.
- A chat in a tab behind another marks nothing read: its messages stay unread (the tab shows their number, *Bob (2)*) until it comes to the front.
- *Open in own window* in the head of a chat moves it into a browser window of its own and takes it out of the dock. The window shows only that chat (`/chat/app?c={id}&solo=1`); opening the same chat again brings its window to the front. *Open the chat in its own window* above the list opens the whole chat there (`/chat/app`). Hiding or leaving the chat closes its window.
- The arrangement stays: the open chats, which are side by side or tabs, the sizes and the tab in front come back after a reload, per user and browser (`localStorage`, the page and `/chat/app` each their own). A chat the user may no longer see (hidden, left, taken out of it) is left out without a word; the chat in the address (`?c=`) comes to the front. Closing the last chat forgets the arrangement.
- On phones the page shows the list or one chat with a back arrow, as before.

The windows are separate pages of the app, not moved parts of the chat page: each signs in with the same cookie, has its own realtime connection and gets every message, read mark and change live, also after the window that opened it navigated elsewhere or closed. Dialogs, menus and the mention list open in the window itself. Browsers that block pop-ups show *The window could not be opened. Allow pop-ups for this site.*

A new message shows its snackbar only where nobody sees the chat yet: the windows of a user in the same browser tell each other which chats they show (a `BroadcastChannel` per user; the panels in front, the open mini chats, a window of its own, the chat app). A window counts while it is visible; minimised or as a tab in the background it shows nothing, closed it says so. With the chat in a window of its own beside the app, the app stays quiet for it.

![The chat on its own, installed as an app](../assets/screenshots/chat-app-dark.webp){ .shot }

### The chat as an app of its own

`/chat/app` (library page key `chat-app`) is the chat without the app bar, navigation, footer, mini chats and assistant, filling the window. Its pages link a web manifest of their own (`/bff/pwa/chat.webmanifest`: id, `start_url` and `scope` `/chat/app`, name *{App} Chat*, short name *Chat*, a speech bubble on the colour of the app bar as icon from `/bff/pwa/chat-icon`), so Chrome and Edge install it as a second app beside the app itself: the install icon in the address bar on `/chat/app`, or *Install the chat as an app* above the list once the browser offers it. Installed, it has its own window, taskbar icon and start menu entry, and opens straight into the chat.

It needs the [installable app](../ui/phones-and-pwa.md#installable-app) (`CoworkeePwa` in `App.razor`, template option `pwa`); without it `/chat/app` works in the browser but cannot be installed. Turning off the page (`Pages.Disable("chat-app")`) also removes the window buttons of the chat page and the mini chats.

## Finding people

*Chat with…*, *New group*, *Add people* and `@name` in the command palette all ask the server, a page at a time: people with a direct chat first (newest first), then the others by name, searched by first name, last name and email while typing (after a 300 ms pause). The picker never loads the whole tenant, so it stays fast with tens of thousands of people; *Show more* loads the next page, and long lists are virtualized.

In a chat, `@` offers its **members** (without the writer), searched by name (`GET /api/v1/chat/chats/{id}/members`): only they read the message and hear about the mention. Without a chat (`ChatMentionSource` without one), `@` searches the same people, eight at a time, best matches first (`GET /api/v1/chat/people`): first and last names starting with the first word, then names containing it, then matches by email only, so a recent chat partner whose email merely contains the word (the company domain, say) never pushes the person meant out of the list. Every word must match, so `@anna sm` narrows down by first and last name. The editor waits for a pause of 150 ms between keys, and a newer search answers for older ones still running. With TipTap a space ends the mention, so search by first or last name; Quill also takes spaces.

Who can be found:

- by default everyone active in the tenant;
- with the setting *Chat only with people of my groups* (`Chat.PeopleOfMyGroupsOnly`, global or per tenant, off by default) only people who share a group with the user: members of his groups and, while `Groups.MembershipIncludesSubgroups` is on, of the groups above and below them. The default group (every new user joins it) counts for nobody. Holders of `Identity.Groups.ScopeAll` still find everyone. Existing chats stay.

## Writing

- The composer is the library's `RichTextEditor` (TipTap or Quill, as the admin chose in the setting *Rich text editor*, see [Mailing](mailing.md#editing-a-template)) with a short toolbar: bold, italic, strike, code, quote, lists, link. TipTap also takes markdown shortcuts while typing (`**bold**`, `*italic*`, `- ` list, `> ` quote, `` ` `` code).
- **Enter** sends, **Shift+Enter** breaks the line. While a mention list is open, Enter picks the entry.
- **`@`** suggests the members of the chat. A mention is a link to the person's page (`/people/{id}`, library page key `person`) and always shows the person's current name.
- **`#`** suggests records from the [global search](../web/global-search.md) (every provider the writer may use, except chats). The mention links to the record's page. Each reader sees it only when his own search finds the record; otherwise it shows as *#restricted* with a lock, without label or link. Sending a mention of a record the writer cannot see is refused.
- **Files**: the clip button, drag and drop onto the composer, or pasting a picture. Uploads show their progress and open in the file viewer once they are up. Pictures show inline as a small WebP the server makes (`/thumbnail`, at most 480 px, turned upright), other files as a chip; a click opens the file in `MudExFileDisplay` (see [Showing files](files.md#showing-files)). Only members of the chat load them (`GET /api/v1/chat/attachments/{id}`), served like the files module (no sniffing, sandboxed inline). Files uploaded but never sent are deleted after `Coworkee:Chat:UnsentAttachmentLifetime` (default `1.00:00:00`, a job checks every hour).
- **Reply**, **react** (👍 ❤️ 😂 🎉 😮 😢, click a reaction to add or take back your own), **edit** and **delete** are in the menu of each message. Only the sender edits or deletes; an edited message shows *edited*, a deleted one *This message was deleted.* and loses its files and reactions.
- The check marks under an own message show who read it (tooltip with the names).
- Search in a chat with the magnifier: messages containing every word.

The server sanitizes every message: only formatting, lists, quotes, code and links (`http`, `https`, `mailto`, opened in a new tab) remain; scripts, styles, pictures and event attributes go. Mentions are stored in one canonical form and rendered for each reader.

## Group chats

There are two kinds: free group chats with a name and people of one's choice, and the chats of the groups the user belongs to. A direct chat exists once per pair and keeps its two people.

### Free group chats

*New group* (with `Chat.Groups.Create`) asks for a name and the people (those the user can find, at most 100 in a chat). The creator is the first **admin**. Admins rename the chat, add and remove people and make others admins (*Members* in the group menu, or `PUT …/members/{userId}/owner`); a chat always keeps one admin. Everyone can leave; when the last admin leaves, the longest member becomes admin. Members of a free group chat see who read a message (check marks).

### Chats of groups

*Chat of a group* lists the user's groups and opens the chat of one. Nothing is created ahead: the chat of a group exists from the moment its first member opens it, then everyone in the group sees it in his list (live).

- **Members** are the group's members, read at every request: who joins the group is in the chat, who leaves it is out at once (also through imports, moves and user changes). The list of chats and the unread badge reload when group memberships change (the realtime topic `tenant:permissions`).
- **Sub-groups** follow the setting `Groups.MembershipIncludesSubgroups`, as data does: while it is on, members of a group are also in the chats of all its sub-groups (they work there too); off, only direct members are in a group's chat. The default group has no chat.
- **Name** is the group's name and follows its renames; rename, add and remove are refused (`chat.follows_group`), leaving works by leaving the group.
- Thousands of members are fine: `ChatConversationDto.Members` is empty for the chat of a group and `MemberCount` counts them; *Members* pages through them on the server. Read marks are kept per reader (a member who never opened the chat has all its messages unread) but not shown to others, so reading sends nothing to the other members.
- `Identity.Groups.ScopeAll` reaches data, not chats: an administrator sees only the chats of the groups he is a member of.

## Hiding and leaving chats

The menu of the open chat (⋮) offers what fits its kind:

- **Hide chat** (direct chats and chats of groups) takes the chat off the user's own list and marks it read; the others keep it. A direct chat comes back with the next message, since every message there is meant for him. The chat of a group comes back when someone mentions him: he may not leave the group, and a busy group would otherwise bring it back with every message. Until then its messages count as unread for nobody, show no snackbar and reach him neither live nor in the unread badge. Both come back when he opens them again (*Chat with…*, *Chat of a group*) or writes in them; a link (`/chat?c={id}`, a notification) still opens a hidden chat without putting it back on the list.
- **Leave group** (free group chats) takes the user out; he no longer sees its messages. A free group chat cannot be hidden: there is no picker to find it again.

Hiding and leaving reach the user's other tabs at once: the list drops the chat, an open one closes, and so does its mini chat (`chat.hidden`, see [Live events](#live-events)).

## Mini chats

![Mini chat dock](../assets/screenshots/chat-dock-light.webp){ .shot }

Chats also open as mini chats in a dock at the bottom right, left of the assistant button, up to three at once:

- the header minimizes a window to its bar (with the number of new messages), *Open in the chat* moves it to the chat page, the cross closes it;
- *Open in own window* moves it into a browser window of its own (see [Panels, windows and the chat app](#panels-windows-and-the-chat-app));
- the open windows are kept per user in the browser and come back after a reload;
- on a phone an open mini chat fills the screen.

Ways to open one: *Open as mini chat* on the chat page, the command palette (**Chat with…** picks a person; `@name` lists matching people directly), a click on any avatar of another person (*Chat* or *Profile*), the *Chat* button on the person page, the snackbar of a new message and a mention notification. Without the dock on screen (an own layout) these go to the chat page instead.

`ChatDock` (scoped) opens chats from your own components, as mini chat or in a window of its own:

```csharp
@inject ChatDock Dock
<MudButton OnClick="() => Dock.OpenWithAsync(customer.ContactUserId)">Chat</MudButton>
<MudButton OnClick="() => Dock.PopOutAsync(chatId)">Open in own window</MudButton> @* false: the browser blocked the window *@
```

## Mentions and notifications

A mention notifies only **members** of the chat (type `chat.mention`, link `/chat?c={id}`, which opens the mini chat). Mentioning someone outside the chat links to the person but sends nothing: the person could not read the message anyway. New messages without a mention show a snackbar in the app (no persistent notification), unless the chat is on screen in one of the user's windows (see [Panels, windows and the chat app](#panels-windows-and-the-chat-app)).

## The assistant in a chat

![The assistant answers in a chat of people](../assets/screenshots/chat-ai-mention-light.webp){ .shot }

With the [assistant](ai.md) active, `@AI` brings it into any chat: the mention list offers *AI* first (with a sparkle in the Quill editor) to everyone who may use it (`Ai.Chat`); others never see it. `@AI` typed and sent without taking it from the list counts too, where the writer may use the assistant (as a word of its own, not in code, links or addresses); for others it stays text. A message that mentions it gets an answer **in the chat**, from the sender *Assistant* with an *AI* chip and its own avatar, as a reply to the question, for every member at once and live in every open tab. While it works, every member sees *Thinking…* and then the answer as it is written; when it cannot answer (no connection, the model fails, the asker left the chat) a message with a warning sign says why instead.

It reads the last 30 messages of the chat before the question (at most about 20,000 characters, files of earlier messages only by name) and the question itself with its files (see [Files for the AI](ai.md#files-for-the-ai)); the answer goes back as Markdown rendered to the chat's safe HTML (no raw HTML, no mentions, links checked like any message). Nobody edits it; it counts as a new message like any other. The one who asked deletes it, as do the admins of a free group chat and the owners of the group of a group's chat (the chat has no moderation permission of its own); the others do not see *Delete* on it, and the server refuses them (`403`, `chat.not_your_answer`). An admin deletes only the assistant's answers this way, never the words of the others.

!!! warning "The assistant answers with the rights of the one who mentioned it"
    The answer runs as the user who wrote `@AI`, with his permissions, groups and data filters, and every member of the chat reads it. Someone with more rights can therefore show data in a group chat that others in it could not open themselves. The assistant is told to share only what the question needs, but the rule is the mentioning user's responsibility: in chats with people of fewer rights, ask for what everyone may see. In a chat it only **reads** (queries and searches; no tool that changes data, as nobody could confirm it there); for changes it points to an AI chat of one's own. Its tool calls are audited as the mentioning user (channel `chat`).

A new message with the mention triggers it, and so does an edit that adds `@AI` to a message the assistant has not answered yet: **one answer per message**, so editing an answered (or still answering) question, or one whose answer was deleted, asks nothing again. The text `@AI` without the mention item never triggers it.

`@AI` counts against the [rate limit](../security/rate-limiting.md) of the assistant (policy `ai`, 30 a minute per user by default) in the same counter as the assistant window: over it, the answer is a warning *Too many questions to the assistant in a short time. Please wait a moment and ask again.* and the model is not asked. The rule changes on the *Rate limits* page like any rule of the policy. Pictures sent to a model that does not read pictures are left out on a second try instead of failing the answer, and the answer ends with *The picture could not be read: the AI model does not understand pictures.* (see [Files for the AI](ai.md#files-for-the-ai)).

The answer runs in the API process after the message is saved, under the distributed lock (`IDistributedLock`): with several API instances one message still gets one answer. A restart in the middle loses it: at the next start the API answers every mention of the last 7 days that has no answer and that no other instance answers right now with *Answer aborted, please ask again.*, and open chats load again once their connection is back, so no chat keeps showing *Thinking…*. The warnings of the assistant show in the reader's language.

### AI chats

![An AI chat as a panel beside a chat of people](../assets/screenshots/chat-ai-panel-dark.webp){ .shot }

The conversations of the [assistant window](ai.md#the-assistant-window) also show in the chat list, mixed in by date and marked with the *AI* chip: the same conversations (`AiChatSession`), not a copy, so a question asked in the window shows here and the other way round. *New AI chat* above the list opens a draft: a panel of the dock like any chat (title with a sparkle), with the assistant's tools, confirmations for changes and [files](ai.md#files-for-the-ai), but nothing is stored and nothing joins the list until the first message creates the conversation, with the id the draft was shown with, so the panel stays where it is. A draft closed before that leaves nothing behind; *New AI chat* again brings the open draft to the front. Once created it has `?ai={id}` in the address, is kept in the arrangement and opens in a window of its own like any chat (`/chat/app?ai={id}&solo=1`, one window per AI chat; the panel leaves the dock). Its menu renames and deletes it; a deleted AI chat closes its own window; a rename or delete in another tab or in the window reaches the panel at once. On phones it opens full screen with a back arrow. Without the assistant (switched off, or no `Ai.Chat`) there is neither the button nor AI chats in the list. The floating button of the assistant stays away from the chat page, where it would cover the send button; `Ctrl+I` still opens the window.

## Calls

Every chat can hold an audio or video call with screen sharing, over the open-source media server [LiveKit](https://github.com/livekit/livekit) that the app hosts itself (see [Hosting LiveKit](#hosting-livekit)): one call per chat at a time, open to its members. The head of the chat (panel, window, pop-out window, installed app) shows *Start a call* and *Start a video call*; while a call runs, a green *Join* with the number of people in it takes its place, and the chat list marks the chat with a phone. Mini chats show the same as an icon.

![A video call in the chat page: the stage beside the chat, the phone in the chat list](../assets/screenshots/chat-call-light.webp){ .shot }

![An incoming video call rings on any page: Decline, Accept, Accept with video](../assets/screenshots/chat-call-ring-dark.webp){ .shot }

![A group call running: phone in the list, Join in the head of the chat](../assets/screenshots/chat-call-join-light.webp){ .shot }

- **Ringing.** A call in a direct chat or a free group chat rings for the other members in every open tab: a card with the caller, *Decline*, *Accept* and *Accept with video*, and a soft tone (once the page was clicked; browsers allow no sound before). It rings for `RingTimeout` (45 seconds), stops in every tab once the user answered or declined in one of them, and stops for everyone when the call ends. It does not ring for people whose [status](user-status.md#do-not-disturb) does not want to be disturbed (*Busy*). The chats of groups do not ring (they can have thousands of members): they show that a call runs.
- **The call.** A dark stage at the bottom of the window with a tile per person (the camera or the initials, a ring around whoever speaks, a muted microphone, a weak connection), shared screens first and larger. Microphone, camera, *Share screen*, *Devices* (microphone, camera and speaker, where the browser allows choosing one), full screen, *Smaller*/*Larger* and *Leave call*. Minimized, it shrinks to a bar with the time and the people; it stays while the user moves between pages. One call per window: starting another leaves the first. The controls wait until the connection stands. A call in a direct chat ends when one of the two hangs up after it was answered, like a phone call; any other call ends when the last one leaves.
- **Messages.** When the call ends the chat gets *Call ended (3:05)*; a call nobody answered ends as *Missed call* (after `RingTimeout` without an answer, in a direct chat also when the other declines or is busy) and notifies those it rang for and who did not decline (*Missed call from Ada*). The server ends it, also when the caller closed his window: starting a call schedules a [background job](background-jobs.md) at the ring timeout, which takes the lock of the chat and ends the call if it is still ringing, so several API instances end it once; the sweep ends calls whose job was lost. Both are lines in the chat in the reader's language and cannot be edited or deleted.
- **The caller hears back.** When nobody answers, the caller's window shows *Ada is not answering* (in a group: *Nobody answered*), *Ada declined* the moment she declines, or *Ada is busy* when her status does not want to be disturbed, with a short falling tone, *Write a message* (opens the chat) and *Call again*.
- **Another window.** Joining the same call in a second window moves the call there (LiveKit lets one connection per person stay); the first window says *The call continues in another window.* Every other window (and one that was reloaded) shows *Move here* instead of *Join* while the user is in the call.

![A group call of three in the chat app window, enlarged](../assets/screenshots/chat-call-app-dark.webp){ .shot }

![A group call of three on the chat page](../assets/screenshots/chat-call-group-light.webp){ .shot }

![A mini chat with the running call and its join button](../assets/screenshots/chat-call-mini-dark.webp){ .shot }

![A group call nobody answered: the caller is told, with Write a message and Call again](../assets/screenshots/chat-call-outcome-light.webp){ .shot }

Calls need the permission `Chat.Calls` (*Start and join calls in chats*, implies `Chat.Use`) and the setting `Chat.CallsEnabled` (*Calls in chats*, on by default, Global and Tenant). Leaving and declining need only `Chat.Use`. Without LiveKit configured (or with the setting off) the buttons are not shown and the server answers `403` (`chat.calls_off`). Turning the setting off starts and joins no more calls; calls that run go on until their people leave. Whoever leaves, declines or is removed from the chat (or from the group of a group's chat) is disconnected from LiveKit's room at once, and the room closes when the call ends: an access token is valid for 5 minutes (`TokenLifetime`) and LiveKit renews it while its user is connected, so only the server ends a stay.

### Hosting LiveKit

Media goes through [LiveKit](https://github.com/livekit/livekit), the open-source media server (Apache-2.0), which the app hosts itself; nothing goes through a paid service. Browsers connect to it with a short-lived access token the API issues to members (signed with the API secret, room `chat-{conversationId:N}`, identity = user id, name = display name, may publish and subscribe). The API key and secret never leave the server.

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
| Kubernetes | none (UDP host ports per node): use an own server through the parameters below | |

Every service with Coworkee.Chat gets `Coworkee:Chat:Calls:Url`, `ApiKey` and `ApiSecret`; in a deployment the web host's Content-Security-Policy allows the browser to connect to that address (`wss://` and, for livekit-client's check after a failed connection, the same host over `https://`).

Why a container instance on Azure: Azure Container Apps have no UDP, and outside traffic on other TCP ports than 80/443 only with a virtual network, which an existing environment cannot get afterwards. The container instance has a public IP with UDP, so calls get the full quality of WebRTC over UDP and fall back to TCP 7881 in networks that block UDP. Networks that let nothing out but 443 (or the TURN port 3478) get the media over LiveKit's built-in TURN server: livekit-client receives the TURN addresses with the room and uses them on its own when the direct ways fail. Port 443 serves both: Caddy ends TLS and tells TURN (its messages start with the byte 0 or 1) from HTTP (a capital letter), hands TURN to LiveKit with the PROXY protocol, so LiveKit sees the client's address, and the signalling as before. The TURN server relays to the SFU over the instance's internal IP (LiveKit announces it too and lets TURN reach exactly that one private address); the Azure host address `168.63.129.16` is refused as a peer. No extra container, no extra cost. LiveKit announces the IP its DNS name resolves to, looked up at every start: STUN would answer with the instance's outgoing IP, which is not the one it takes calls on. It costs what a container instance with 1.5 vCPU and 1.5 GB costs while it runs (it runs all the time). Its certificate is issued at its first start (it takes a minute until `wss://` answers) and renewed by Caddy, which keeps it on an Azure Files share (`caddy` in a storage account `livekit<hash>` of the same resource group, a few cents a month): a restart takes it from there. The share is mounted with the account key, so a policy that forbids shared key access on storage accounts blocks the deployment.

#### Another LiveKit server

Any LiveKit server works, also one on an own machine. Give the app host its address, key and secret as parameters; the app then starts no LiveKit of its own:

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

A LiveKit server on a VM with Docker Compose, with Caddy for the certificates and LiveKit's built-in TURN over TLS (port 5349) for networks that block UDP and other ports. Point two DNS names at the VM (`livekit.example.com`, `turn.example.com`) and open 80/tcp, 443/tcp, 5349/tcp, 7881/tcp, 7882/udp and 3478/udp:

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

Start Caddy first (`docker compose up -d caddy`) so the certificate exists, then LiveKit. LiveKit reads the TURN certificate at its start: restart it after Caddy renewed it (every 60 days, e.g. a monthly `docker compose restart livekit`). Without TURN, drop the `turn` blocks; calls then work wherever UDP 7882 or TCP 7881 is open. LiveKit's [self-hosting guide](https://docs.livekit.io/home/self-hosting/deployment/) has more setups.

### How the state is kept

The API keeps each call (`cw.ChatCalls`, `cw.ChatCallParticipants`): who started it, who is in it, who declined, when it started, was answered and ended. A unique index (one running call per chat) and a distributed lock keep two starts from opening two calls. The browsers report what they do (join, leave, decline), and a job (`coworkee-chat-call-sweep`, every minute) compares every running call with the people LiveKit has in its room: whoever left without saying so (a closed tab, a lost connection) is marked as gone after `JoinGrace`, whoever is no member any more leaves, anyone in the room who is not in the call by the API's account (left, declined, removed, a token from elsewhere) is disconnected and never taken back in (a reloaded page joins again through the join request), and a call with nobody left ends with its message. Up to 8 rooms are read at a time, each under the lock of its chat, 5 seconds per request. LiveKit's webhooks are not used: they need an address of the API that LiveKit reaches and a webhook entry in the LiveKit server's configuration per environment, which a local run and short-lived deployments per branch do not have; the sweep works the same everywhere. If LiveKit cannot be reached the sweep logs a warning and leaves the call as it is.

Every change of a call goes to all members of the chat as `chat.call` (`ChatCallDto`), so lists, heads and rings follow at once in every tab.

### Own layouts

`CoworkeeLayout` renders the ring and the stage. An own layout adds them once:

```razor
<ChatCallHost />
```

`ChatCallButton` (`Chat`, `Compact`) is the button of the chat head; `ChatCalls` (scoped) holds the call of the window (`Active`, `Media`, `Ringing`, `Outcome` (why the own call ended unanswered, shown by `ChatCallHost`), `Changed`, `JoinAsync`, `LeaveAsync`, `DeclineAsync`, `DismissOutcome`). The LiveKit client (`livekit-client` 2.x, Apache-2.0) ships with `Coworkee.Client.Blazor` under `_content/Coworkee.Client.Blazor/lib/livekit-client/` and is loaded only when a call starts; no CDN.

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

Every file goes through the [virus scan](storage.md#virus-scan) (`IVirusScanner`) first; a finding refuses it with its name. Other checks plug in as `IChatAttachmentScanner`; any scanner that says no rejects the upload:

```csharp
services.AddScoped<IChatAttachmentScanner, NoExecutablesScanner>();
```

## API

| Endpoint | |
|---|---|
| `GET /api/v1/chat/chats` | the user's chats, newest first, with members (not for chats of groups), member count, last message and unread count |
| `POST /api/v1/chat/chats` | create a free group chat `{ "name", "memberIds" }` (`Chat.Groups.Create`) |
| `POST /api/v1/chat/chats/direct/{userId}` | open the direct chat with a person (created on first use) |
| `GET /api/v1/chat/groups?search=&skip=&take=` | the user's groups whose chat he may open, by name, with the chat's id once it exists |
| `POST /api/v1/chat/chats/group/{groupId}` | open the chat of one of the user's groups (created on first use) |
| `GET /api/v1/chat/chats/{id}` | one chat |
| `GET /api/v1/chat/chats/{id}/members?search=&skip=&take=` | the people in a chat by name, a page at a time |
| `PUT /api/v1/chat/chats/{id}/name` | rename a free group chat (admins) |
| `POST /api/v1/chat/chats/{id}/members` · `DELETE …/members/{userId}` | add people (admins) · remove (admins) or leave |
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

`ChatMessageDto.Html` is safe HTML to show; `Text` is plain text (record mentions only as `#`), used for previews, notifications and the search. The assistant can list chats, read and send messages ([AI tools](ai.md)). `ChatConversationDto.OwnsGroup` says whether the reader owns the group of a group's chat (and so may delete the assistant's answers there); it is set only in what he loads himself, `chat.conversation` to all members carries `false`.

## Live events

| Type on `user:{id}` | Payload |
|---|---|
| `chat.message` | `ChatMessageDto`: new, edited, deleted or reacted. Records are not resolved in it (`HasEntityMentions`): load the message to see them with the reader's rights. |
| `chat.read` | `ChatReadDto` with `ConversationId`; in the chat of a group only to the reader's own tabs |
| `chat.typing` | `ChatTypingDto` |
| `chat.conversation` | `ChatConversationDto` after name, member or admin changes, when the chat of a group is opened for the first time, and to the user alone when he opens a chat he had hidden |
| `chat.hidden` | `ChatHiddenDto` to the user alone when he hid a chat: his other tabs drop it. Messages of a hidden chat are not sent to him until it is back. |
| `chat.call` | `ChatCallDto` when a call starts, someone joins, leaves or declines, and when it ends (`EndedAt`); `ChatConversationDto.Call` is the running call, `LastCall` the last ended one, `ChatMessageDto.Call` marks the message of a call |
| `chat.ai` | `ChatAiStateDto` while the assistant answers an `@AI` question (`ReplyToId` = the question, `Text` = the answer so far, `Done`); its answer then comes as `chat.message` from `ChatAi.UserId` |

Each event goes to the topic of each member, also in the chat of a group with thousands of members. The chat page and the badge count new messages in place instead of asking the server for every message.

```csharp
await realtime.SubscribeAsync(RealtimeTopics.User(me), envelope =>
{
    if (envelope.Type == ChatEvents.Message) { /* envelope.Payload is a ChatMessageDto */ }
});
```

## Personal data

The personal data export has a section `chat`: `messages` (what the user sent anywhere and what he received in direct chats), `memberships`, `reactions` and the `attachments` he uploaded (listed, without content). Erasing the user removes those messages with their files, his reactions and memberships; group chats he created stay for the others. The section `calls` lists the calls he was in; erasing removes his part in calls and the calls of his direct chats, and calls he started elsewhere keep a placeholder as starter.

## Upgrading

Since the user status (ring timeout): apps with chat add a migration for the column `cw.ChatCallParticipants.Busy` together with `cw.UserStatuses` (`coworkee migrations add UserStatus`, see [User status](user-status.md#upgrading)). `ChatCallDto` has `Busy` and `Answered`, `ChatCallStatusDto` has `RingTimeout`: regenerate OpenAPI snapshots and SDKs.

Since 0.1.37 (calls): apps with chat add a migration for `cw.ChatCalls`, `cw.ChatCallParticipants` and the column `cw.ChatMessages.CallId` (`coworkee migrations add ChatCalls`). Calls need `options.UseChatCalls()` in the app host (the app's own LiveKit server; or `Coworkee:Chat:Calls` for another one) and `Chat.Calls` for the roles that call; without them nothing changes. `ChatConversationDto` and `ChatMessageDto` have new members: regenerate OpenAPI snapshots and SDKs.

Since 0.1.31 (hiding chats): apps with chat add a migration for the column `cw.ChatMembers.HiddenAt` (`coworkee migrations add ChatHidden`); nothing is hidden before. Own implementations of `IChatApi` add `FindPeopleAsync` and `HideAsync`.

Since 0.1.25 (group chats): apps with chat add a migration for the column `cw.ChatConversations.GroupId` (`coworkee migrations add ChatGroups`). Creating free group chats needs `Chat.Groups.Create`: give it to the roles that had `Chat.Use` and should keep creating groups (the template's `DemoSeed` does). Only admins of a free group chat rename it and add people now (before, every member did); existing chats keep their creator as admin. `GET /api/v1/chat/contacts` returns a page (50) instead of everyone; `IChatApi.GetContactsAsync` takes `search`, `skip` and `take`, and `IChatApi` has new members (own implementations add them).

Since the thumbnails, apps need a migration for the column `cw.ChatAttachments.ThumbnailKey`; pictures sent before keep showing the full file in the list.

Apps need a migration (`cw.ChatConversations`, `cw.ChatMembers`, `cw.ChatReactions`, `cw.ChatAttachments`, new columns of `cw.ChatMessages`). Direct messages from before move into conversations at the next start (`ChatLegacyMessages`); what the recipient had read stays read.
