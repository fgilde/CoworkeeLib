# Kommentare, Tags, Bewertungen und Reaktionen

`Coworkee.Social` hängt Kommentare, Tags, Sternebewertungen und Emoji-Reaktionen an jede Entity, angesprochen über Entity-Typ und Id, ähnlich dem CMS-Kit anderer Frameworks. Entity-Typen werden ausdrücklich freigeschaltet: Eine App nennt für jeden dieser Bausteine die Typen, die ihn bekommen.

```csharp
[DependsOn(typeof(CoworkeeSocialModule))]
public sealed class MyAppProductsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeSocial(social => social
            .Comments<Product>("Products", id => $"/products/{id}")
            .Tags<Product>("Products")
            .Ratings<Product>("Products")
            .Reactions<Product>("Products")
            .CommentReactions());
}
```

Registrierst du die Entity-Klasse, bekommen Benutzer nur die Social-Daten der Zeilen, die sie sehen dürfen. Hat der Typ ein [OData-Set](../web/odata.md), sind das die Zeilen, die dieses Set ihnen zeigt (Berechtigung des Sets, Mandant, Soft Delete und jeder Zeilenfilter `IODataEntityFilter<T>` gelten). Ohne Set sind es alle Zeilen des eigenen Mandanten. Bei jeder anderen Zeile antworten Kommentare, Tags, Bewertungen und Reaktionen mit 404, und die Realtime-Topics lassen sich nicht abonnieren. Tag-Zähler und `tags/{entityType}/entities` zählen nur sichtbare Zeilen.

Ohne die Entity-Klasse (`Comments("Products")`) wird jede Id angenommen. Mehrere Module dürfen `AddCoworkeeSocial` aufrufen.

Mit einem optionalen Hook kannst du zusätzlich entscheiden, ob der Benutzer die Social-Daten einer Entity sehen (`Write == false`) oder ändern darf, z. B. für einen Entity-Typ ohne OData-Set:

```csharp
social.Authorize(async (services, access, ct) =>
    access.EntityId is not { } id || await services.GetRequiredService<IProductAccess>().CanSeeAsync(id, ct));
```

## Datenbank

Das Modul bringt die Tabellen `cw.Comments` (mit `Status` und `Properties`), `cw.Tags`, `cw.EntityTags`, `cw.Ratings` und `cw.Reactions` mit. Erzeuge in der App eine Migration, nachdem du das Modul hinzugefügt hast, und nach Updates, die diese Tabellen ändern.

## Kommentare

Kommentare bilden über `ParentId` einen Thread. Mit einem Kommentar werden auch seine Antworten gelöscht. Jede Änderung wird über das Realtime-Topic `comments:{entityType}:{entityId}` (`SocialTopics.Comments`) gesendet, offene Threads laden also live nach. Nutzt die App `Coworkee.Notifications`, bekommen der Ersteller einer auditierten Entity und alle, die vorher kommentiert haben, eine Benachrichtigung. Sie verlinkt den Pfad aus der Registrierung.

### Status, App-Werte und Prüfungen

Ein Kommentar hat einen `Status`: `None`, `Open` (eine Frage oder Anfrage, die auf Antwort wartet) oder `Closed`. Er wird beim Schreiben gesetzt (`CommentRequest.Status`). Benutzer mit `Social.Comments.SetStatus` können ihn später ändern, mit `PUT /api/v1/comments/{id}/status` (`SetCommentStatusCommand`) oder beim Bearbeiten des Kommentars.

`Properties` enthält App-Werte eines Kommentars, etwa eine Referenznummer (höchstens 20, Namen bis 50 und Werte bis 500 Zeichen). Werden sie beim Bearbeiten nicht mitgeschickt, bleiben sie unverändert.

Mit `ValidateComments` prüft eine App Kommentare, bevor sie sich ändern. Die Prüfung bekommt Aktion, Entity, Text, Status und Werte. Gibt sie einen Fehler zurück, ist er die Antwort, und es wird nichts geschrieben:

```csharp
services.AddCoworkeeSocial(social => social
    .Comments<Quotation>("Quotations", id => $"/quotations/{id}")
    .ValidateComments(async (services, comment, ct) =>
        await services.GetRequiredService<AppDbContext>().Quotations.AnyAsync(q => q.Id == comment.EntityId && q.Status == QuoteStatus.Booked, ct)
            ? Error.Conflict("quotations.booked", "Comments cannot be added or changed on a booked quotation.")
            : null));
```

