# Webhooks

Mit `Coworkee.Webhooks` erfahren andere Systeme, was in deiner App passiert, ohne ständig nachzufragen. Admins eines Mandanten tragen Endpunkte ein; jeder Endpunkt bekommt für die Ereignisse, die er ausgewählt hat, einen signierten `POST`. Ereignisse sind Änderungen an den Entity-Sets, die du freischaltest, Workflow-Übergänge und Ereignisse, die dein eigener Code veröffentlicht.

![Die Webhook-Seite eines Administrators: Endpunkte mit Besitzer, Ereignissen und Zustand, darunter die letzten Zustellungen (MyApp)](../assets/screenshots/webhooks-endpoints-light.webp){ .shot loading=lazy }

Mit der CLI: `coworkee new Shop --webhooks true` (standardmäßig aus; die generierte App sendet Ereignisse aller Entitäten und bietet die Einstellungen an). Von Hand:

```csharp
[DependsOn(typeof(CoworkeeWebhooksModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeWebhooks(webhooks => webhooks
            .AddAllEntities()                 // alle Entity-Sets der App und alle mit AddRealtimeWatch überwachten Sets
            .Exclude<AuditNote>()             // ...außer diesen
            .Event("order.shipped", "An order left the warehouse")
            .WithAdminUI());                  // Reiter Einstellungen: Admins überschreiben die Optionen unten live
    }
}
```

Statt `AddAllEntities()` kannst du die Sets auch einzeln mit `Entity<Product>()` nennen. Das Modul hängt von den Modulen Identity, Background Jobs und OData ab und braucht den Outbox-Prozessor (`AddCoworkeeOutboxProcessing`); all das hat jede generierte App. Es bringt die Tabellen `cw.WebhookSubscriptions` und `cw.WebhookDeliveries` mit; leg nach dem Hinzufügen eine Migration an. `Entity<T>()` lehnt eine Entity ohne Guid-`Id` schon bei der Registrierung ab.

## Ereignisse

