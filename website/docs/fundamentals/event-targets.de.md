# Events und Ziele

Ein `EventTarget` legt fest, wer einen Toast, eine Benachrichtigung, eine Mail oder ein Realtime-Event bekommt. Dieselben Ziele gelten im [Notifier](../modules/realtime.md#benachrichtigungen) und für Realtime-Events. Aufgelöst werden sie im aktuellen Mandanten.

```csharp
await notifier.SendAsync(new NotificationRequest(EventTarget.Permission(OrderPermissions.View).Except(EventTarget.Current), "Order {0} shipped")
{
    Arguments = [order.Number],
    Link = $"/orders/{order.Id}",
    Delivery = Delivery.Stored | Delivery.Toast,
    Severity = NotificationSeverity.Success,
    Mail = MailDelivery.WhenOffline,
}, ct);

await notifier.ToastAsync(EventTarget.All, "Maintenance at 18:00", NotificationSeverity.Warning, ct);
```

## Ziele

| Ziel | Wer |
|---|---|
| `EventTarget.All` | jeder Benutzer des Mandanten |
| `EventTarget.Global` | jeder Benutzer jedes Mandanten: nur Realtime und Toasts (Systemmeldungen); für gespeicherte Benachrichtigungen nicht erlaubt |
| `EventTarget.Current` | die aktuelle Sitzung (alle Tabs dieser Anmeldung) bei Realtime und Toasts, sonst und in `Except` der aktuelle Benutzer |
| `EventTarget.Users(id1, id2)` | diese Benutzer |
| `EventTarget.Permission("Orders.View")` | die Benutzer mit der Berechtigung |
| `EventTarget.Role("Dispatcher")` | die Benutzer mit der Rolle, direkt oder über eine Gruppe |
| `EventTarget.Group(groupId)` | die Mitglieder der Gruppe und ihrer Untergruppen |
| `EventTarget.Users(u => ...)` | die Benutzer, auf die ein Prädikat passt (unten) |
| `EventTarget.Custom<TResolver>(args)` | die Benutzer, die ein `IAudienceResolver` der App liefert |
| `EventTarget.Users(selection)` | die Benutzer einer `UserSelection` (Filter des OData-Sets Users, hinzugefügte, ausgelassene) mit den Berechtigungen des aktuellen Benutzers ([unten](#benutzerauswahl)) |
| `a \| b`, `a.Or(b)` | die Benutzer beider Ziele |
| `a.Except(b)` | die Benutzer von `a` ohne die von `b`, z. B. `.Except(EventTarget.Current)`, um den Auslöser auszulassen |

### Prädikate

Ein Prädikat über `EventUser` (`Id`, `UserName`, `Email`, `FirstName`, `LastName`) läuft in der Datenbank als **eine Abfrage**. Vier Marker werden dabei zu Unterabfragen über die Rollen, Freigaben und Gruppen der Bibliothek:

```csharp
EventTarget.Users(u => u.InGroup(salesId) && u.HasPermission(OrderPermissions.Approve) && !u.IsInRole("Trainee"))
EventTarget.Users(u => u.Email!.EndsWith("@partner.example") && u.IsOnline())
```

| Marker | Bedeutung |
|---|---|
| `HasPermission(name)` | wie `IPermissionChecker`: eine Rolle (direkt oder über eine Gruppe) mit der Berechtigung oder einer, die sie einschließt, die Admin-Rolle, eine Freigabe des Benutzers oder einer seiner Gruppen (die Freigabe einer Gruppe reicht nicht in ihre Untergruppen). Berechnete Berechtigungen, Freigaben auf einzelnen Ressourcen und die gewählte aktive Rolle zählen nicht |
| `IsInRole(name)` | hat die Rolle, direkt oder über eine seiner Gruppen |
| `InGroup(id)` | Mitglied der Gruppe oder einer ihrer Untergruppen |
| `IsOnline()` | hat gerade eine Realtime-Verbindung |

Die Argumente der Marker müssen Werte sein (Konstanten oder Variablen) und dürfen nicht vom geprüften Benutzer stammen. Kann die Datenbank einen Ausdruck nicht ausführen, schlägt der Aufruf sofort fehl, und die Meldung nennt den Ausdruck. Es werden nie Benutzer geladen und einzeln im Speicher geprüft.

### Zielgruppen der App

Manche Zielgruppen kann die Bibliothek nicht kennen, etwa die Beteiligten einer Sendung. Dafür schreibst du einen `IAudienceResolver`. Registrieren musst du ihn nicht; ein nicht registrierter Resolver wird mit seinen Abhängigkeiten erzeugt:

```csharp
public sealed class ShipmentAudience(AppDbContext db) : IAudienceResolver
{
    public async Task<IReadOnlyCollection<Guid>> ResolveAsync(object? args, CancellationToken ct) =>
        await db.ShipmentParties.Where(p => p.ShipmentId == (Guid)args!).Select(p => p.UserId).ToListAsync(ct);
}

await notifier.SendAsync(new NotificationRequest(EventTarget.Custom<ShipmentAudience>(shipment.Id), "Shipment departed"), ct);
```

## Benutzerauswahl

Eine `UserSelection` enthält, was jemand in einer Benutzertabelle gewählt hat: alle, auf die der Filter passt (`AllMatching`; `Filter` ist ein OData-`$filter` des Sets Users, null für alle), dazu `Included`, ohne `Excluded` (je höchstens 1.000 IDs, `UserSelection.MaxIds`). Sie ist ein einfacher, serialisierbarer Record. Du kannst sie speichern, senden und später auflösen. Eine große Auswahl wird als Filter gesendet, der Browser muss also nie Tausende IDs verarbeiten.

```csharp
var selection = new UserSelection("Groups/any(g: g/Id eq 6a1f...)", Excluded: [bobId]);
await notifier.SendAsync(new NotificationRequest(EventTarget.Users(selection), "Inventur beginnt am Montag"), ct);

UserSelection.Of(aliceId, carlId);   // nur diese Benutzer, wenn der Aufrufer sie sehen darf
```

Der Server löst sie mit den Berechtigungen des **aktuellen Benutzers** auf und erfasst damit dieselben Benutzer, die ihm das Set Users zeigen würde: Es gelten `Identity.Users.View`, der Mandant, die Zeilenfilter des Sets und die Gruppenauswahl. Einen Filter, den der Benutzer nicht ausführen darf (eine verborgene Eigenschaft, ein unbekannter Name), lehnt der Server ab. Vom Browser hinzugefügte IDs zählen nur, wenn der Aufrufer diese Benutzer sehen darf.

Als Ziel erreicht die Auswahl die aktiven Benutzer des Mandanten und folgt den Regeln der Ziele: Der Auslöser bleibt außen vor (die Auswahl nennt ihn nicht per ID), und die Benachrichtigungseinstellungen gelten.

Ohne die Berechtigung, Benutzer zu sehen, wirft `EventTarget.Users(selection)` eine Exception. In eigenem Code liefert `IUserSelectionResolver.ResolveAsync(selection)` die IDs oder den Fehler (`Forbidden`, `Validation`).

`POST /api/v1/identity/users/selection/count` (`Identity.Users.View`, Body: die Auswahl) antwortet mit `{ "users": 12, "active": 11 }` (`ICoworkeeApi.CountUserSelectionAsync`).

### Benutzer wählen in Blazor

`CoworkeeUserSelection` (`Coworkee.Client.Blazor.Components.Users`) ist eine Datentabelle über das Set Users mit dessen Facetten, Suche und Spaltenfiltern:

- Der Schalter *Alle, auf die der Filter passt* übernimmt jeden Treffer.
- Das Kästchen einer Zeile lässt einen Benutzer aus oder nimmt ihn dazu.
- Mit *Benutzer hinzufügen* fügst du jeden per Name hinzu.

Zu den Facetten des Sets Users kommen zwei weitere. **Rollen** findet die Mitglieder einer Rolle, egal ob sie direkt vergeben ist oder über eine Gruppe mit dieser Rolle (so zählen auch Berechtigungen die Rollen). **Gruppen** ist ein Baum und findet die Mitglieder von Gruppen und ihren Untergruppen. Beide erscheinen nur, wenn der Benutzer Rollen bzw. Gruppen lesen darf.

Die Zahl unter der Tabelle kommt vom Server und ist live: Ändern sich Benutzer, lädt die Tabelle neu und zählt noch einmal.

```razor
<CoworkeeUserSelection @bind-Value="_recipients" CountChanged="c => _count = c" Filter="IsActive eq true" />

@code {
    private UserSelection _recipients = new();
    private UserSelectionCountDto? _count;
}
```

Beide sind Facetten der Seite (`PageFacets` der Datentabelle). Eine gewählte Rolle oder Gruppe wird zu einem OData-Filter der Auswahl: `(Roles/any(r: r/RoleId eq ...) or Groups/any(m: m/GroupId in (...)))` und `Groups/any(m: m/GroupId in (...))`. Das Set Users hat dafür die Navigation `Roles`, die direkten Rollen eines Benutzers.

`Filter` schränkt die Tabelle ein und wird Teil der Auswahl; `PageSize` setzt die Zeilen pro Seite. Den Wert schickst du unverändert an den Server, z. B. in einem eigenen Request mit `EventTarget.Users(request.Recipients)`.

Die Komponente eignet sich auch für andere Zwecke als einen Versand. Die Standardwerte dieser Optionen passen zum Versand oben:

| Parameter | |
|---|---|
| `AllowAllMatching` (`true`) | `false` blendet *Alle, auf die der Filter passt* aus: Der Wert sind nur die angehakten Benutzer, nie `AllMatching`, und auf dem Server wird nichts gezählt (angezeigt wird *{0} ausgewählt*) |
| `Multiple` (`true`) | `false`: Ein angehakter Benutzer ersetzt den vorherigen, mit einem Chip; *Alle, auf die der Filter passt* ist dann aus |
| `Required` | `Error` ist *Wähle einen Benutzer.*, solange niemand gewählt ist |
| `Max` | `Error` ist *Wähle höchstens {0}.*, sobald es mehr sind |
| `SelectedIds` / `SelectedIdsChanged` | die angehakten Benutzer (`Included`) als Liste, für eine Auswahl ohne *Alle, auf die der Filter passt* |

`Error` und `HasError` sind öffentlich, damit Formulare sie nutzen können. Die Komponente zeigt den Fehler unter der Tabelle, sobald der Benutzer die Auswahl geändert hat. `Filter` gilt auch für *Benutzer hinzufügen*: Wer nicht darauf passt, lässt sich nicht hinzufügen.

*Mitglied hinzufügen* auf der Gruppenseite nutzt die Komponente so: Du hakst mehrere Benutzer an, die noch keine Mitglieder sind (`Filter="not Groups/any(m: m/GroupId eq ...)"`), und ein Aufruf fügt sie alle hinzu.

```razor
<CoworkeeUserSelection AllowAllMatching="false" @bind-SelectedIds="_ids" Max="20" />
<MudButton Disabled="_ids.Count == 0">@L["Add ({0})", _ids.Count]</MudButton>

@code {
    private IReadOnlyList<Guid> _ids = [];
}
```

`UserPickerField` ist dieselbe Auswahl als Formularfeld. Das Feld zeigt den gewählten Benutzer, mit `Multiple` den Text *{0} Benutzer* und je Benutzer einen entfernbaren Chip. Ein Klick öffnet die Auswahl in einem Popup, ohne *Alle, auf die der Filter passt*. Bei einem einzelnen Benutzer schließt die Wahl das Popup.

Parameter: `Value` / `ValueChanged` (`Guid?`, ein Benutzer), `Values` / `ValuesChanged` (`IReadOnlyList<Guid>`, mit `Multiple`), `Multiple`, `Required`, `Max`, `Label`, `Disabled`, `Filter`.

`Required` und `Max` validieren wie bei jedem MudBlazor-Feld: Ein umgebendes `MudForm` (ein MudEx-Bearbeitungsdialog) ist ungültig, solange das Feld leer ist oder zu viele Benutzer enthält, und `HasError` ist dann true. Du kannst das Feld auch als Editor in einem MudEx-Bearbeitungsdialog verwenden:

```razor
<UserPickerField Label="Reviewer" @bind-Value="_reviewerId" Required="true" Filter="IsActive eq true" />
<UserPickerField Label="Watchers" Multiple="true" @bind-Values="_watcherIds" />
```

```csharp
meta.Property(f => f.ReviewerId).WithLabel(L["Reviewer"]).RenderWith<UserPickerField, Guid?>(p => p.Value, p => p.Required = true);
```

## Benachrichtigungen aus der Administration senden

Die Seite *Benachrichtigung senden* sendet eine Benachrichtigung an eine Benutzerauswahl. Du findest sie unter Administration → Kommunikation (`/cw/admin/notifications/send`, Seitenschlüssel `send-notification`, Berechtigung `Notifications.Send`). Das Formular hat diese Felder:

- Titel und Text
- optionale Argumente, eins pro Zeile: Titel und Text sind dann englische Texte mit `{0}`-Platzhaltern, die jeder in seiner Sprache sieht
- Link: ein Pfad der App oder eine http(s)-Adresse
- Schweregrad
- Eingang und/oder Toast
- Mail: wie jeder Empfänger es gewählt hat, nie, immer oder wenn offline
- Typ: der allgemeine oder ein registrierter Typ

Um die Empfänger zu wählen, brauchst du zusätzlich `Identity.Users.View`; die System-Admin-Rolle hat beide Berechtigungen. Die Seite sendet über `INotifier.SendAsync`, also gelten die Regeln oben: Der Absender bleibt außen vor, die Benachrichtigungseinstellungen werden beachtet, und ein Toast erreicht sofort alle, die online sind.

Dasselbe geht aus Code oder einem anderen Client mit `POST /api/v1/notifications/send` und einem `SendNotificationRequest` (`ICoworkeeApi.SendNotificationAsync`):

```json
{ "recipients": { "filter": "contains(Email,'@acme.test')", "allMatching": true, "excluded": ["..."] },
  "title": "Maintenance at {0}", "body": "Please save your work.", "arguments": ["18:00"],
  "link": "/status", "severity": "Warning", "stored": true, "toast": true, "mail": "WhenOffline", "type": null }
```

## Wie Ziele aufgelöst werden

`IEventTargetResolver` (implementiert in Coworkee.Identity) löst Ziele im aktuellen Mandanten auf. Ein Ziel kann das nur weiter einschränken, nie darüber hinausgehen:

- **Realtime und Toasts** (`TopicsAsync`): `All` geht einmal an das Topic des Mandanten `tenant:events`, `Global` an `global:events`, `Current` an das Topic der Sitzung (`session:{sid}`, oder an das eigene Topic des Benutzers, wenn es keine Sitzung gibt, etwa in einem Job). Bei jedem anderen Ziel fragt Coworkee zuerst die [Anwesenheit](../modules/realtime.md#anwesenheit) nach den Benutzern des Mandanten, die online sind, und wertet das Ziel nur für sie aus. Jeder von ihnen bekommt das Event auf seinem Topic `user:{id}`. Der Aufwand hängt deshalb davon ab, wie viele Benutzer online sind, nicht von der Größe des Mandanten.
- **Gespeicherte Benachrichtigungen und Mails** (`UsersAsync`): die aktiven Benutzer des Mandanten, in einer Abfrage. Benutzer-IDs (auch mit `Current` und `Except` von IDs) brauchen keine Datenbank und werden unverändert übernommen, wie es `NotifyAsync` schon immer macht.

Benutzer anderer Mandanten und inaktive Benutzer sind nie dabei, auch wenn ein `IAudienceResolver` sie liefert. Topics werden weiterhin beim Abonnieren geprüft: Ein Client kann nur seinem eigenen Benutzer- und Sitzungsthema, `tenant:events` seines Mandanten und `global:events` folgen.

## Realtime-Events für ein Ziel

`RealtimeEvents` veröffentlicht an ein Ziel statt an ein Topic. In einer Unit of Work mit offenen Änderungen wird das Event nach dem Commit gesendet (bei einem Rollback gar nicht), sonst sofort:

```csharp
internal sealed class ApproveOrderHandler(AppDbContext db, RealtimeEvents events) : IHandler<ApproveOrder, Result>
{
    public async Task<Result> HandleAsync(ApproveOrder command, CancellationToken ct)
    {
        var order = await db.Orders.SingleAsync(o => o.Id == command.Id, ct);
        order.Approve();
        await events.PublishAsync(EventTarget.Permission(OrderPermissions.View).Except(EventTarget.Current), "orders.approved", new { order.Id }, ct);
        return Result.Success();
    }
}
```

Clients bekommen es auf den Topics, denen sie ohnehin folgen (`user:{id}`, `tenant:events`, `global:events`, `session:{sid}`). Eine Blazor-Seite abonniert eines davon mit `RealtimeClient.SubscribeAsync` und prüft den `Type`. Wie jede Realtime-Nachricht geht es an alle, die zum Ziel gehören. Sende also IDs und was sich geändert hat, aber keine Daten, die einige davon nicht sehen dürfen.

## Typisierte Events

Gib einem Event-Typ einen stabilen Namen und veröffentliche ihn an ein Ziel. Der Name bleibt gleich, wenn du den Typ umbenennst oder verschiebst. Ohne Attribut gilt der kurze Typname, nie der volle CLR-Name:

```csharp
[EventName("orders.approved")]
public sealed record OrderApproved(Guid OrderId, string Number);   // in den Contracts, mit dem Client geteilt

await events.PublishAsync(EventTarget.Permission(OrderPermissions.View), new OrderApproved(order.Id, order.Number), ct);
```

In Blazor abonniert `RealtimeClient.On<T>` das Event und deserialisiert es für dich. Referenzzählung, Neuverbinden und erneutes Abonnieren funktionieren wie bei `SubscribeAsync`:

```csharp
// ein Event des Servers: auf jedem Topic, auf dem ein Ziel diesen Benutzer erreicht (sein eigenes, tenant:events, global:events, seine Sitzung)
await using var approved = await Realtime.On<OrderApproved>(e => InvokeAsync(() => Snackbar.Add(L["Order {0} approved", e.Number])));

// Änderungen an Entities: OrderDto folgt type:Order (der Name ohne "Dto"), mit wer und wann; skipOwn lässt eigene Änderungen aus
await using var changes = await Realtime.On<EntityChanged<OrderDto>>(c => InvokeAsync(ReloadAsync), skipOwn: true);
await using var one = await Realtime.On<EntityChanged<OrderDto>>(c => c.IsDeleted ? GoBackAsync() : ReloadAsync(), topic: RealtimeTopics.Entity("Order", id));
```

```razor
<RealtimeEvent T="EntityChanged<OrderDto>" OnEvent="ReloadAsync" SkipOwn="true" />
<RealtimeEvent T="OrderApproved" OnEvent="ShowApproved" />
```

`EntityChanged<TDto>` enthält `EntityType`, `EntityId`, `Action`, `ChangedProperties`, `Actor` und `At`, aber nie Werte: Der Client lädt neu, was er sehen darf. Auch `ToastPayload` hat einen Namen (der `ToastNotifier` der Shell nutzt `On<ToastPayload>`). In TypeScript macht `onEvent<T>(realtime, 'orders.approved', targetedTopics(userId, sessionId), handler, { skipActor: userId })` dasselbe.

## Wer, wann, warum

Jeder `RealtimeEnvelope` hat Metadaten, die der Publisher ohne zusätzliche Abfrage füllt: `Id` (eindeutig pro Nachricht), `At` (wann gesendet), `Actor` (`ActorInfo(UserId, Name, ImpersonatorId)`; null für das System) und `CorrelationId` (der Trace der Anfrage). Damit kann eine Komponente Änderungen des eigenen Benutzers ignorieren oder anzeigen, wer eine gemacht hat:

```csharp
_subscription = await Realtime.SubscribeAsync(RealtimeTopics.Type("Order"), envelope =>
    envelope.Actor?.UserId == _me ? Task.CompletedTask : InvokeAsync(ReloadAsync));
```

Ältere Clients ignorieren die neuen Felder. `@coworkee/client` hat Typen dafür (`RealtimeEnvelope.actor`, `Toast`).

## Toasts im Client

`Delivery.Toast` sendet `notification.toast` (`ToastPayload`: Titel, Text, Schweregrad, Link, Argumente, Typ) an das Ziel. Es wird keine Zeile gespeichert und keine Mail verschickt.

`CoworkeeAppShell` (und damit `CoworkeeLayout`) zeigt ihn angemeldeten Benutzern als Snackbar, mit dem Link als Aktion *Öffnen*. Übersetzt wird er wie eine Benachrichtigung: Mit `Arguments` (auch einer leeren Liste) sind Titel und Text englische Texte mit Platzhaltern `{0}`. `options.ShowToasts = false` schaltet das ab. Die App setzt dann `<ToastNotifier />` selbst ein oder behandelt `ToastPayload.Event` im eigenen Code.