Jedes Hinzufügen, Bearbeiten, Löschen und jede Änderung des Status löst das Domain-Event `CommentChanged(CommentId, EntityType, EntityId, Status, Action)` aus. Es geht über die Outbox, ein `IDomainEventHandler<CommentChanged>` läuft also nach dem Commit, als der Benutzer, der die Änderung gemacht hat, und liest den aktuellen Thread. Damit kannst du zum Beispiel ein Angebot auf *Anfrage* setzen, solange einer seiner Kommentare Open ist, und sonst zurück.

## Tags

Jeder Entity-Typ hat pro Mandant eine eigene Tag-Sammlung. Namen werden ohne Beachtung der Groß-/Kleinschreibung verglichen. Speichern ersetzt die Tags einer Entity. Für Filter liefert `GET /api/v1/tags/{entityType}/entities?tag=red` die Ids der getaggten Entities.

## Bewertungen

Jeder Benutzer kann einer Entity eine Bewertung mit 1 bis 5 Sternen geben; eine zweite ersetzt die erste. Die Zusammenfassung enthält den Durchschnitt, die Anzahl und die eigene Bewertung des Benutzers.

## Reaktionen

Jeder Benutzer kann mehrere Emojis an eine Entity setzen, jedes davon einmal. Wer noch einmal mit demselben Emoji reagiert, entfernt es wieder (höchstens 20 pro Benutzer und Entity). Reaktionen listen die Benutzer pro Emoji auf, die erste Reaktion zuerst, und ändern sich live über das Topic `reactions:{entityType}:{entityId}` (`SocialTopics.Reactions`).

`CommentReactions()` schaltet sie für die Kommentare jedes Entity-Typs mit Kommentaren frei. Der Entity-Typ ist dann `Social.Comment` (`SocialReactions.Comment`) und die Id die des Kommentars. Wer die Kommentare einer Entity sehen oder schreiben darf, darf dort Reaktionen sehen oder setzen, wenn er auch die Berechtigungen für Reaktionen hat. Die Reaktionen werden mit dem Thread geladen, ändern sich live über das Kommentar-Topic des Threads und werden mit ihrem Kommentar gelöscht.

## Im Client

```razor
<CoworkeeRating EntityType="Products" EntityId="product.Id" />
<CoworkeeTags EntityType="Products" EntityId="product.Id" />
<CoworkeeReactions EntityType="Products" EntityId="product.Id" />
<CoworkeeComments EntityType="Products" EntityId="product.Id" />
```

Oder alles, wofür der Server den Typ freigeschaltet hat, in einer Komponente:

```razor
<CoworkeeSocial EntityType="Products" EntityId="product.Id" />
<CoworkeeSocial EntityType="Products" EntityId="product.Id" ShowComments="false" ReadOnly="true" RatingSize="Size.Small" />
```

`CoworkeeSocial` fragt `GET /api/v1/social/{entityType}`, welche Bausteine der Typ hat (`SocialFeaturesDto`, `ISocialApi.GetFeaturesAsync`), und zeigt die, für die der Benutzer die Berechtigung zum Ansehen hat; Änderungen an den Berechtigungen gelten sofort. Bewertung und Reaktionen stehen in einer Zeile, darunter die Tags, dann die Kommentare unter einer Überschrift. Ein Typ ohne Bausteine zeigt nichts.

- `ShowRating`, `ShowReactions`, `ShowTags`, `ShowComments` und `ShowCommentsTitle` blenden Teile aus.
- `ReadOnly`, `RatingSize`, `Emojis`, `NewStatus` und `TagsChanged` werden an die Bausteine übergeben, `Class` und `Style` an den Rahmen.

Eine mit `--social` erzeugte App schaltet ihre Beispielprodukte frei und zeigt `CoworkeeSocial` unter jeder Produktzeile (über den Umschalter vor der Zeile).

Die Komponenten fragen den Server, was der Benutzer darf, und blenden Eingaben sonst aus.

