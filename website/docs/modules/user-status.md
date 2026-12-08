# User status

Everyone of a tenant sees who is there: a dot on every avatar (in the chat list, the members of a chat, user lists, the person page) says *Online*, *Busy*, *Away* or *Offline*, and its tooltip adds the text and the end someone gave. The status is part of the [realtime module](realtime.md#presence): every change reaches the other people of the tenant at once and no one of another tenant.

![The user menu with the statuses, the own status at the top](../assets/screenshots/user-status-menu-light.webp){ .shot }

![Status dots in the chat list and on the members of a chat](../assets/screenshots/user-status-chat-dark.webp){ .shot }

## The statuses

| Status | Comes from | Dot |
|---|---|---|
| *Offline* | no open window (no hub connection), or the person chose *Appear offline* | an empty circle |
| *Online* | at least one open window | green |
| *Away* | no input in any window of the browser for `AwayAfter` (5 minutes), or chosen | yellow |
| *Busy* | chosen; does not want to be disturbed | red |

Offline wins over everything: someone who chose *Busy* and closed his last window is offline. A chosen status wins over the automatic away: someone *Busy* who stops typing stays busy. The idle time counts across all windows of one browser (they share it through `localStorage`); when an idle window on another device turns someone away while he works in an active one, the active window takes it back.

## Choosing a status

The user menu (`CoworkeeUserMenu`) shows the own status at the top and lists the statuses to choose from, *Appear offline* and *Set a status message*. The dialog takes a status, a text of up to 100 characters (*In the planning until 3*) and when to clear it: never, after 30 minutes, 1, 2 or 4 hours, at the end of today or at a time (a time already past today means tomorrow). Choosing *Online* clears status, text and end. The status is stored per user and tenant (`cw.UserStatuses`), so it is the same in every window and on every device, and stays after signing out.

When the end passes, the status is over for everyone at once (each browser counts down to it) and the person's own window removes it from the server.

*Appear offline* (`Coworkee:UserStatus:AllowAppearOffline`, on by default): others see the person offline and the online list leaves him out; he still gets messages, calls and notifications. His own menu shows that he appears offline.

## Do not disturb

A status registered with `doNotDisturb` (built in: *Busy*):

- **Calls do not ring.** A call in a direct chat with someone busy ends at once as missed: the caller sees *{Name} is busy* with *Write a message* and *Call again*, the busy person finds *Missed call* in the chat and a silent notification. In a group call the busy members are not rung; the others are.
- **Notifications arrive silently.** They are stored and listed in the bell as always, but no snackbar pops up, no push notification goes to the phone, and the chat shows no message pop-up. The user menu says so under the status: *Calls do not ring, notifications are silent*.

![A call to someone busy: it does not ring, the caller can write instead](../assets/screenshots/chat-call-busy-light.webp){ .shot }

## Own statuses

Statuses are registered in code. Built in are *Busy* (red, do not disturb) and *Away* (yellow); online and offline come from the connections and are always there. Add your own, change a built-in one by adding it again with its key, or remove one:

```csharp
using Coworkee.Contracts.Realtime;
using Coworkee.Realtime.Status;

services.AddCoworkeeUserStatuses(s => s
    .Add("meeting", "In a meeting", "info", doNotDisturb: true)
    .Add("vacation", "On vacation", "#8e24aa")
    .Remove(UserStatusKeys.Away));   // nobody turns away automatically any more
```

The label is English and goes through `L[...]` in the browser: put its translations into the app's language files. The color is a theme color (`success`, `warning`, `error`, `info`, `primary`, ...) or any CSS color; the icon is optional SVG markup (`icon:`), shown beside the label in the menu. Keys have at most 50 characters; `online` and `offline` are refused. `AddCoworkeeUserStatuses` may be called by several modules; a stored status that is no longer registered shows as online.

| Configuration | |
|---|---|
| `Coworkee:UserStatus:AwayAfter` | idle time until *Away*, default `00:05:00`; `00:00:00` turns the automatic away off |
| `Coworkee:UserStatus:AllowAppearOffline` | people may appear offline, default `true` |

## In own components

`UserAvatar` shows the dot (`ShowPresence="false"` hides it, as message avatars and call tiles do). `Presence` (scoped) has the status of anyone and of oneself:

```csharp
@inject Presence Presence

var status = await Presence.StatusAsync(userId);   // UserStatusView: Key, Label, Color, Icon, Text, Until, Css
Presence.Changed += id => ...;                       // someone's status changed, also when its end passed
await Presence.SetAsync("busy", "Release review", DateTimeOffset.Now.AddHours(1));
if (Presence.DoNotDisturb) { ... }                    // the own status wants quiet
```

`UserStatusMenuItems` are the menu items of the user menu for an own menu. The automatic away starts with `CoworkeeUserMenu` (`Presence.StartAsync(userId)`); an own layout without it calls `StartAsync` itself.

## API

| Endpoint | |
|---|---|
| `GET /api/v1/realtime/status` | the statuses to choose from, `awayAfter`, `appearOffline` and the own status (`UserStatusSetupDto`) |
| `PUT /api/v1/realtime/status` | `{ "status", "text", "until" }` chooses the own status; `null` or `online` clears it; `400` for an unknown status, a text over 100 characters or an end in the past |
| `PUT /api/v1/realtime/status/away` | `{ "away" }` the idle state of the browser |
| `GET /api/v1/realtime/presence/users` | everyone of the tenant who is online, with status, text, end and away (`PresenceDto`); who appears offline is left out |
| `GET /api/v1/realtime/presence` | only the ids of those online |

Every signed-in user may set his own status; nobody sets another's. The requests are `SetUserStatusCommand`, `GetUserStatusQuery` and `GetPresenceQuery` (also through MCP and the assistant); `SetUserAwayCommand` is no assistant tool.

Changes go as `presence.changed` (`PresenceDto`) on the topic `tenant:presence`, which only signed-in users of that tenant receive. On the server, `UserPresence` (scoped) answers `OfAsync(userId, tenantId)`, `VisibleAsync(tenantId)` and `DoNotDisturbAsync(userIds)`.

## Personal data

The personal data export has a section `status` with the chosen status, text and end; erasing the user removes the row.

## Upgrading

Since the user status, apps add a migration for `cw.UserStatuses` and the column `cw.ChatCallParticipants.Busy` (`coworkee migrations add UserStatus`). `PresenceDto` has new members; `GET /api/v1/realtime/presence` still returns ids. Regenerate OpenAPI snapshots and SDKs.
