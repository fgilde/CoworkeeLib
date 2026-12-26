# User status

Everyone in a tenant can see who is there. A dot on every avatar (in the chat list, the members of a chat, user lists, the person page) says *Online*, *Busy*, *Away* or *Offline*. Its tooltip adds the text and the end time the person set. The status is part of the [realtime module](realtime.md#presence): every change reaches the other people of the tenant at once, and no one in another tenant.

![The user menu with the statuses, the own status at the top](../assets/screenshots/user-status-menu-light.webp){ .shot }

![Status dots in the chat list and on the members of a chat](../assets/screenshots/user-status-chat-dark.webp){ .shot }

## The statuses

| Status | Comes from | Dot |
|---|---|---|
| *Offline* | no open window (no hub connection), or the person chose *Appear offline* | an empty circle |
| *Online* | at least one open window | green |
| *Away* | no input in any window of the browser for `AwayAfter` (5 minutes), or chosen | yellow |
| *Busy* | chosen; does not want to be disturbed | red |

Offline takes precedence over everything: someone who chose *Busy* and closed their last window is offline. A chosen status takes precedence over the automatic away: someone *Busy* who stops typing stays busy.

The idle time counts across all windows of one browser (they share it through `localStorage`). If an idle window on another device sets someone to away while they work in an active one, the active window takes it back.

## Choosing a status

The user menu (`CoworkeeUserMenu`) shows your own status at the top and lists the statuses to choose from, *Appear offline* and *Set a status message*. In the dialog you set a status, a text of up to 100 characters (*In the planning until 3*) and when to clear it: never, after 30 minutes, 1, 2 or 4 hours, at the end of today or at a time (a time already past today means tomorrow). Choosing *Online* clears status, text and end.

The status is stored per user and tenant (`cw.UserStatuses`), so it is the same in every window and on every device. It is kept after signing out.

When the end time is reached, the status ends for everyone at once (each browser counts down to it), and the person's own window removes it from the server.

With *Appear offline* (`Coworkee:UserStatus:AllowAppearOffline`, on by default), others see the person as offline and the online list leaves them out. They still get messages, calls and notifications. Their own menu shows that they appear offline.

## Do not disturb

This applies to every status registered with `doNotDisturb` (built in: *Busy*):

- **Calls do not ring.** A call in a direct chat with someone busy ends at once as missed. The caller sees *{Name} is busy* with *Write a message* and *Call again*. The busy person finds *Missed call* in the chat and gets a silent notification. In a group call it does not ring for the busy members, only for the others.
- **Notifications arrive silently.** They are stored and listed in the bell as always, but there is no snackbar, no push notification on the phone and no message pop-up in the chat. The user menu says so under the status: *Calls do not ring, notifications are silent*.

![A call to someone busy: it does not ring, the caller can write instead](../assets/screenshots/chat-call-busy-light.webp){ .shot }

## Own statuses

Statuses are registered in code. *Busy* (red, do not disturb) and *Away* (yellow) are built in; online and offline come from the connections and are always there. You can add your own, change a built-in one by adding it again with its key, or remove one:

```csharp
using Coworkee.Contracts.Realtime;
using Coworkee.Realtime.Status;

services.AddCoworkeeUserStatuses(s => s
    .Add("meeting", "In a meeting", "info", doNotDisturb: true)
    .Add("vacation", "On vacation", "#8e24aa")
    .Remove(UserStatusKeys.Away));   // nobody turns away automatically any more
```

The label is English and goes through `L[...]` in the browser, so put its translations into the app's language files. The color is a theme color (`success`, `warning`, `error`, `info`, `primary`, ...) or any CSS color. The icon is optional SVG markup (`icon:`), shown beside the label in the menu. Keys have at most 50 characters; `online` and `offline` are refused. Several modules may call `AddCoworkeeUserStatuses`. A stored status that is no longer registered is shown as online.

| Configuration | |
|---|---|
| `Coworkee:UserStatus:AwayAfter` | idle time until *Away*, default `00:05:00`; `00:00:00` turns the automatic away off |
| `Coworkee:UserStatus:AllowAppearOffline` | people may appear offline, default `true` |

## In own components

`UserAvatar` shows the dot (`ShowPresence="false"` hides it, as message avatars and call tiles do). `Presence` (scoped) gives you the status of anyone and your own:

```csharp
@inject Presence Presence

var status = await Presence.StatusAsync(userId);   // UserStatusView: Key, Label, Color, Icon, Text, Until, Css
Presence.Changed += id => ...;                       // someone's status changed, also when its end passed
await Presence.SetAsync("busy", "Release review", DateTimeOffset.Now.AddHours(1));
if (Presence.DoNotDisturb) { ... }                    // the own status wants quiet
```

To build your own menu, use `UserStatusMenuItems`, the menu items of the user menu. The automatic away starts with `CoworkeeUserMenu` (`Presence.StartAsync(userId)`). If your layout does not use that menu, call `StartAsync` yourself.

## API

| Endpoint | |
|---|---|
| `GET /api/v1/realtime/status` | the statuses to choose from, `awayAfter`, `appearOffline` and the own status (`UserStatusSetupDto`) |
| `PUT /api/v1/realtime/status` | `{ "status", "text", "until" }` chooses the own status; `null` or `online` clears it; `400` for an unknown status, a text over 100 characters or an end in the past |
| `PUT /api/v1/realtime/status/away` | `{ "away" }` the idle state of the browser |
| `GET /api/v1/realtime/presence/users` | everyone of the tenant who is online, with status, text, end and away (`PresenceDto`); people who appear offline are left out |
| `GET /api/v1/realtime/presence` | only the ids of the people online |

Every signed-in user may set their own status; nobody can set someone else's. The requests are `SetUserStatusCommand`, `GetUserStatusQuery` and `GetPresenceQuery` (also through MCP and the assistant). `SetUserAwayCommand` is not available to the assistant as a tool.

Changes are sent as `presence.changed` (`PresenceDto`) on the topic `tenant:presence`, which only signed-in users of that tenant receive. On the server, use `UserPresence` (scoped) with `OfAsync(userId, tenantId)`, `VisibleAsync(tenantId)` and `DoNotDisturbAsync(userIds)`.

## Personal data

The personal data export has a section `status` with the chosen status, text and end; erasing the user removes the row.

## Upgrading

When you upgrade to a version with the user status, add a migration for `cw.UserStatuses` and the column `cw.ChatCallParticipants.Busy` (`coworkee migrations add UserStatus`). `PresenceDto` has new members; `GET /api/v1/realtime/presence` still returns ids. Regenerate OpenAPI snapshots and SDKs.