- `CoworkeeReactions` zeigt einen Chip pro Emoji mit Anzahl (die eigenen sind gefüllt), beim Überfahren mit der Maus, wer reagiert hat, und eine Auswahl mit `SocialReactions.Defaults` (👍 ❤️ 😂 🎉 😮 😢; `Emojis` setzt andere). Mit `CommentReactions()` erscheint dieselbe Zeile unter jedem Kommentar.
- `CoworkeeComments` zeigt den Status jedes Kommentars. Benutzer mit `Social.Comments.SetStatus` bekommen ein Status-Menü. Neue Kommentare bekommen den Status `NewStatus` (Standard `None`).
- `ISocialApi` (`SetCommentStatusAsync`, `AddCommentAsync(entityType, entityId, CommentRequest)`, Reaktionen, Tags, Bewertungen) ruft dieselben Endpunkte aus eigenen Komponenten auf.
- `CoworkeeTagCloud` zeigt die Tag-Sammlung und macht aus dem gewählten Tag einen OData-Filter für eine Datentabelle:

```razor
<CoworkeeTagCloud EntityType="Products" @bind-Filter="_tagFilter" @bind-Filter:after="() => _table.ReloadAsync()" />
<CoworkeeDataTable @ref="_table" T="Product" EntitySet="Products" Filter="@_tagFilter" />
```

## Berechtigungen

| Baustein | Ansehen | Erstellen | Moderieren |
|---|---|---|---|
| Kommentare | `Social.Comments.View` | schreiben, eigene bearbeiten und löschen | jeden Kommentar löschen |
| Tags | `Social.Tags.View` | Entities taggen, neue Tags kommen in die Sammlung | Tag aus der Sammlung entfernen |
| Bewertungen | `Social.Ratings.View` | bewerten, eigene Bewertung zurücknehmen | jede Bewertung entfernen |
| Reaktionen | `Social.Reactions.View` | reagieren, eigene Reaktion zurücknehmen | – |

Moderieren schließt Erstellen ein, Erstellen schließt Ansehen ein.

Mit `Social.Comments.SetStatus` (schließt Ansehen ein) darf ein Benutzer den Status jedes Kommentars ändern. Autoren können einen Status nur beim Schreiben eines Kommentars angeben (wie in einem Anfrage-Thread). Jede spätere Änderung braucht `Social.Comments.SetStatus`, auch das Wiederöffnen eines geschlossenen Kommentars, beim Bearbeiten ebenso wie mit `PUT /api/v1/comments/{id}/status`.

## Grenzen

| | |
|---|---|
| Kommentar | Text 4.000 Zeichen; `Properties` höchstens 20, Namen 50 und Werte 500 Zeichen |
| Tags | 50 je Entity, Namen 50 Zeichen |
| Reaktionen | 20 je Benutzer und Entity, ein Emoji 16 Zeichen |
| Entity-Typ | Name 100 Zeichen |

## Personenbezogene Daten

Der Export personenbezogener Daten hat einen Abschnitt `social` mit den Kommentaren, Bewertungen und Reaktionen des Benutzers; das Löschen eines Benutzers entfernt sie.

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/social/{entityType}` | die Bausteine des Typs `{ "comments", "tags", "ratings", "reactions" }` (jeder angemeldete Benutzer) |
| `GET/POST /api/v1/comments/{entityType}/{entityId}` | der Thread / Kommentar mit `{ "text", "parentId", "status", "properties" }` |
| `PUT/DELETE /api/v1/comments/{id}` | den eigenen Kommentar bearbeiten mit `{ "text", "status", "properties" }` / löschen |
| `PUT /api/v1/comments/{id}/status` | den Status setzen mit `{ "status" }` (`Social.Comments.SetStatus`) |
| `GET /api/v1/tags/{entityType}` | Tag-Wolke mit Anzahl |
| `DELETE /api/v1/tags/{entityType}?tag=` | Tag aus der Sammlung entfernen |
| `GET/PUT /api/v1/tags/{entityType}/{entityId}` | Tags einer Entity / ersetzen mit `{ "tags": [...] }` |
| `GET/PUT/DELETE /api/v1/ratings/{entityType}/{entityId}` | Zusammenfassung / bewerten mit `{ "stars" }` / zurücknehmen (`?userId=` für Moderatoren) |
| `GET/POST /api/v1/reactions/{entityType}/{entityId}` | Reaktionen mit den Reagierenden / eigene umschalten mit `{ "emoji" }` |
