---
title: "Echtzeit und Zusammenarbeit in Blazor-Apps"
description: "SignalR-Echtzeit für ASP.NET Core und Blazor: Tabellen und Detailseiten live, Präsenz, Benachrichtigungen, Chat, Kommentare, Hintergrundjobs und Redis-Backplane."
---

# Realtime und Zusammenarbeit

Eine Coworkee-App hält pro Tab eine SignalR-Verbindung, und das meiste, was andere tun, kommt darüber an. Eine Tabelle lädt neu, wenn sich ihre Entity ändert. Eine Detailseite merkt, dass ihr Datensatz gelöscht wurde, und springt zurück zur Liste. Nimmt ein Admin eine Rolle weg, verschwinden die Menüeinträge, während der Benutzer die Seite noch offen hat.

Meist reicht dafür ein Attribut an der Entity, in der Seite brauchst du keinen Code.

## Entity-Änderungen in der Oberfläche

```csharp
[Realtime(CatalogPermissions.Brands.View)]
public sealed class Brand : AuditedEntity, IMultiTenant { }
```

Jedes gespeicherte Anlegen, Ändern und Löschen von `Brand` geht jetzt an die Benutzer des Mandanten, die `Brands.View` haben (weiches Löschen zählt als Löschen). Eine `CoworkeeDataTable` von `BrandDto` bekommt das von selbst mit. Änderungen, die zusammen ankommen, führen nur zu einem Neuladen; auch wenn 200 Zeilen auf einmal gelöscht werden, lädt die Tabelle also nicht 200-mal neu. In Detailseiten und überall sonst abonnierst du ausdrücklich:

```razor
<EntityWatch EntityType="Brand" EntityId="Id" ReturnHref="/catalog/brands" OnChanged="LoadAsync" />
<RealtimeSubscription Topic="type:Brand" OnEvent="_ => LoadAsync()" />
```

Um zwei Dinge musst du dich selbst kümmern. Datensätze, die nur manche sehen dürfen, schickst du über eigene Topics mit `IRealtimePublisher.PublishAsync`. Und `ExecuteUpdate`/`ExecuteDelete` umgehen den Change Tracker, dafür wird also nichts veröffentlicht, wenn du es nicht selbst tust.

Berechtigungsänderungen kommen auf demselben Weg an. Wird eine Rolle, eine Berechtigung oder eine Gruppenmitgliedschaft gespeichert, lädt der Client seine Berechtigungen neu, und `AuthorizeView` und der Seitenschutz prüfen erneut. Der Server entfernt den Benutzer außerdem aus Topics, denen er nicht mehr folgen darf.

Wer mehrere Rollen hat, kann in der App-Leiste eine auswählen und arbeitet dann nur in dieser Rolle. Die Komponente `NotAllowed` bietet den Wechsel in eine Rolle an, mit der sich die Seite öffnen lässt.

## Präsenz, Benachrichtigungen und Chat

Wer mindestens eine offene Verbindung hat, ist online und bekommt einen grünen Punkt am `UserAvatar`. Schließt er den letzten Tab, gilt er erst nach ein paar Sekunden als offline, damit der Status beim Neuladen einer Seite nicht flackert.

Benachrichtigungen erscheinen in der Glocke der App-Leiste und unter `/notifications`, live in jedem Tab, die ungelesenen zusätzlich einmal am Tag als Mail:

```csharp
await notifier.NotifyAsync([reviewerId], "review.requested", "Review requested",
    $"{asset.Name} waits for you", link: $"/assets/{asset.Id}", ct);
```