| Quelle | Ereignistypen | Daten |
|---|---|---|
| `Entity<T>()` oder `AddAllEntities()`, OData-Sets | `products.created`, `products.updated`, `products.deleted` (Name des Sets in Snake Case) | die Entity so, wie ihr OData-Set sie liefert, gelesen als Besitzer des Endpunkts |
| Mit `AddRealtimeWatch` überwachte Sets (mit `AddAllEntities()` oder `Entity<T>()`) | `shipments.created`, `shipments.updated` | wie oben |
| `IWebhookPublisher.PublishAsync(type, data)` | was du vergibst, z. B. `order.shipped` | `data`, so wie du es übergibst |
| Workflow-Übergänge (mit `Coworkee.Workflows`) | `workflow.transitioned` | der Übergang: Entity-Typ und Id, von, nach, Übergang, Benutzer, Kommentar |
| [Regelalarme](alerts.md) (mit `Coworkee.Alerts`) | `alert.raised`, `alert.cleared` | der Alarm: Regel, Schwere, Entity-Set und Id, Bezeichnung, Werte, Signal; nur für Zeilen, die der Eigentümer liest |
| Benutzer, Gruppen, Rollen und Mandanten (`SystemEntities`, standardmäßig an) | `users.created`, `groups.member_added`, `users.role_added`, `tenants.deleted`, ... | siehe [Systemereignisse](#systemereignisse) |
| Testereignis senden | `webhook.test` | eine kurze Nachricht |

Ein Endpunkt nennt die Ereignisse, die er haben will: genaue Namen, `products.*` für alle Ereignisse eines Sets oder `*` für alles. Das Testereignis kommt immer durch.

Deine eigenen Ereignisse gehen mit der Unit of Work raus, wie alles andere, was ein Command schreibt:

```csharp
internal sealed class ShipOrderHandler(CoworkeeDbContext db, IWebhookPublisher webhooks) : IHandler<ShipOrderCommand, Result>
{
    public async Task<Result> HandleAsync(ShipOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.Set<Order>().SingleAsync(o => o.Id == command.OrderId, cancellationToken);
        order.Ship();
        await webhooks.PublishAsync("order.shipped", new { order.Id, order.Number, order.Carrier }, cancellationToken);
        return Result.Success();
    }
}
```

Außerhalb eines Commands rufst du `SaveChangesAsync` selbst auf. Das Ereignis landet in derselben Transaktion in der Outbox; ein zurückgerollter Command sendet also nichts.

Auch Domain Events anderer Module können zu Webhook-Ereignissen werden, ohne dass sich die Module kennen: `Coworkee:Webhooks:DomainEvents` ordnet dem Typnamen eines Domain Events einen Ereignistyp zu (`WorkflowTransitioned` → `workflow.transitioned`, `AlertRaised` → `alert.raised` und `AlertCleared` → `alert.cleared` sind voreingestellt). Trägt so ein Ereignis `EntityType` und `EntityId` eines OData-Sets, erreicht es nur Besitzer, die diese Entity sehen dürfen. Ein Ereignis, das `IEntityRowEvent` (Coworkee.Domain) implementiert, nennt die Felder der Zeile, deren Werte es zeigt: Besitzer, die nicht alle lesen dürfen, bekommen es ohne diese Werte (`WithoutFieldValues()`), und eines mit `WhenRowIsGone` geht auch hinaus, wenn die Zeile gelöscht wurde, ohne die Werte, an Besitzer, die das Set lesen.

## Alle Entitäten und überwachte Sets

`AddAllEntities()` nimmt jedes Entity-Set, das die Module der App mit `AddODataEntity` registrieren und dessen Entity eine Guid-`Id` hat; die eigenen Sets der Bibliothek (Dateien, Audit-Einträge usw.) bleiben draußen; Benutzer, Gruppen, Rollen und Mandanten kommen als [Systemereignisse](#systemereignisse). `Exclude<T>()` lässt ein Set weg, auch eines, das mit `Entity<T>()` genannt ist. Die Admin-Seite bietet an, was gilt, nach Entität gruppiert.

Sets, die ein anderes System schreibt (Zeilen, die nie durch das `SaveChanges` der App laufen, etwa die Lagerartikel eines ERP), senden ebenfalls Ereignisse, wenn sie mit [`AddRealtimeWatch`](realtime.md#anderungen-an-entities) überwacht werden. Die Webhook-Quelle hängt sich an das, was die Überwachung ohnehin liest, es gibt kein zweites Polling: Jeder Blick findet die Zeilen, deren Änderungsspalte neuer ist als beim letzten, und jede solche Zeile wird zu `updated`; hat die Überwachung ein `CreatedAt`-Datum im Fenster und die Zeile noch nicht gesendet, ist sie `created`. Gelöschte Zeilen erkennt ein überwachtes Set nicht, daher bietet es kein `deleted`. Solange ein aktiver Endpunkt irgendeines Mandanten Ereignisse eines überwachten Sets will, liest die Überwachung es, auch wenn keine Seite ihm folgt (der Schalter der Überwachung schaltet es trotzdem ab). Zeilen eines Sets ohne `TenantId` gehen an jeden Mandanten mit einem Endpunkt dafür; wie immer entscheiden die Rechte des Eigentümers, was gesendet wird. Mehrere Instanzen finden dieselbe Änderung: Die Ereignis-ID entsteht aus Set, Zeile und ihrem Datum, sie wird also einmal geschrieben und zugestellt. Findet ein Blick mehr Zeilen als `MaxEvents`, sendet er sie, solange ein Endpunkt das Set will, in Portionen von `MaxEvents`, die ältesten zuerst (Seiten bekommen wie bisher ein Ereignis für das ganze Set); erst ab 10.000 geänderten Zeilen in einem Blick wird das Fenster als Warnung protokolliert und seine Zeilen gehen nicht hinaus. Eine Zeile eines überwachten Sets, die die App selbst speichert, bleibt der Überwachung überlassen und geht so nicht doppelt hinaus.

Solange ein Endpunkt das Set will, merkt sich die Überwachung ihre Stelle in der Datenbank der App (Tabelle `cw.RealtimeWatchMarks`, nur vorwärts, für alle Instanzen gemeinsam): Nach einem Neustart oder Deployment aller Instanzen macht ihr erster Blick dort weiter, auch Zeilen, die sich dazwischen geändert haben, gehen also hinaus. Sie geht höchstens `CatchUp` zurück (24 Stunden, `watch.CatchUp(...)`); eine ältere Stelle beginnt an dieser Grenze, und das übersprungene Fenster wird als Warnung protokolliert. Ohne die Tabelle (Migration nicht angewendet) bleibt die Stelle im Speicher, und ein Neustart beginnt bei den neuesten Zeilen.

`IRealtimeWatchListener` (Coworkee.Realtime) ist der Haken dafür: Ein Modul, das die geänderten Zeilen will, registriert einen.

## Was ein Endpunkt bekommt

```http
POST /hooks/coworkee HTTP/1.1
content-type: application/json; charset=utf-8
webhook-id: 0199f0c4-6c55-7a1e-9c1a-5a8b3f0e2d11
webhook-timestamp: 1760620800
webhook-signature: v1,K5oZfzN95Z9UVu1EsfQmfVNQhnkZ2pj9o9NDN/H/pI4=

{"id":"0199f0c4-6c55-7a1e-9c1a-5a8b3f0e2d11","type":"products.updated","time":"2026-10-16T13:20:00+00:00","tenant":"0199…","data":{"id":"0199…","name":"Lamp","price":19.9}}
```

`id` ist das Ereignis; es bleibt bei jeder Wiederholung und bei einer erneuten Zustellung gleich, so kann der Empfänger Doppelte verwerfen. `tenant` ist der Mandant.

**Die Daten sind das, was der Besitzer des Endpunkts lesen darf.** Besitzer ist, wer den Endpunkt angelegt hat; wer ihn sonst ändert (mit `Webhooks.ManageAll`), übernimmt ihn nicht, die Daten weiten sich also nicht auf dessen Berechtigungen aus. Ein Entity-Ereignis wird als diese Person über das Entity-Set gelesen: Fehlt ihr die Berechtigung des Sets oder blendet ein Zeilenfilter (`IODataEntityFilter<T>`) die Zeile aus, bekommt der Endpunkt dafür nichts; versteckte Properties des Sets und Response-Filter (`ResponseFilter<T>`) wirken wie in der API, Navigation Properties bleiben weg. Eine hart gelöschte Entity kommt nur mit ihrer Id. Daten aus `PublishAsync` gehen unverändert raus, lass also weg, was nicht jeder Admin lesen darf.

## Filter

Ein Endpunkt kann die geänderten Zeilen, die er bekommt, pro Entity-Set mit den Regeln des [Datenfilter](../features/data-filters.md)-Editors filtern: dieselben Felder (auch über Referenzen, `Brand.Name`), Operatoren, Werteingaben und Zeilenauswahlen. Nur eine Zeile, die passt, wird gesendet. Bei Änderungen entscheidet der Abgleich des Endpunkts:

| Abgleich | Angelegt | Geändert | Gelöscht |
|---|---|---|---|
| *Jede Änderung passender Zeilen* (`NewStateMatches`, Standard) | die neue Zeile passt | die Zeile nach der Änderung passt | die Zeile vor dem Löschen passte |
| *Nur wenn eine Zeile neu passt* (`StartsToMatch`, nur Regeln auf eigene Eigenschaften der Zeile) | die neue Zeile passt | die Zeile passte vorher nicht und passt jetzt | die Zeile vor dem Löschen passte |

Der Dialog zeigt beide als Karten. *Jede Änderung passender Zeilen* hält ein anderes System mit den Zeilen des Filters auf dem gleichen Stand: Bei `Status = Erledigt` wird auch eine spätere Änderung des Kommentars einer erledigten Zeile gesendet. *Nur wenn eine Zeile neu passt* ist ein Auslöser: Er sendet einmal, wenn der Status Erledigt wird, und erst wieder, wenn die Zeile den Filter verlassen hat und zurückkommt (eine Rechnung senden, einen Alarm auslösen); der Empfänger muss den alten Stand also nicht selbst führen. Keiner der beiden sendet eine Änderung, die eine Zeile aus dem Filter nimmt: Ein Empfänger, der eine Kopie führt, erfährt dadurch nicht, dass eine Zeile nicht mehr passt.

Der Filter liest den Stand der Änderung, nicht einen späteren, den die Zeile haben mag, wenn das Ereignis hinausgeht: Filtert ein Endpunkt des Mandanten das Set, trägt die Outbox-Nachricht die Werte der Eigenschaften, die diese Filter nennen, vor und nach der Änderung, und sonst nichts von der Zeile; Sets, die niemand filtert, tragen keine Werte. Ein Wert, der sich nicht als JSON schreiben lässt, fehlt, und ein Filter, der ihn nennt, lässt die Änderung dann für niemanden durch. Verknüpfte Zeilen (`Brand.Name`) werden so gelesen, wie sie sind, wenn das Ereignis hinausgeht; daher lehnt *beginnt zu passen* Regeln auf verknüpfte Zeilen ab, es würde die Änderung der Referenz selbst verpassen. Relative Datumsangaben (*heute*, *in den letzten 7 Tagen*) gelten zum Zeitpunkt der Änderung. Eine Zeile, die eine Überwachung gefunden hat, hat keinen alten Stand: *beginnt zu passen* verhält sich bei ihr wie *neuer Stand passt*.

Eine hart gelöschte Zeile wird im Speicher an ihren letzten Werten geprüft. Die Zeilenfilter und Datenfilter des Eigentümers lassen sich darauf nicht anwenden; solange sie seine Zeilen des Sets einschränken, bekommt ein gefilterter Endpunkt daher keine harten Löschungen davon (weiche Löschungen werden wie immer in der Datenbank geprüft).

**Ein Filter verrät nie mehr, als der Eigentümer lesen darf.** Er wird als Eigentümer des Endpunkts gelesen, mit seinen Berechtigungen, Zeilenfiltern und Datenfiltern, in seinem Mandanten: Eine Zeile, die er nicht lesen kann, kommt nie durch. Eine Regel auf eine Eigenschaft, die er nicht sehen darf (`HideUnless`), wird beim Speichern abgelehnt und lässt nichts durch, falls er die Berechtigung später verliert; der Filter-Editor bietet solche Eigenschaften gar nicht an. Ein Filter, der nicht mehr zum Modell passt, lässt nichts durch, wie ein kaputter Datenfilter.

`WebhookOptions.Filters` (Standard `true`) und die zugehörige Einstellung schalten Filter ab: Der Editor verschwindet, und Filter lassen sich nicht mehr anlegen oder ändern. Gespeicherte Filter gelten weiter, abschalten gibt einem Endpunkt also nie mehr als vorher; eine Änderung eines Endpunkts ohne `filters` behält sie.

```http
POST /api/v1/webhooks
{ "url": "https://erp.example.com/hooks", "events": ["products.*"],
  "filters": { "Products": "{\"kind\":\"group\",\"logic\":\"And\",\"children\":[{\"kind\":\"rule\",\"field\":\"Rate\",\"operator\":\"GreaterThan\",\"value\":\"4\"}]}" },
  "filterMode": "StartsToMatch" }
```

![Der Tab Filter: der Abgleich als zwei Karten, nur wenn eine Zeile neu passt gewählt, Rate mindestens 100 und Barcode oder Description leer, mit dem Filter als Text](../assets/screenshots/webhooks-dialog-filters-light-de.webp){ .shot loading=lazy }

## Systemereignisse

Benutzer, Gruppen, Rollen und Mandanten senden standardmäßig Ereignisse, auch ohne `AddAllEntities()`:

| Ereignistypen | Daten |
|---|---|
| `users.created`, `users.updated`, `users.deleted` | der Benutzer, wie ihn das Set `Users` liefert |
| `groups.created`, `groups.updated`, `groups.deleted` | die Gruppe, wie sie das Set `Groups` liefert (ohne ihre Mitglieder) |
| `roles.created`, `roles.updated`, `roles.deleted` | die Rolle, wie sie das Set `Roles` liefert |
| `tenants.created`, `tenants.updated`, `tenants.deleted` | der Mandant; nur für Endpunkte des Systemmandanten |
| `groups.member_added`, `groups.member_removed` | `{"group": {...}, "user": {...}}` |
| `users.role_added`, `users.role_removed` (eine Rolle, die dem Benutzer selbst vergeben oder entzogen wird) | `{"user": {...}, "role": {...}}` |
| `groups.role_added`, `groups.role_removed` | `{"group": {...}, "role": {...}}` |

```json
{"id":"0199…","type":"groups.member_added","time":"2026-12-08T09:30:00+00:00","tenant":"0199…",
 "data":{"group":{"id":"0199…","name":"Vertrieb","parentId":null,"code":null,"isDefault":false,…},
         "user":{"id":"0199…","userName":"lisa@acme.test","email":"lisa@acme.test","firstName":"Lisa","isActive":true,"lockoutEnd":null,…}}}
```

- **Keine Geheimnisse gehen raus.** Die Daten sind die Spalten des Sets wie bei jedem Entity-Ereignis, ohne das, was das Set verbirgt: Passwort-Hash, Passwort-Verlauf, Security-Stamp, Concurrency-Stamp, die behaltene Sitzung und die normalisierten Namen. Authenticator-Schlüssel, Wiederherstellungscodes und Tokens liegen in eigenen Tabellen und werden nie gelesen.
- **Gelesen als Besitzer.** `users.*` braucht `Users.View`, `groups.*` `Groups.View`, `roles.*` `Roles.View` und ein Mitglieds- oder Rollenereignis die Berechtigungen beider Sets; die Zeilen laufen durch die Zeilenfilter des Besitzers, ein Administrator eines Gruppen-Teilbaums erfährt also nur von den Benutzern und Gruppen, die er erreicht. Die Ereignisauswahl bietet nur die Systemereignisse an, die der Benutzer bekommen kann.
- **Mandanten gehören dem Host.** Das Set `Tenants` (Features-Modul, `Features.Tenants`) wird nur im Systemmandanten gelesen. Seine Ereignisse gehen an die Endpunkte des Systemmandanten, wer auch immer den Mandanten gespeichert hat; keinem anderen Mandanten werden sie angeboten oder geschickt.
- **Pro Mandant.** Ereignisse von Benutzern, Gruppen und Rollen gehen nur an Endpunkte des Mandanten, zu dem sie gehören, und werden dort durch die Filter des Mandanten gelesen: Ein Mandant erfährt nie von den Benutzern eines anderen.
- Eine Änderung, die nichts von dem ändert, was das Ereignis zeigt (ein bei der Anmeldung erneuerter Security-Stamp, nur die Audit-Spalten, eine Anmeldung oder ein Fehlversuch: `lastLoginAt`, `accessFailedCount`), ist kein Ereignis. Ein gesperrter, entsperrter oder deaktivierter Benutzer ist `users.updated`.
- Ein Mitglieds- oder Rollenereignis braucht beide Zeilen: Wird ein Benutzer oder eine Gruppe samt Mitgliedschaften gelöscht, geht nur `users.deleted` oder `groups.deleted` raus.
- Filter wirken auf diese Sets wie auf andere; Mitglieds- und Rollenereignisse laufen durch den Filter ihres ersten Sets (die Gruppe bei `groups.member_added`) in seinem aktuellen Zustand.

Abschalten:

```csharp
context.Services.AddCoworkeeWebhooks(webhooks =>
{
    webhooks.AddAllEntities()
        .Exclude<User>();          // kein users.*, keine Mitgliedsereignisse und keine Rollen an Benutzer; Gruppen, Rollen und Mandanten bleiben
    // webhooks.SystemEntities = false;  // keines davon
});
```

`SystemEntities` ist auch ein Schlüssel von `Coworkee:Webhooks` (`"SystemEntities": false`). Endpunkte, die jedes Ereignis wollen (`*`), bekommen die Systemereignisse mit.

![Der Tab Ereignisse: die Entitäten der App, darunter unter System Gruppen, Rollen, Mandanten und Benutzer mit lesbaren Namen wie Member added to group und Role given to user (englische Oberfläche)](../assets/screenshots/webhooks-dialog-system-events-light.webp){ .shot loading=lazy }

## Die Admin-Seite

*Administration → System → Webhooks* (`/cw/admin/webhooks`, Berechtigung `Webhooks.Manage`) zeigt die Endpunkte mit ihrem Zustand und die letzten Zustellungen.

**Wer welche Endpunkte sieht.** `Webhooks.Manage` gilt für die eigenen Endpunkte: Liste, Zustellungen, Secret, Testereignisse, erneutes Zustellen, Ändern und Löschen umfassen nur die Endpunkte, die der Benutzer angelegt hat. Ein fremder Endpunkt wird nicht gefunden (404), seine Zustellungen erscheinen nicht. Ein Benutzer, der nur die Zeilen seiner Gruppe lesen darf, kann also `Webhooks.Manage` bekommen: Seine Endpunkte erhalten nur diese Zeilen, und was an andere Endpunkte ging, sieht er nie. `Webhooks.ManageAll` (schließt `Webhooks.Manage` ein, die Administratoren des Mandanten haben es über die Admin-Rolle) umfasst alle Endpunkte des Mandanten; die Liste hat dann die Spalte *Besitzer*.

![Dieselbe Seite für Grace, die nur Webhooks.Manage hat: ihr eigener Endpunkt, keine Besitzer-Spalte, keine Einstellungen](../assets/screenshots/webhooks-own-endpoints-light.webp){ .shot loading=lazy }

Die Seite:

- **Endpunkt hinzufügen** und der Stift öffnen den Endpunkt-Dialog mit seinen Reitern:
    - *Endpunkt*: Adresse, Beschreibung (höchstens 500 Zeichen) und *Aktiv*.
    - *Ereignisse*: *Jedes Ereignis* (`*`) oder die Ereignisse nach Entität gruppiert unter dem Titel des Sets ([sein Anzeigename, sonst sein Name in Worten](pdf.md#werte-und-namen), `WebhookEventTypeDto.SetTitle`), mit Suche, einem Kästchen für alle Ereignisse einer Entität (gespeichert als `products.*`, so kommen spätere Aktionen mit) und Chips für created, updated und deleted; überwachte Sets tragen die Marke *überwacht*. Darunter, unter *System*, Benutzer, Gruppen, Rollen und Mandanten mit lesbaren Namen (*Benutzer angelegt*, *Mitglied zur Gruppe hinzugefügt*, *Rolle an Benutzer vergeben*). Domänenereignisse (`workflow.transitioned`) und die eigenen Ereignisse der App haben eigene Gruppen.
    - *Filter* (solange Filter an sind): der Abgleich und ein Filter pro gewählter Entität, siehe [Filter](#filter).
    - *Secret* (gespeicherte Endpunkte): *Secret anzeigen* und *Secret erneuern*.
    - *Testen* (gespeicherte Endpunkte): sendet `webhook.test` und zeigt Status, Dauer, Anfrage (Signatur maskiert) und Antwort des ersten Versuchs.
    - *So prüfen Sie die Signatur*: die drei Header, warum jede Zustellung eine andere Signatur hat, und die Beispiele unten.

    Das Signaturgeheimnis eines neuen Endpunkts wird erzeugt und einmal angezeigt; *Secret anzeigen* zeigt es später wieder.
- **Secret erneuern** erzeugt ein neues Geheimnis und zeigt es einmal an. Für `SecretGracePeriod` (24 Stunden) trägt jede Zustellung zwei Signaturen, eine mit dem neuen und eine mit dem alten Geheimnis, so kann der Empfänger umstellen, ohne eine Zustellung zu verlieren; die Liste zeigt, bis wann.
- **Testereignis senden** reiht eine `webhook.test`-Zustellung für den Endpunkt ein, auch wenn er abgeschaltet ist.
- **Zustellungen** zeigt Zeit, Ereignis, Endpunkt, Status mit HTTP-Code und Versuche; eine Zeile klappt Anfrage und Antwort des letzten Versuchs auf. **Erneut zustellen** schickt denselben Body noch einmal als neue Zustellung.
- **Einstellungen** (mit `WithAdminUI()`, für Inhaber von `Settings.Manage` im System-Mandanten), siehe [Einstellungen](#einstellungen).

Die Liste der Endpunkte aktualisiert sich live, wenn jemand anderes einen ändert.

Geheimnis, Bodies von Anfrage und Antwort und die Endpunkte bleiben außerhalb der KI-Tools und des MCP-Servers. Solange jemand als anderer Benutzer angemeldet ist, werden Anlegen und Ändern von Endpunkten abgelehnt (`auth.impersonating`).

Der [Export personenbezogener Daten](../security/privacy.md) hat einen Abschnitt `webhooks` mit den Endpunkten, die der Benutzer angelegt hat. Das Löschen des Benutzers behält sie, abgeschaltet und im Besitz des Platzhalters für gelöschte Benutzer, da Zustellungen nach seinen Berechtigungen geformt wurden; erneutes Speichern macht den Administrator zum Eigentümer und schaltet den Endpunkt wieder ein.

![Der Tab Ereignisse: Entitäten mit Chips für created, updated und deleted, die Domain-Ereignisse in einer eigenen Gruppe](../assets/screenshots/webhooks-dialog-events-light.webp){ .shot loading=lazy }

![Der Tab Test: HTTP 200 vom Capture-Listener von Midway, die Anfrage mit maskierter Signatur und die Antwort](../assets/screenshots/webhooks-dialog-test-light.webp){ .shot loading=lazy }

![Zustellungen mit geöffneter Anfrage: Header, maskierte Signatur und der Body von products.created, dunkel (Midnight)](../assets/screenshots/webhooks-delivery-dark.webp){ .shot loading=lazy }

## Zustellung

Zustellungen laufen über die Outbox und die Background Jobs; ein Absturz zwischen Speichern und Senden verliert also nichts. Jeder Versuch wartet höchstens `Timeout` auf eine Antwort; jeder 2xx-Status gilt als zugestellt. Weiterleitungen werden nicht verfolgt.

Ein fehlgeschlagener Versuch wird mit exponentiellem Backoff wiederholt: 30 s, 1 min, 2 min, 4 min, 8 min (ab `FirstRetryDelay` jeweils doppelt so lang, gedeckelt bei `MaxRetryDelay`), insgesamt `MaxAttempts` (sechs) Versuche. Ist eine Zustellung endgültig gescheitert, zählt der Endpunkt mit; nach `DisableAfterFailures` gescheiterten Zustellungen in Folge wird er abgeschaltet, und sein Besitzer sowie die Inhaber der Administratorrolle des Mandanten bekommen die Benachrichtigung `webhooks.disabled` (mit `Coworkee.Notifications` in der App; ohne das Modul wird das Abschalten nur geloggt). Eine erfolgreiche Zustellung setzt den Zähler zurück, das Wiedereinschalten auch.

Das Protokoll behält die Anfrage mit ihren Headern (die Signatur maskiert als `v1,***`) und die Antwort, beide nach `LogBodyLimit` Zeichen gekürzt, für `LogRetentionDays` Tage: Der Job `coworkee-webhooks-log-cleanup` (täglich um 03:17) löscht ältere Zustellungen, `0` behält sie. Mit dem Modul [Aufbewahrung](retention.md) tut dieser Job nichts, und die Einstellung `Retention.webhook-deliveries.Days` entscheidet (Standard `LogRetentionDays`); die Admin-Seite *Aufbewahrung* ändert sie oder löscht sofort.

## Schutz vor SSRF

Endpunkte dürfen nicht in dein eigenes Netz greifen:

- nur `https` und Port 443, weitere Ports über `AllowedPorts`;
- kein Benutzername und kein Passwort in der Adresse;
- der Hostname wird beim Senden aufgelöst und die Verbindung geht nur an öffentliche Adressen; Loopback, private Netze (10/8, 172.16/12, 192.168/16, fc00::/7), Link-Local (169.254/16 mit den Metadaten-Diensten der Clouds, fe80::/10), Carrier-Grade-NAT, Multicast und reservierte Bereiche werden abgelehnt, auch hinter IPv4-gemappten, NAT64- und 6to4-Adressen; eine DNS-Antwort kann sich zwischen Prüfung und Verbindung nicht ändern;
- Adressen, die schon wörtlich Loopback oder privat sind, werden bereits beim Speichern abgelehnt;
- solange die Dienste über [Midway](../hosting/midway.md) senden (Einstellung *Ausgehende Aufrufe über Midway leiten*), wird das Ziel wie oben geprüft und die Verbindung geht zu genau dem Forward-Proxy von Midway, nirgendwohin sonst.

## Konfiguration

`Coworkee:Webhooks` in den appsettings oder der Umgebung:

| Schlüssel | Standard | |
|---|---|---|
| `RequireHttps` | `true` | `false` nur für lokale Tests |
| `AllowPrivateNetworks` | `false` | lässt Endpunkte Loopback und private Netze erreichen, für Tests und geschlossene Netze |
| `AllowedPorts` | `[]` | Ports außer 443 (und 80 ohne `RequireHttps`) |
| `Timeout` | `00:00:10` | pro Versuch |
| `MaxAttempts` | `6` | Versuche pro Zustellung, der erste mitgezählt |
| `FirstRetryDelay`, `MaxRetryDelay` | `00:00:30`, `06:00:00` | Backoff |
| `DisableAfterFailures` | `5` | gescheiterte Zustellungen in Folge, bevor der Endpunkt abgeschaltet wird |
| `LogBodyLimit` | `4096` | Zeichen von Anfrage und Antwort im Protokoll |
| `LogRetentionDays` | `30` | ein täglicher Job löscht ältere Zustellungen (`0` behält sie); mit [Aufbewahrung](retention.md) der Standard von `Retention.webhook-deliveries.Days` |
| `SecretGracePeriod` | `24:00:00` | wie lange das alte Geheimnis nach *Secret erneuern* neben dem neuen signiert |
| `DomainEvents` | `{ "WorkflowTransitioned": "workflow.transitioned", "AlertRaised": "alert.raised", "AlertCleared": "alert.cleared" }` | Domain Events anderer Module, die zu Webhook-Ereignissen werden |
| `Filters` | `true` | Endpunkte dürfen Filter anlegen und ändern; aus gelten gespeicherte Filter weiter |
| `SystemEntities` | `true` | Benutzer, Gruppen, Rollen und Mandanten senden Ereignisse, siehe [Systemereignisse](#systemereignisse); `Exclude<User>()` lässt eines davon weg |
| `TrustedUrls` | `[]` | Adressen der eigenen Tools des Systems: ein Endpunkt darunter (gleiches Schema, Host und Port, Pfad darunter) ist von den Regeln für https, Ports und private Netze ausgenommen und wird mit dem privaten Client gesendet. Der AppHost trägt dort die Webhook-Adresse seines n8n ein, nur im lokalen Lauf (nie im Deployment), und mit [Midway](../hosting/midway.md) die Adresse seines Capture-Listeners (`Coworkee:Midway:CaptureUrl`, vom Webhook-Modul selbst ergänzt, auch im Deployment); sie gilt für diese Adresse in jeder Organisation |
| `Provisioned:{name}` | | Endpunkte, die die Migrationen in der System-Organisation halten: `Url`, `Events`, `Secret`, `Owner` (ein Benutzername dort; die Ereignisse tragen, was er lesen darf), `Description` (Standard `{name} (provisioned)`). Über Beschreibung oder Adresse ohne Port wiedergefunden und aktualisiert, Duplikate entfernt; von einem Admin abgeschaltet bleiben sie aus. `SendWebhooksToN8n` des AppHosts setzt sie |

Tests, die an einen lokalen Empfänger senden, setzen `RequireHttps=false`, `AllowPrivateNetworks=true` und den Port des Empfängers in `AllowedPorts`.

## Testen mit Midway

Mit [Midway](../hosting/midway.md) im AppHost (`options.UseMidway()`) bietet der Endpunkt-Dialog unter dem Adressfeld seinen Capture-Listener an: **An Midway senden** trägt `{Capture-Listener}/webhooks` ein. Der Listener beantwortet jede Zustellung mit `200 {"ok":true}`, und Midway zeigt sie mit Headern, Signatur und Inhalt, ohne eigenen Empfänger; mit den Regeln von Midway wird er langsam oder scheitert, um die Wiederholungen auszuprobieren. Nur genau diese Adresse von Midway kommt durch den Netzwerkschutz (siehe `TrustedUrls`), seine API und sein Forward-Proxy nicht.

Um auch die Zustellungen an die echten Empfänger zu sehen, schalten Sie *Ausgehende Aufrufe über Midway leiten* ein: Jede Zustellung erscheint dann auf dem Weg hinaus in Midway, auch HTTPS, und das Zustellungsprotokoll der Webhook-Seite bleibt, wie es ist.

![Ein neuer Endpunkt: Send to Midway unter dem Adressfeld](../assets/screenshots/webhooks-dialog-midway-light.webp){ .shot loading=lazy }

## Einstellungen

`WithAdminUI()` bringt die Einstellungsgruppe `Webhooks` und den Reiter *Einstellungen* auf der Webhook-Seite. Jeder Wert oben ist dort eine globale Einstellung (`WebhookSettingNames`), in den Abschnitten *Netzwerkschutz*, *Zustellung*, *Protokoll und Secrets* und *Filter*; Zeiten sind Sekunden, Ports eine Liste wie `8443, 50000-60000`. Die Werte im Code und in `Coworkee:Webhooks` sind die Standardwerte: Eine Einstellung speichert nur, was abweicht, und *Zurück zum Standardwert* (pro Einstellung oder für alle) entfernt es. Änderungen werden wie jede Einstellung auditiert.

Eine gespeicherte Einstellung gilt sofort auf jeder Instanz: Der Webhook-Code liest die Optionen pro Anfrage, Job und Relay über den Einstellungs-Cache, den ein Speichern auf jeder Instanz leert (mit Redis sofort, ohne innerhalb einer Minute). Offene Einstellungsseiten anderer Admins laden neu. Zustellungen prüfen die Adresse gegen die Werte, die in dem Moment gelten; wer `RequireHttps` einschaltet, stoppt also Zustellungen an gespeicherte `http`-Endpunkte.

Auch der Netzwerkschutz (`RequireHttps`, `AllowPrivateNetworks`, `AllowedPorts`) lässt sich ändern; sein Abschnitt warnt davor, und ein Hinweis bleibt stehen, solange einer davon schwächer ist als der sichere Wert. `DomainEvents` sowie die Ereignisse und Entitäten aus dem Code sind keine Einstellungen. `LogRetentionDays` ist nur in der Code-Konfiguration der Standard von `Retention.webhook-deliveries.Days`.

![Der Tab Einstellungen: Netzwerkschutz mit Warnung, Zustellung, Log und Secrets, Filter, dunkel](../assets/screenshots/webhooks-settings-dark.webp){ .shot loading=lazy }

## Die Signatur prüfen

Die Signatur folgt der Spezifikation [Standard Webhooks](https://www.standardwebhooks.com/), deren Bibliotheken für viele Sprachen also direkt passen. **Jede Zustellung hat eine andere Signatur**, auch zwei Zustellungen desselben Ereignisses: Signiert werden auch die Ereignis-ID und der Zeitstempel des Versuchs, ein erneuter Versuch oder eine erneute Zustellung wird also neu signiert. Berechne die Signatur pro Anfrage und vergleiche sie nie mit einer, die du früher gesehen hast. Der Reiter *So prüfen Sie die Signatur* des Endpunkt-Dialogs zeigt dieselben Beispiele. Signiert wird `{webhook-id}.{webhook-timestamp}.{roher Body}`, der Schlüssel ist der Base64-Teil des `whsec_…`-Geheimnisses, der Algorithmus HMAC-SHA256, und der Header enthält `v1,{Base64-Signatur}` (mehrere, durch Leerzeichen getrennt, während ein Geheimnis wechselt). Prüf den **rohen** Body, bevor du ihn parst, vergleich in konstanter Zeit und lehn alte Zeitstempel ab (fünf Minuten sind üblich).

=== "C#"

    Mit dem Paket erledigt `WebhookSignature.Verify` alles:

    ```csharp
    app.MapPost("/hooks/coworkee", async (HttpRequest request, IConfiguration configuration) =>
    {
        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync();
        var headers = request.Headers;
        var valid = WebhookSignature.Verify(configuration["Coworkee:WebhookSecret"]!, headers["webhook-id"]!, headers["webhook-timestamp"]!, body,
            headers["webhook-signature"]!, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
        return valid ? Results.Ok() : Results.Unauthorized();
    });
    ```

    Ohne das Paket:

    ```csharp
    static bool Verify(string secret, string id, string timestamp, string body, string signatures)
    {
        if (!long.TryParse(timestamp, out var seconds) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - seconds) > 300)
        {
            return false;
        }

        var key = secret.StartsWith("whsec_") ? Convert.FromBase64String(secret[6..]) : Encoding.UTF8.GetBytes(secret);
        var expected = Encoding.ASCII.GetBytes("v1," + Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{body}"))));
        return signatures.Split(' ').Any(s => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(s), expected));
    }
    ```

=== "Node"

    ```js
    import crypto from 'node:crypto';
    import express from 'express';

    function verify(secret, headers, rawBody, toleranceSeconds = 300) {
      const id = headers['webhook-id'], timestamp = headers['webhook-timestamp'], signatures = headers['webhook-signature'] ?? '';
      if (Math.abs(Date.now() / 1000 - Number(timestamp)) > toleranceSeconds) return false;
      const key = secret.startsWith('whsec_') ? Buffer.from(secret.slice(6), 'base64') : Buffer.from(secret);
      const expected = Buffer.from('v1,' + crypto.createHmac('sha256', key).update(`${id}.${timestamp}.`).update(rawBody).digest('base64'));
      return signatures.split(' ').some(s => s.length === expected.length && crypto.timingSafeEqual(Buffer.from(s), expected));
    }

    const app = express();
    app.post('/hooks/coworkee', express.raw({ type: 'application/json' }), (req, res) => {
      if (!verify(process.env.COWORKEE_WEBHOOK_SECRET, req.headers, req.body)) return res.sendStatus(401);
      const event = JSON.parse(req.body);
      console.log(event.type, event.data);
      res.sendStatus(204);
    });
    ```

=== "Python"

    ```python
    import base64, hashlib, hmac, os, time
    from flask import Flask, request, abort

    SECRET = os.environ["COWORKEE_WEBHOOK_SECRET"]

    def verify(secret: str, headers, body: bytes, tolerance: int = 300) -> bool:
        msg_id, timestamp = headers["webhook-id"], headers["webhook-timestamp"]
        if abs(time.time() - int(timestamp)) > tolerance:
            return False
        key = base64.b64decode(secret[6:]) if secret.startswith("whsec_") else secret.encode()
        digest = hmac.new(key, f"{msg_id}.{timestamp}.".encode() + body, hashlib.sha256).digest()
        expected = "v1," + base64.b64encode(digest).decode()
        return any(hmac.compare_digest(expected, s) for s in headers.get("webhook-signature", "").split())

    app = Flask(__name__)

    @app.post("/hooks/coworkee")
    def coworkee():
        if not verify(SECRET, request.headers, request.get_data()):
            abort(401)
        event = request.get_json()
        print(event["type"], event["data"])
        return "", 204
    ```

## n8n und Zapier

**n8n neben der App**: `options.UseN8n()` startet n8n im AppHost, angemeldet über den Auth-Server, mit dem API-Schlüssel der App als Zugangsdaten; `options.SendWebhooksToN8n("orders", "order.shipped")` legt, solange der AppHost läuft, einen Endpunkt zum Webhook `/webhook/orders` von n8n an, dessen Geheimnis n8n als `$env.APP_WEBHOOK_SECRET` liest, und der Beispiel-Workflow der Vorlage prüft und verarbeitet `products.created` von Anfang bis Ende. Siehe [n8n](../hosting/n8n.md).

**n8n woanders**: Leg einen *Webhook*-Knoten mit der Methode `POST` an und schalte in seinen Optionen *Raw Body* ein. Seine Production-URL trägst du als Adresse des Endpunkts ein (n8n muss über https erreichbar sein). Ein *Code*-Knoten prüft die Signatur, bevor der Workflow weiterläuft; erlaube das Modul mit `NODE_FUNCTION_ALLOW_BUILTIN=crypto` (das n8n des AppHosts hat es):

```js
const crypto = require('crypto');
const secret = $env.COWORKEE_WEBHOOK_SECRET;
const headers = $input.first().json.headers;
const body = (await this.helpers.getBinaryDataBuffer(0, 'data')).toString('utf8');
const key = Buffer.from(secret.slice(6), 'base64');
const expected = 'v1,' + crypto.createHmac('sha256', key).update(`${headers['webhook-id']}.${headers['webhook-timestamp']}.${body}`).digest('base64');
if (!headers['webhook-signature'].split(' ').includes(expected)) throw new Error('Invalid signature');
return [{ json: JSON.parse(body) }];
```

Ein *IF*-Knoten auf `{{$json.type}}` schickt danach `products.created` in die eine und `order.shipped` in die andere Richtung.

**Zapier**: Nimm den Trigger *Webhooks by Zapier → Catch Raw Hook* und trag seine URL als Adresse ein. Raw Hooks behalten den Body so, wie er gesendet wurde, und reichen die Header durch. Füg *Code by Zapier → Run JavaScript* hinzu, gib den rohen Body und die drei `webhook-*`-Header als Input Data hinein und prüf dort wie im Node-Beispiel; wirf einen Fehler, wenn die Signatur nicht passt, dann hält der Zap an. Danach parst du den Body und nutzt `type` und `data` in den folgenden Schritten. Mit *Testereignis senden* auf der Admin-Seite bekommst du ein erstes Beispiel in den Zap-Editor.

## Endpunkte der API

| Endpunkt | |
|---|---|
| `GET /api/v1/webhooks` | Endpunkte des Mandanten |
| `POST /api/v1/webhooks` | anlegen mit `{ "url", "events", "description", "isActive", "secret"?, "filters"?, "filterMode"? }`, antwortet mit dem Geheimnis |
| `PUT/DELETE /api/v1/webhooks/{id}` | ändern (ein `secret` ersetzt es sofort, ohne Übergangsfrist; ohne `filters` bleiben die gespeicherten Filter, `{}` entfernt sie) / mit seinen Zustellungen löschen |
| `GET /api/v1/webhooks/{id}/secret` | das Signaturgeheimnis |
| `POST /api/v1/webhooks/{id}/rotate-secret` | ein neues Geheimnis, einmal in der Antwort; das alte signiert für `SecretGracePeriod` daneben (`previousSecretUntil` in der Liste) |
| `POST /api/v1/webhooks/{id}/test` | ein Testereignis einreihen, antwortet mit der ID seiner Zustellung |
| `GET /api/v1/webhooks/event-types` | bekannte Ereignistypen mit `kind` (`Entity`, `App`, `Domain`), `entitySet`, `action` und `watched` |
| `GET /api/v1/webhooks/info` | `{ "filters", "settings", "midwayCaptureUrl", "allEndpoints" }`: Filter erlaubt, Einstellungen angeboten, Capture-Adresse von Midway, der Aufrufer sieht alle Endpunkte |
| `GET /api/v1/webhooks/fields/{entitySet}?path=` | die Eigenschaften, die ein Filter auf dem Set nennen darf, ohne die, die der Aufrufer nicht lesen darf |
| `GET /api/v1/webhooks/deliveries?subscriptionId=&take=` | die letzten Zustellungen (`take` 1 bis 200, Standard 50) |
| `GET /api/v1/webhooks/deliveries/{id}` | eine Zustellung (der Endpunkt-Dialog verfolgt damit die Testzustellung) |
| `POST /api/v1/webhooks/deliveries/{id}/redeliver` | eine Zustellung noch einmal senden |

Alle brauchen `Webhooks.Manage` und erreichen nur die eigenen Endpunkte des Aufrufers und deren Zustellungen; mit `Webhooks.ManageAll` alle Endpunkte des Mandanten (die Liste trägt dann `ownerId` und `owner`). Ein eigenes `secret` ist ein `whsec_…`-Geheimnis oder mindestens 16 Zeichen lang.