`NotifyLocalizedAsync` macht dasselbe mit englischen Texten als Schlüssel, alle Leser bekommen den Text dann in ihrer Sprache. Registrierst du Benachrichtigungstypen (`AddNotificationTypes`), kommt dazu ([Einstellungen, Verfolgen und verzögerte Mails](../modules/realtime.md#einstellungen-verfolgen-und-verzogerte-mails)):

- Kategorien und Einstellungen pro Benutzer, in der App und per E-Mail
- das Verfolgen von Datensätzen (`Followable<T>`, `CoworkeeFollowButton`)
- `INotifier.PublishAsync` für Empfänger, Verfolgende und eine Zielgruppe
- Mails pro Benachrichtigung mit Verzögerung, Bündelung und einer Mail-Vorlage pro Typ

Wer etwas bekommt, beschreibst du mit einem [Event-Ziel](../fundamentals/event-targets.md). Es funktioniert für Benachrichtigungen, Toasts, Mails und Realtime-Events gleich. Die Empfänger werden in der Datenbank ermittelt, bei Live-Nachrichten nur unter den Benutzern, die gerade online sind:

```csharp
await notifier.SendAsync(new NotificationRequest(EventTarget.Permission(OrderPermissions.View).Except(EventTarget.Current), "Order shipped")
    { Delivery = Delivery.Stored | Delivery.Toast, Mail = MailDelivery.WhenOffline }, ct);
await notifier.ToastAsync(EventTarget.All, "Maintenance at 18:00", NotificationSeverity.Warning, ct);
```

`Coworkee.Chat` bringt Direkt- und Gruppenchats innerhalb eines Mandanten: formatierte Nachrichten, `@`-Erwähnungen von Personen und `#`-Erwähnungen von Datensätzen, Antworten, Reaktionen, Dateien und Bilder, Lesemarken und eine Tipp-Anzeige. Eine neue Nachricht erscheint als Snackbar, außer der Chat ist schon offen.

Die Chatseite öffnet jeden Chat als eigenes Panel neben der Liste, und jeder Chat lässt sich in ein eigenes Fenster verschieben. Mini-Chats docken unten rechts an, und `/chat/app` lässt sich als eigene App installieren. Mit `@AI` antwortet der Assistent in einem Chat mit anderen Personen, und KI-Chats stehen in derselben Liste.

Audio- und Videoanrufe mit Bildschirmfreigabe startest du aus jedem Chat, zu zweit oder als Gruppenbesprechung. Sie laufen über den eigenen LiveKit-Server der App. Bei den anderen Mitgliedern klingelt es. Ein laufender Anruf hat eine Schaltfläche zum Beitreten in der Liste, im Kopf des Chats und im Mini-Chat, und im Verlauf bleiben verpasste Anrufe und die Dauer der Anrufe stehen ([Chat](../modules/chat.md)).

## Kommentare, Tags, Bewertungen und Reaktionen

`Coworkee.Social` ergänzt Kommentare mit Antworten, Tags, Bewertungen von 1 bis 5 Sternen und Emoji-Reaktionen an den Entities, die du auswählst:

```csharp
context.Services.AddCoworkeeSocial(social => social
    .Comments<Product>("Products", id => $"/products/{id}")
    .Tags<Product>("Products"));
```

Jeder Baustein hat eigene Berechtigungen zum Ansehen, Anlegen und Moderieren. `CoworkeeComments`, `CoworkeeTags` und `CoworkeeRating` bekommen Entity-Typ und Id und blenden aus, was der Benutzer nicht darf; Kommentar-Threads laden live nach. Kommentare können einen Status haben (offen, geschlossen), den `Social.Comments.SetStatus` ändert, und `CoworkeeReactions` zeigt die Emoji-Leiste ([Status, App-Werte und Prüfungen](../modules/social.md#status-app-werte-und-prufungen), [Reaktionen](../modules/social.md#reaktionen)).

## Mails, Jobs und die Redis-Backplane

Mails sind Scriban-Vorlagen mit Vorgaben je Sprache, die Admins überschreiben können. Admins können auch eigene Vorlagen schreiben und als Kampagne an intelligente Benutzerlisten schicken. Ein Hintergrundjob verschickt die Mails aus einer Warteschlange und wiederholt fehlgeschlagene Versuche.

Jobs laufen auf Hangfire, und zwar als der Benutzer, der sie eingereiht hat. Mandantenfilter und Audit verhalten sich also wie in einem Request:

```csharp
jobs.Enqueue<RenderPreviewJob, RenderPreview>(new RenderPreview(asset.Id), queue: "processing");
services.AddRecurringJob<CleanupJob>("cleanup", "0 3 * * *");
```

Eine Instanz braucht nichts weiter. Bei mehreren API-Instanzen schaltet ein Connection-String `redis` die SignalR-Backplane ein und teilt Präsenz und Cache-Invalidierung zwischen ihnen. Den Redis-Container legt der AppHost von Aspire selbst an; `UseRedis(...)` nutzt einen vorhandenen Server, `WithoutRedis()` lässt ihn weg. Antwortet Redis nicht mehr, schreiben die Dienste eine Warnung ins Log und arbeiten mit dem lokalen Stand weiter.

**Stand:** Fährt der Worker mitten in einer Kampagne herunter, bleibt sie auf `Sending` stehen und wird nicht fortgesetzt. Die Präsenzabfrage liest einen Redis-Hash pro Instanz und ist damit für eine Handvoll Instanzen gedacht.

- [Realtime und Benachrichtigungen](../modules/realtime.md): Topics, aktive Rolle, Präsenz, Endpunkte für Benachrichtigungen
- [Chat](../modules/chat.md) und [Kommentare, Tags, Bewertungen und Reaktionen](../modules/social.md)
- [Mailing](../modules/mailing.md): Vorlagen, Kampagnen, Mail-Anbieter
- [Hintergrundjobs](../modules/background-jobs.md) und [Skalierung mit Redis](../hosting/redis.md)
