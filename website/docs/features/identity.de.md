---
title: "Identity und Berechtigungen für ASP.NET Core"
description: "Benutzer, Rollen, Gruppen und Berechtigungen bis auf einzelne Ressourcen, ein OpenIddict-Auth-Server mit BFF, Keycloak oder jeder OIDC-Anbieter, API-Schlüssel."
---

# Identity und Sicherheit

Die Anmeldung läuft auf einem eigenen Host, einem OpenID-Connect-Server auf Basis von OpenIddict. Der Web-Host arbeitet als Backend for Frontend: Er wickelt den Code-Flow mit PKCE ab, hält die Tokens in einer serverseitigen Sitzung und gibt dem Browser nur ein Cookie. Die API prüft Bearer-Tokens. Ein Access-Token bekommt der Browser nie zu sehen.

Mandant, Administrator und Rollen einer neuen Installation legt entweder der Migrationsdienst per Seed an (so macht es das Template), oder du gibst sie beim ersten Start in einem Einrichtungsassistenten ein (so macht es Sharemee).

![Rollenseite: Name und Beschreibung direkt bearbeitbar, darunter die Berechtigungsmatrix nach Modulen gruppiert](../assets/screenshots/role-permissions.webp){ .shot loading=lazy }

## Wer was darf

Berechtigungen sind Strings, die die Module festlegen. Vergeben werden sie an Rollen, Gruppen oder einen einzelnen Benutzer, und der Rolleneditor zeigt sie als Matrix mit einem Schalter pro Gruppe. Ein Request gibt mit `[RequiresPermission]` an, was er braucht, und der Dispatcher prüft das, bevor der Handler läuft.

Du kannst eine Berechtigung auch für eine einzelne Ressource vergeben, etwa einen Ordner. Sie vererbt sich dann entlang einer Hierarchie, die du mit `IResourceHierarchy` beschreibst. Blazor-Seiten blenden Schaltflächen und Menüeinträge aus, die der Benutzer nicht nutzen darf, aber das ist nur Kosmetik. Geprüft wird immer auf dem Server.

Berechtigungen können auch aus Daten kommen. `services.AddComputedPermission(...)` vergibt eine, solange eine eigene Prüfung zutrifft (der Benutzer leitet etwa ein Team), und sie zählt überall, wo auch eine Vergabe über eine Rolle zählt ([berechnete Berechtigungen](../security/permissions.md#berechnete-berechtigungen)).

`IPermissionChecker.UsersGrantedAsync` und `GET /api/v1/identity/users/granted` listen auf, wer eine Berechtigung über Rollen, direkt oder über Gruppen hat ([wer eine Berechtigung hat](../security/permissions.md#wer-eine-berechtigung-hat)). `ISystemDispatcher` führt einen Request als System mit genau den Berechtigungen aus, die du nennst ([als System handeln](../security/permissions.md#als-system-handeln)).

Auf der Seite eines Benutzers bearbeiten Administratoren alles, von der E-Mail-Adresse bis zur Sperre und zum Zurücksetzen der Zwei-Schritt-Verifizierung. Benutzerverwalter ohne Administratorrolle können nur Benutzer bearbeiten, die keine Berechtigung haben, die ihnen selbst fehlt, und nie einen Administrator. Weitergeben können sie nur Berechtigungen, die sie haben ([andere Konten](../security/permissions.md#andere-konten-und-berechtigungen-weitergeben)).

*Überall abmelden* und *Sperren* wirken sofort. Tokens enthalten einen Hash des Security Stamps, den die API bei jedem Request vergleicht, und mit Redis erfahren es die anderen Instanzen ohne Verzögerung. Offene Tabs der beendeten Sitzungen werden über Realtime benachrichtigt (`SessionRevoked`) und melden sich sofort ab. Ihr eigenes Passwort ändern Benutzer auf der Kontoseite oder mit `PUT /api/v1/identity/me/password`. Ihre anderen Sitzungen enden, die aufrufende bleibt ([überall abmelden](../security/clients.md#uberall-abmelden-und-sperren)).

Jede Anmeldung ist eine [Sitzung](../security/clients.md#sitzungen). *Administration › Überwachung › Sitzungen* listet auf, wer wo angemeldet ist (Gerät, Browser, IP-Adresse, App, letzte Aktivität, die Zahl je Benutzer), und du kannst dort eine Sitzung oder alle Sitzungen eines Benutzers beenden. Die Benutzerseite zeigt die Sitzungen dieses Benutzers, und Benutzer können ihre anderen Sitzungen auf der Kontoseite beenden. Der Browser einer beendeten Sitzung wird sofort abgemeldet.

Die Einstellung *Sitzungen pro Benutzer* (Standard unbegrenzt) und das eigene Limit eines Benutzers bestimmen, wie viele Sitzungen er haben darf. Eine Anmeldung über dem Limit beendet die ältesten Sitzungen oder wird abgelehnt.

## Benutzerverwaltung

*Administration › Benutzer* listet die Konten auf. Das Menü am Ende einer Zeile enthält alles, was du mit diesem Benutzer tun kannst. Jeder Eintrag erscheint nur, wenn du die Berechtigung dafür hast.

- *Rollen…*, *Gruppen…*, *Berechtigungen…* und *Sitzungen…* öffnen den passenden Teil der Benutzerseite in einem Seitenblatt mit einem Titel wie *Rollen von Bob*, wo du sofort bearbeiten kannst.
- *Link zum Zurücksetzen des Passworts senden*, *Überall abmelden*, *Sperren* oder *Entsperren*, *Anmelden als* und *Benutzer löschen* wirken auf das Konto.

Die Rollenspalte zeigt die Rollen; ändern kannst du sie über *Rollen…*.

*Importieren* (mit `Identity.Users.Manage`) legt Benutzer aus einer CSV-, Excel- oder JSON-Datei mit ihren Gruppen und Rollen an oder ändert sie, nach denselben Regeln wie *Neuer Benutzer*. Passwörter werden nicht importiert; neue Benutzer bekommen die Einladungsmail. Siehe [Benutzer importieren](../web/import-export.md#benutzer).

![Ein Benutzerimport ohne Mailserver: zwei neue Benutzer, der Hinweis, dass sie keine Einladung bekommen, und *Import rückgängig*, dunkel (Code) (englische Oberfläche)](../assets/screenshots/import-users-result-dark.webp){ .shot loading=lazy }

In *Neuer Benutzer* (mit `Identity.Groups.ManageMembers`) wählst du die Gruppen in einer durchsuchbaren Gruppenauswahl. Das Feld öffnet den Gruppenbaum mit Suche. Der Baum lädt nach, funktioniert also auch mit Tausenden Gruppen. Die gewählten Gruppen stehen darunter als Chips, und das Schließen eines Chips entfernt nur diese Gruppe. Dasselbe `GroupPickerField` kannst du als Komponente in deiner App verwenden:

```razor
<GroupPickerField Label="Gruppen" @bind-Value="groupIds" ShowIncludeSubgroups="true" Max="100" />
```

`Value` ist ein `IEnumerable<Guid>` (deklariere `groupIds` entsprechend). Im nachladenden Baum zeigen die Chips die Gruppen, die in dieser Sitzung angehakt wurden. Mit einbezogene Untergruppen und vorgegebene Ids ohne bekannten Namen zählen in der Zusammenfassung und für `Max`, bekommen aber keinen Chip.

Mit `Nodes` gibst du dem Feld eine feste Menge Gruppen statt des nachladenden Baums. Sind mehr als `Max` Gruppen gewählt, zeigt es einen Fehler (`HasError`) und macht ein umgebendes `MudForm` (einen MudEx-Bearbeitungsdialog) ungültig, das Formular lässt sich dann nicht speichern.

Die Seite des Benutzers hat oben den Status und die Aktionen des Kontos und darunter Reiter:

- **Allgemein**: das Profilformular, Sprache, Bild, die Anmeldewege, *Benutzer löschen*.
- **Rollen**: alle Rollen des Mandanten als eine Checkliste mit Zähler (*3 von 12 zugewiesen*). Die Rollen des Benutzers stehen angehakt oben, die übrigen darunter, jeder Teil nach Namen sortiert. Das Filterfeld grenzt beide Teile ein. Hak eine Rolle an, um sie zuzuweisen, oder entferne den Haken, um sie zu entziehen. Zum Ändern brauchst du `Identity.Users.Manage`. Ohne diese Berechtigung sind die Kästchen deaktiviert, wer `Identity.Roles.View` hat, sieht aber trotzdem alle Rollen.
- **Gruppen**: Oben unter *Mitglied in* stehen die Gruppen, in denen der Benutzer direkt Mitglied ist, als Chips mit ihrem Pfad (*Kunde A / Hamburg*). Schließt du einen Chip, wird der Benutzer aus der Gruppe entfernt. Darunter steht derselbe Gruppenbaum wie auf der Gruppenseite. Er lädt Ebene für Ebene nach und sucht auf dem Server, funktioniert also mit Tausenden Gruppen. Die Mitgliedschaften des Benutzers sind angehakt und fett. Hak eine Gruppe an, um den Benutzer aufzunehmen, oder entferne den Haken, um ihn herauszunehmen; jeder Klick speichert sofort. Eine Mitgliedschaft gilt schon für die Untergruppen einer Gruppe, deshalb gibt es keinen Schalter *mit Untergruppen* (ist [*Mitgliedschaft umfasst die Untergruppen*](#reicht-eine-mitgliedschaft-in-die-untergruppen) aus, hakst du jede Untergruppe an, in der der Benutzer arbeitet). Zum Ändern brauchst du `Identity.Groups.ManageMembers`; ohne diese Berechtigung erscheinen nur die Chips.
- **Berechtigungen**: alles, was der Benutzer über alle seine Rollen hat, und woher es kommt: *Rolle X*, *Rolle X über Gruppe Y*, *Gruppe Y* (an die Gruppe vergeben), *Direkt vergeben* oder *Berechnet* ([berechnete Berechtigungen](../security/permissions.md#berechnete-berechtigungen)). Ist eine Berechtigung in einer anderen enthalten, wird die Herkunft der anderen angezeigt. Mit `Identity.Permissions.Manage` gibt es pro Berechtigung ein Kästchen, das sie dem Benutzer direkt vergibt. *Nur vorhandene* wechselt zwischen den Berechtigungen, die der Benutzer hat, und allen. In diesem Reiter änderst du nur direkte Vergaben; was von einer Rolle oder Gruppe kommt, änderst du an der Rolle oder Gruppe. Wie die anderen Reiter hat er oben den Filter und zeigt *Nur lesen*, wenn du ihn nicht ändern darfst.
- **Sitzungen**: die Sitzungen des Benutzers, live, mit seinem Sitzungslimit (`Identity.Sessions.View`).
- **Dateien** (mit `Coworkee.Files`, `Files.View`): die Dateien, die der Benutzer hochgeladen hat, mit Name, Größe und Datum. Registrierungsunterlagen stehen getrennt unter *Registrierungsunterlagen* (um sie zu sehen, brauchst du `Files.Registrations.View`, siehe [Registrierung](../security/registration.md)), der Rest unter *Weitere Dateien*. Ein Klick öffnet die Vorschau in einem Seitenblatt, die Schaltfläche am Ende lädt die Datei herunter. Die Liste lädt live neu, wenn sich Dateien ändern.

Module und Apps können danach eigene Reiter hinzufügen. Jeder erscheint nur bei Benutzern mit seiner Berechtigung. Die Komponente bekommt die Id des Benutzers:

```csharp
builder.Services.AddUserDetailTab<UserDocuments>("Documents", DocumentPermissions.Documents.ManageAll, Icons.Material.Outlined.Description, order: 200);
// UserDocuments hat [Parameter] public Guid UserId { get; set; }
```

Hinzugefügte Reiter werden nach `order` sortiert; der Reiter *Dateien* der Bibliothek hat 100.

Jedes Häkchen und jedes Entfernen wird sofort gespeichert. Die Änderung erscheint, bevor der Server antwortet. Gespeichert wird nacheinander im Hintergrund, und die Seite bleibt bedienbar, du kannst also zehn Gruppen hintereinander anhaken. Im Reiter Gruppen folgen die Chips den Klicks sofort, und die Änderung eines anderen Administrators erscheint als Chip und Häkchen. Lehnt der Server eine Änderung ab, wird nur diese zurückgenommen, und die Snackbar nennt den Grund.

Jeder Klick schickt eine Änderung, nicht die ganze Liste: `POST`/`DELETE /api/v1/identity/users/{id}/roles/{roleId}`, `POST /api/v1/identity/groups/{id}/members/add` und `remove`, `POST`/`DELETE /api/v1/identity/permissions/grants/User/{id}/{name}`. Zwei Administratoren, die denselben Benutzer bearbeiten, machen sich deshalb nie gegenseitig Änderungen rückgängig, und die offenen Reiter laden neu, sobald jemand Rollen, Gruppen oder Berechtigungen ändert (`RealtimeTopics.TenantPermissions`).

`GET /api/v1/identity/users/{id}/permissions/sources` liefert die Berechtigungen mit Herkunft (`UserPermissionsDto`, `Identity.Users.View`). `ICoworkeeApi` hat `AddUserRoleAsync`, `RemoveUserRoleAsync`, `AddGrantAsync`, `RemoveGrantAsync` und `GetUserPermissionsAsync`.

Die Reiter sind eigene Komponenten in `Coworkee.Client.Blazor.Components.Users`, die nur die Id des Benutzers brauchen. Du kannst sie also überall in deiner App verwenden, auf einer Seite oder in einem Dialog:

```razor
<UserRolesTab UserId="userId" />
<UserGroupsTab UserId="userId" />
<UserPermissionsTab UserId="userId" />
```

```csharp
await dialogs.ShowComponentInDialogAsync<UserGroupsTab>("Gruppen", string.Empty, t => t.UserId = userId, await EditDialogExtensions.SideSheetAsync());
```

## Als anderer Benutzer anmelden

Mit *Anmelden als* sieht der Support, was ein Benutzer sieht, ohne sein Passwort zu kennen. Die Aktion gibt es in der Benutzerliste und auf der Seite des Benutzers, und sie braucht `Identity.Users.Impersonate` („Sign in as other users“, enthält `Users.View`, ist nicht Teil von `Users.Manage`). Es gelten diese Regeln:

- Das Ziel ist ein anderer aktiver, nicht gesperrter Benutzer desselben Mandanten. Wer schon als jemand anderes angemeldet ist, kann das nicht noch einmal tun.
- Das Ziel hat **keine Berechtigung, die dem Aufrufer fehlt**. Es zählen die effektiven Berechtigungen aller Rollen auf beiden Seiten, gleich welche Rolle einer als aktive Rolle gewählt hat. Eine Berechtigung auf eine einzelne Ressource (`ResourcePermission`) zählt, es sei denn, der Aufrufer hat sie global oder auf derselben Ressource.
- Jede Gruppe, in der das Ziel direkt Mitglied ist, muss eine der Gruppen des Aufrufers sein oder unter einer von ihnen liegen (auch wenn Mitgliedschaften nicht [in die Daten der Untergruppen reichen](#reicht-eine-mitgliedschaft-in-die-untergruppen)). `Identity.Groups.ScopeAll` hebt diese Regel auf.

Ein Support-Benutzer einer Kundengruppe kann sich also nicht als Benutzer einer anderen anmelden. Ein Mitglied einer übergeordneten Gruppe kann sich als Mitglied ihrer Untergruppen anmelden. Die API prüft die Regeln beim Ausstellen des Tickets (`POST /api/v1/identity/users/{id}/impersonation`, `ICoworkeeApi.StartImpersonationAsync`). Der Auth-Server prüft sie noch einmal beim Einlösen und bei jeder Autorisierung und jedem Token-Refresh der Übernahme.

Das Ticket gilt eine Minute und nur für den angemeldeten Benutzer, der es angefordert hat. Es steht im Query-String (`/bff/impersonate?ticket=...` zur Auth-Server-Seite `/Account/Impersonate`) und kann deshalb in Request-Logs und im Browserverlauf landen. Außerhalb der Anmeldung des Aufrufers ist es wertlos, nach einer Minute ohnehin. Der Auth-Server meldet den Browser als Zielbenutzer an und kehrt über `/bff/login` zurück, sodass auch die Sitzung der App wechselt.

Ab dann hat jedes Token den Zielbenutzer als `sub` und dazu `impersonator` (Benutzer-ID) und `impersonator_name`. Das Access-Token hat außerdem `impersonator_stamp` (ein Hash des Security Stamps des Aufrufers) und `impersonation_started`. `ICurrentUser.ImpersonatorId` liest den Aufrufer in der API, und das Audit-Log hält ihn neben dem Benutzer fest (`AuditEntry.ImpersonatorId`, „angemeldet durch“ auf der Seite des Audit-Logs, `GET /api/v1/audit?impersonatorId=...`). Die Id wird auch an Hintergrundjobs, Outbox-Nachrichten, Integration Events und Elsa-Workflows weitergegeben, die der Benutzer startet (`JobEnvelope`, `OutboxMessage`, `IntegrationMessage`, `ImpersonatedUser(userId, tenantId, impersonatorId)`), sodass auch deren Änderungen den Aufrufer nennen.

Die App-Leiste zeigt, wer als der Benutzer angemeldet ist. *Zurück zu meinem Konto* im Benutzermenü (`/bff/stop-impersonation` zu `/Account/StopImpersonation`) widerruft die Refresh-Tokens der Übernahme und meldet den ursprünglichen Benutzer wieder an, dauerhaft, wenn seine eigene Anmeldung dauerhaft war. Beginn und Ende werden geloggt.

Die Übernahme endet bei der nächsten Autorisierung oder dem nächsten Token-Refresh, ihre Tokens werden widerrufen und der Browser abgemeldet, wenn:

- der Aufrufer sich überall abmeldet, ein neues Passwort bekommt, gesperrt oder deaktiviert wird (sein Security Stamp passt nicht mehr zu `impersonator_stamp`); *Zurück zu meinem Konto* meldet den Browser dann ab statt an;
- die Regeln nicht mehr gelten: der Aufrufer hat `Identity.Users.Impersonate` verloren, das Ziel hat eine Berechtigung, Gruppe oder Ressourcen-Berechtigung bekommen, die dem Aufrufer fehlt, oder wurde gesperrt;
- sie länger dauert als `Coworkee:Auth:MaxImpersonationDuration` (`AuthServerOptions.MaxImpersonationDuration`, standardmäßig 8 Stunden).

Die Prüfung der Regeln bei jeder Autorisierung und jedem Refresh kostet ein paar Abfragen je Refresh einer übernommenen Sitzung. Andere Sitzungen sind nicht betroffen.

Beendet der Auth-Server eine Übernahme (*Zurück zu meinem Konto*, Ablauf, eine Regel, die nicht mehr gilt, Abmelden dort), schreibt er `ImpersonationEnded(TargetId, ImpersonatorId, SessionId)` in die Outbox. Der Host, der die Outbox abarbeitet (die API), schickt dann `ImpersonationEnded` mit einem `ImpersonationEndedPayload` auf das Topic der übernehmenden Anmeldung, `session:{sid}` (`RealtimeTopics.Session`). Die anderen Tabs und Apps dieser Anmeldung erfahren es also sofort statt erst bei ihrem nächsten Token-Refresh.

Nur eine Verbindung, deren Token diese `sid` enthält, darf dem Topic folgen. Die eigenen Sitzungen des Ziels erfahren also nichts von der Übernahme oder davon, wer sie gemacht hat. Tokens und ID-Token enthalten die `sid`, und der BFF gibt sie weiter (`BffUserDto.SessionId`). `SessionGuard` im Blazor-Layout folgt während einer Übernahme dem Topic seiner Sitzung und meldet sich neu an (`/bff/login`). Eine Single-Page-App folgt dem `session:{sid}` ihres eigenen Access-Tokens genauso.

Eine Übernahme funktioniert nur in Clients mit `AllowImpersonation` (`Coworkee:Auth:Clients:<n>:AllowImpersonation`, standardmäßig aus), auch beim Refresh. Die anderen, etwa Grafana, Kibana oder AirWorks, antworten mit `access_denied`. Im AppHost schaltet `AddWeb` es für den Web-Client ein. Der Aufrufer kann nicht für den Benutzer zustimmen. Braucht ein Client eine ausdrückliche Zustimmung und hat der Benutzer sie nicht selbst erteilt, antwortet der Client mit `consent_required` und die Zustimmungsseite mit 403.

Während einer Übernahme ist einiges nicht möglich:

- Die Kontoseiten des Auth-Servers (Passwort, Zwei-Schritt-Verifizierung, Passkeys, Anwendungen, die erzwungene Passwortänderung und die Zustimmungsseite) antworten mit 403.
- Abmelden am Auth-Server (`/Account/Logout`, End Session) widerruft die Tokens der Übernahme.
- Mit `[NotWhileImpersonating]` markierte Requests werden abgelehnt (`auth.impersonating`): die eigene E-Mail-Adresse oder das eigene Passwort ändern, API-Schlüssel anlegen, persönliche Daten exportieren, das Konto löschen, die aktive Rolle wählen sowie Webhooks und Bericht-Abonnements anlegen oder ändern. Die Prüfung gilt auch in Jobs und Handlern, die für den Benutzer handeln. Eigene Requests dieser Art markierst du genauso.

Access-Tokens aus der Übernahme bleiben bis zu ihrem Ablauf gültig (`AccessTokenLifetime`, standardmäßig 15 Minuten). Sie können *Zurück zu meinem Konto* also höchstens um diese Zeit überdauern, der BFF hat sie dann aber nicht mehr. Die Übernahme bleibt innerhalb eines Mandanten. Ressourcen-Einschränkungen (`IResourceRestriction`), die dem Aufrufer Zugriff wieder nehmen, werden nicht verglichen: Solange er als der Benutzer angemeldet ist, sieht der Aufrufer, was der Benutzer sieht. Mit `ISystemDispatcher` ausgelöste Arbeit läuft als System und nennt den Aufrufer nicht.

## Gruppenbaum und Geltungsbereich

Gruppen bilden pro Mandant einen Baum und können so Organisationseinheiten sein: Kunden, Tochtergesellschaften, Filialen. Eine Gruppe hat eine optionale übergeordnete Gruppe und einen `Code`, einen Pfad aus 5-stelligen Segmenten (`00001.00003`), den nur die Handler pflegen. Du legst eine Gruppe unter einer übergeordneten an, verschiebst sie (`PUT /api/v1/identity/groups/{id}/parent`, der Teilbaum zieht mit) oder löschst sie, womit auch ihre Untergruppen verschwinden. Namen sind unter Geschwistern eindeutig, die Tiefe ist auf 16 begrenzt. Gruppen einer bestehenden App werden zu Wurzeln; der Migrationshost vergibt ihre Codes beim nächsten Lauf.

Benutzer können Mitglied in beliebig vielen Gruppen sein. **Einheiten vergeben von sich aus nichts**: Eine Gruppe bestimmt nur, was ein Benutzer sieht. Gruppen können weiterhin Rollen haben (Reiter Rollen), aber Untergruppen erben die Rolle ihrer übergeordneten Gruppe nicht.

Mit `Identity.Groups.ManageMembers` (in `Identity.Groups.Manage` enthalten) kannst du Mitglieder hinzufügen und entfernen oder alle auf einmal in eine andere Gruppe verschieben. *Mitglied hinzufügen* im Reiter Mitglieder öffnet die [Benutzerauswahl](../fundamentals/event-targets.md#benutzer-wahlen-in-blazor) ohne *Alle, auf die der Filter passt*. Sie bietet nur Benutzer an, die noch keine Mitglieder sind. Du kannst mehrere auswählen (Suche, Facetten, *Benutzer hinzufügen*), und *Hinzufügen (n)* nimmt sie mit einem Aufruf auf (`POST /api/v1/identity/groups/{id}/members/add`, `ICoworkeeApi.AddGroupMembersAsync`).

`Identity.Groups.ScopeAll` („Work in any group“) macht jede Gruppe des Mandanten zugänglich, für Operatoren ohne eigene Einheit. Administratoren mit allen Berechtigungen haben sie. Die Baum-Endpunkte (`/groups/children`, `/groups/tree`) akzeptieren `Groups.View` oder `ScopeAll`.

Sind deine Einheiten Kunden, beschränkt `Coworkee:Identity:GroupScopedAdministration` Verwalter ohne `ScopeAll` auf ihre Gruppen, deren Untergruppen und Mitglieder. Die Seiten Benutzer und Gruppen, der Gruppenbaum (er beginnt bei den obersten Gruppen ihrer Reichweite), der Dialog *Neuer Benutzer* (der neue Benutzer tritt einer ihrer Gruppen bei), OData, Suche und die KI-Tools zeigen nur diese. Benutzer, die auch zu einer anderen Einheit gehören, kann nur ändern, wer alle ihre Gruppen erreicht. Siehe [gruppenbezogene Verwaltung](../security/permissions.md#gruppenbezogene-verwaltung).

Mit [Datenfiltern](data-filters.de.md) schränkst du weiter ein, welche Zeilen die Mitglieder einer Gruppe sehen. Du legst sie pro Gruppe und Rolle fest, und die Benutzer sehen sie nie.

Auf der Gruppenseite lädt der Baum bei Bedarf nach, mit Suche, Zählern und den Reitern Allgemein, Mitglieder und Rollen. `?group={id}` führt direkt zu einer Gruppe. Apps können eigene Reiter ergänzen:

```csharp
services.AddGroupDetailTab<OrganisationCodes>("Organisation codes", ShipmentPermissions.Shipments.View);
// die Komponente hat [Parameter] public Guid GroupId { get; set; }
```

### Welche Gruppen ein Benutzer sieht

`IGroupScope` (Namespace `Coworkee.Application.Groups`, ohne Identity-Referenz nutzbar) antwortet pro Request:

| Methode | Ergebnis |
|---|---|
| `MembershipsAsync` | die Gruppen, in denen der Benutzer direkt Mitglied ist |
| `AccessibleAsync` | Mitgliedschaften samt aller Untergruppen (nur die Mitgliedschaften, wenn die Einstellung unten aus ist); mit `ScopeAll` jede Gruppe des Mandanten |
| `SelectedAsync` | die Auswahl des Benutzers, begrenzt auf das Zugängliche |
| `ActiveAsync` | genau die ausgewählten Gruppen (eine Obergruppe allein bedeutet nur diese Gruppe); `AccessibleAsync`, wenn nichts ausgewählt ist |
| `NodesAsync`, `AncestorsAsync` | `GroupNode(Id, ParentId, Code, Name)` von Gruppen oder der Pfad über einer Gruppe (Wurzel zuerst) |

#### Reicht eine Mitgliedschaft in die Untergruppen?

Die Einstellung `Groups.MembershipIncludesSubgroups` (*Mitgliedschaft umfasst die Untergruppen*, Gruppe *Gruppen*, Bereiche `Global` und `Tenant`, definiert vom Account-Modul) entscheidet, ob ein Mitglied einer Gruppe auch in ihren Untergruppen arbeitet. Sie ist standardmäßig an: Ein Mitglied von P erreicht P mit dem ganzen Teilbaum.

Ist sie aus, liefert `AccessibleAsync` nur die Mitgliedschaften. Ein Mitglied von P und dessen Untergruppe C arbeitet dann in genau P und C, nie in den anderen Untergruppen von P, und sieht ohne Auswahl nur die Zeilen von P und C. Alles, was auf `AccessibleAsync`, `SelectedAsync` und `ActiveAsync` aufbaut, richtet sich danach: der Picker und *Alle meine Gruppen*, der Gruppenteil der Datenfilter, gecachte Abfragen, lokale Kopien, Berichte (Sichtbarkeit und die Gruppen, für die ein Bericht freigegeben werden kann), Exporte und `GET /groups/{id}/subtree`. Enthält eine gespeicherte Auswahl eine Gruppe, die nicht mehr erreichbar ist, wird diese ignoriert. `ScopeAll` erreicht weiter jede Gruppe.

Die Einstellung ändert den Datenzugriff, nicht die Verwaltung. Auch wenn sie aus ist, verwaltet ein Gruppenverwalter oder Besitzer von P weiter die Untergruppen von P und deren Mitglieder ([gruppenbezogene Verwaltung](../security/permissions.md#gruppenbezogene-verwaltung), Datenfilter der Untergruppen), *Anmelden als* erreicht weiter Mitglieder der Untergruppen, ein Event-Ziel `Group(P)` benachrichtigt weiter die Mitglieder der Untergruppen von P, und die Datenfilter von P gelten weiter für C.

Den Standardwert deiner App setzt du in der Konfiguration mit `Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups`; Administratoren können ihn auf der Einstellungsseite trotzdem ändern (Reiter System, pro Mandant im Reiter Mandant):

```json title="appsettings.json des API-Hosts"
{ "Coworkee": { "Settings": { "Defaults": { "Groups.MembershipIncludesSubgroups": "false" } } } }
```

```csharp title="Program.cs des API-Hosts, vor builder.Build()"
builder.Configuration["Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups"] = "false";
```

Eine Änderung erreicht alle sofort. Das Account-Modul veröffentlicht das Berechtigungs-Topic (`global:permissions` für den Systemwert, `tenant:permissions` für den eines Mandanten), und `GroupScopeState` lädt daraufhin die Gruppen des Benutzers neu. Außerdem veröffentlicht es das Datenfilter-Signal, auf das hin offene Tabellen, Berichte und lokale Kopien neu laden. Server-Caches haben die aktiven Gruppen selbst im Schlüssel und liefern daher nie den alten Bereich.

Ohne Account-Modul gibt es die Einstellung nicht, und Mitgliedschaften reichen in ihre Untergruppen. Willst du das anders regeln, registrierst du ein eigenes `ISubgroupMembershipSwitch` (`Coworkee.Identity.Groups`).

Der Server speichert die Auswahl im Picker der App-Leiste pro Benutzer (`cw.GroupSelections`). Ist nichts ausgewählt, sieht der Benutzer alles, was er erreicht. Sind einzelne Gruppen ausgewählt, sieht er genau diese; eine Obergruppe schließt ihre Untergruppen nur ein, wenn sie mit ausgewählt sind. Der Schalter *Untergruppen einbeziehen* des Pickers (standardmäßig an, pro Benutzer im Browser gemerkt) wählt den ganzen Teilbaum mit einem Klick aus oder ab. `GET /api/v1/identity/groups/{id}/subtree` (`ICoworkeeApi.GetGroupSubtreeIdsAsync`) liefert die Ids der Untergruppen, auf die der Aufrufer Zugriff hat.

*Alle auswählen* ohne Suche kehrt zur leeren Auswahl zurück (alle erreichbaren Gruppen). Mit Suche fügt es die Treffer hinzu und bei eingeschaltetem Schalter auch ihre Untergruppen. Eine Ausnahme ist der nachladende Baum von `Identity.Groups.ScopeAll`: Dort fügt es nur die Treffer hinzu.

**Neue Gruppen.** Eine neue Gruppe kommt in die gespeicherte Auswahl der Benutzer, die ihre Obergruppe und alle anderen Untergruppen dieser Obergruppe ausgewählt haben (ein ganz ausgewählter Teilbaum). Wer eine Obergruppe ohne ihre Untergruppen gewählt hat, bekommt sie nicht dazu. Eine ausgewählte Gruppe ohne Untergruppen zählt als ganzer Teilbaum, ihre erste Untergruppe kommt also hinzu. Das passiert nur beim Anlegen: Verschiebst du eine Gruppe unter eine ausgewählte, kommt sie nicht dazu, und Gruppen aus dem Gruppenimport bleiben außen vor.

**Ältere Auswahlen.** Früher gespeicherte Auswahlen und Gruppen von Export-Zeitplänen wandelt der Seed einmalig um (`GroupSelection.Exact`, `ExportSchedule.GroupsExact`). Er ergänzt ihre Untergruppen, die Benutzer behalten also ihre Daten. Wer den Zugriff auf eine gespeicherte Obergruppe verloren hat, aber noch eine ihrer Untergruppen erreicht, sieht danach den Teilbaum dieser Untergruppe statt aller erreichbaren Gruppen und muss seine Gruppen einmal neu wählen.

**Wofür die Auswahl gilt.** Eine Auswahl erweitert nie den Zugriff, und eine veraltete (Mitgliedschaft entfernt) wird ignoriert. Sie gilt nur für interaktive Anmeldungen; persönliche API-Schlüssel, MCP, Service-Clients und Hintergrundjobs sehen `AccessibleAsync`. Ohne Benutzer sind alle Listen leer. Ausnahmen (etwa eine Berechtigung „alles sehen“) regelt die App. Kommen mehrere Auswahlen eines Benutzers gleichzeitig an (ein Browser schickt seine erste zweimal), werden sie nacheinander gespeichert. Beide gelingen, und die spätere bleibt, nie eine Mischung aus beiden.

In deiner App schränkst du die Zeilen mit einem Filter ein, den du einmal gegen `ActiveAsync` schreibst:

```csharp
using Coworkee.Application.Groups;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;

internal sealed class ShipmentFilter(IGroupScope scope) : IODataEntityFilter<Shipment>
{
    public async Task<IQueryable<Shipment>> ApplyAsync(IQueryable<Shipment> query, CancellationToken ct)
    {
        var ids = (await scope.ActiveAsync(ct)).ToList();
        return query.Where(s => EF.Parameter(ids).Contains(s.GroupId));
    }
}

// im Modul
services.AddScoped<IODataEntityFilter<Shipment>, ShipmentFilter>();
```

`EF.Parameter` ist auf SQL Server wichtig, das bei einem einfachen `Contains` mehr als 2100 Parameter ablehnt.

Die Auswahl bestimmt, was **Listen** zeigen, nicht, was ein Benutzer öffnen darf. Die Bibliothek schränkt Collections, `$count`, Facetten, Suche, Export, `QueryData`, Client-Entities und Berichte nach der Auswahl ein.

Nicht eingeschränkt sind Lesezugriffe per Schlüssel, die Prüfungen für Anhänge und Social-Funktionen (`VisibleIdsAsync`, also auch die Tag-Verknüpfungszähler), Verlauf, Import-Abgleich, Workflow-Sichtbarkeit und Webhooks. Ein Link auf einen Datensatz einer anderen Einheit öffnet sich also weiter. Geht es in deinem eigenen Code um Zugriff und nicht um eine Liste, pack ihn in `using (GroupScope.Unnarrowed())`.

In der Oberfläche gestartete Exporte merken sich die Auswahl zum Zeitpunkt der Anforderung, und der Job läuft unter `GroupScope.Selection(ids)`. Sind bis dahin alle gemerkten Gruppen veraltet, enthält die Datei alles Zugängliche. Die Browser-Kopien der Client-Entities folgen der Auswahl (`IClientEntityPartitionPart`), eine Änderung synchronisiert sie also neu.

`<GroupScopePicker />` setzt du selbst in die App-Leiste; das Template-Layout enthält ihn nicht. Für Benutzer ohne zugängliche Gruppen blendet er sich aus.

Der Picker hat keine Schaltflächen zum Übernehmen oder Abbrechen. Die Häkchen sind ein Entwurf, und die Auswahl wird einmal gespeichert, wenn sich die Liste schließt (ein Klick daneben oder erneut auf die Schaltfläche). Die Schaltfläche zeigt das Speichern an. „Alle auswählen“ hakt jede Gruppe an, die die Liste zeigt (mit Suche: die Treffer, nicht ihre übergeordneten Gruppen), und behält die Häkchen von vorher. „Alle abwählen“ entfernt sie, das bedeutet „Alle meine Gruppen“ (eine leere Auswahl schränkt nichts ein). Mit `ScopeAll` kann „Alle auswählen“ Tausende Gruppen anhaken; `SelectGroups` nimmt sie in einer Anfrage an. Die Suche bleibt sichtbar, während die Liste scrollt.

Datentabellen laden neu, wenn sich die Auswahl ändert (`GroupScopeState`). Sie laden auch live neu, wenn sich die Gruppen ändern, die der Benutzer wählen darf, weil ein Administrator eine Mitgliedschaft hinzufügt oder entfernt oder eine Gruppe verschiebt oder löscht. `GroupScopeState` folgt dem Berechtigungs-Topic des Mandanten (`RealtimeTopics.TenantPermissions`) und lädt die Gruppen des Benutzers für Änderungen, die zusammen ankommen, nur einmal neu. Nur wenn sich die Gruppen oder die gespeicherte Auswahl geändert haben, verwirft es die Client-Kopien des alten Bereichs und löst `Changed` aus. Eine entfernte Gruppe verschwindet aus dem Picker und ihre Zeilen aus Tabellen und Kopien. Für eigene clientseitige Caches implementierst du `IClientDataCache`.

Der Gruppenbaum (auf der Gruppenseite, im Picker und im Gruppen-Auswahldialog) ist eine virtualisierte Liste von Zeilen (`MudVirtualize`, feste Zeilenhöhe von `GroupTree.RowHeight` Pixeln, nach Tiefe eingerückt). Alle obersten Gruppen laden in einem Aufruf, Untergruppen beim Aufklappen, und nur die sichtbaren Zeilen werden gerendert. So scrollen auch Tausende oberste Gruppen (ein Import) ohne Seiten und ohne „Weitere anzeigen“. Eine Suche zeigt ihre Treffer mit ihren übergeordneten Gruppen in derselben Liste.

Ein Klick auf eine Zeile wählt sie aus (im Picker hakt er sie an). Enter macht dasselbe, und mit den Pfeiltasten klappst du einen Knoten auf und zu. Ein Deep Link scrollt die gewählte Gruppe ins Bild. Solange der Baum oder die gewählte Gruppe lädt, erscheint ein Fortschrittsbalken. `ListStyle` (z. B. `max-height:60vh;overflow:auto`) gibt dem Baum einen Scrollbereich unter dem Suchfeld, das sichtbar bleibt.

Die Gruppenseite hat Schaltflächen für Import und Export. Der Import (`Groups.Manage`) erwartet `Name`, `Description` und `ParentPath` („Kunde A/Hamburg“) und ist ein Upsert über den Pfad: Gibt es an diesem Pfad schon eine Gruppe dieses Namens, wird ihre Beschreibung aktualisiert, sonst wird die Gruppe angelegt.

- Fehlende übergeordnete Gruppen werden nicht automatisch angelegt, eine frühere Zeile derselben Datei kann sie aber anlegen. Eine Zeile mit unbekannter übergeordneter Gruppe ist ein Fehler.
- Eine Gruppe mit einem `/` im Namen ist per Pfad nicht ansprechbar. Leere Pfadsegmente werden ignoriert.
- Eine leere Beschreibung löscht eine vorhandene nicht.
- Ein Probelauf kann unbekannte Pfade nicht melden (der echte Lauf schon).

Der Export schreibt `Name`, `Description` und `ParentPath` (eine berechnete Eigenschaft des Sets `Groups`) in Baumreihenfolge. Du kannst einen Export also wieder importieren, etwa in einen anderen Mandanten.

Das Users-OData-Set liefert `Groups` (die Mitgliedschaften des Benutzers) für Filter wie `Groups/any(m: m/GroupId eq {id})`. Das Set `Groups` enthält `Roles`, aber keine Mitgliederliste, denn eine Gruppe kann Tausende Mitglieder haben. Zähl oder liste sie mit diesem Filter über `Users`.

### Besitzer, Standardgruppe und Standardrolle

**Besitzer** („Account Owner“) sind Mitglieder, die im Reiter Mitglieder markiert werden (Stern, `Identity.Groups.ManageMembers`) oder mit `PUT /api/v1/identity/groups/{id}/owners` (`ICoworkeeApi.SetGroupOwnersAsync`). Die Liste ersetzt die Besitzer; Besitzer, die noch keine Mitglieder sind, treten der Gruppe bei, und wer die Gruppe verlässt, ist auch nicht mehr Besitzer. Wird ein Besitzer in eine andere Gruppe verschoben, ist er dort kein Besitzer. `GroupDto.OwnerIds` listet sie auf, OData findet sie mit `Users?$filter=Groups/any(m: m/GroupId eq {id} and m/IsOwner)`, und Servercode ruft `IGroupScope.OwnersAsync(groupId)` auf, etwa für Empfänger von Benachrichtigungen:

```csharp
await notifier.NotifyAsync(await scope.OwnersAsync(groupId, ct), "booking.created", "New booking", text, link, ct);
```

Die **Standardgruppe** ist die Gruppe, der neue Benutzer beitreten. Jeder Mandant kann eine haben. Du legst sie mit dem Schalter *Standardgruppe für neue Benutzer* im Reiter Allgemein fest (`Identity.Groups.Manage`), mit `PUT /api/v1/identity/groups/default` und `{ "groupId": ... }` (null hebt sie auf) oder mit `ICoworkeeApi.SetDefaultGroupAsync`. Ihre Id darf jeder angemeldete Benutzer lesen (`GET /api/v1/identity/groups/default`, `ICoworkeeApi.GetDefaultGroupIdAsync`, `IGroupScope.DefaultGroupIdAsync`).

Ein gefilterter eindeutiger Index auf `cw.Groups` sorgt dafür, dass es nur eine gibt. Kommen zwei Änderungen gleichzeitig an, kann eine davon 409 `identity.default_group_conflict` bekommen; in einer Transaktion des Aufrufers wird stattdessen der Datenbankfehler geworfen. Der Seed legt die Standardgruppe über ihren Namen an:

```csharp
services.AddCoworkeeIdentitySeed(seed =>
{
    seed.DefaultGroup = "Default Organization Unit";
    seed.Roles.Add(new SeedRole("Customer", "Every new user", [ShipmentPermissions.Shipments.View]) { IsDefault = true });
});
```

Jeder neue Benutzer bekommt die **Standardrollen** (`Role.IsDefault`, *Wird neuen Benutzern zugewiesen* auf der Rollenseite, `RoleRequest.IsDefault`; null behält den Wert). Systemrollen können keine Standardrolle sein. Um das Kennzeichen (oder *In der Registrierung angeboten*) einzuschalten, brauchst du `Identity.Users.Manage` und jede Berechtigung der Rolle; sonst scheitert die Anfrage mit 403 (`identity.role_offer_more_permissions`). Eine Rolle, die das Kennzeichen schon hat, lässt sich allein mit `Roles.Manage` umbenennen.

Dieselbe Regel gilt für alles andere, was neue Benutzer bekommen:

- eine Gruppe zur Standardgruppe machen (ihre Rollen und eigenen Berechtigungen)
- der Standardgruppe Rollen hinzufügen
- einer Standardrolle, einer in der Registrierung angebotenen Rolle, einer Rolle der Standardgruppe oder der Standardgruppe selbst Berechtigungen hinzufügen

Der Aufrufer braucht `Identity.Users.Manage` und muss die Berechtigungen haben, die er weitergibt. Mit `Groups.Manage` oder `Permissions.Manage` allein kann also niemand mehr weitergeben, als er hat. Auch um anderswo Rollen und Berechtigungen hinzuzufügen oder zu entfernen, braucht der Aufrufer die beteiligten Berechtigungen ([Berechtigungen weitergeben](../security/permissions.md#andere-konten-und-berechtigungen-weitergeben)). Für das Zuweisen einer Standardrolle oder der Standardgruppe an einen bestehenden Benutzer gilt das nicht.

Beides gilt für **jeden Weg, auf dem ein Benutzer entsteht**: *Benutzer anlegen*, Selbstregistrierung, der Abschluss einer externen Registrierung, das erste Single Sign-on, der Seed und sein Abgleich in der Entwicklung, der erste Administrator eines neuen Mandanten und App-Code, der Benutzer über `UserManager` oder `CreateUser` anlegt (etwa ein Import). Globale Standardrollen gelten in jedem Mandanten, Mandantenrollen in ihrem eigenen. In die Standardgruppe kommt ein neuer Benutzer nur, wenn er beim selben Speichern keiner anderen Gruppe beitritt. Vorhandene Benutzer bleiben unverändert, wenn eine Rolle oder Gruppe zum Standard wird.

Für `IGroupScope` ist die Standardgruppe eine **gewöhnliche Gruppe**: Sie gehört zu den Mitgliedschaften, den erreichbaren und den aktiven Gruppen ihrer Mitglieder. Die Bibliothek verbirgt darin nichts. Sollen Datensätze, die in der Standardgruppe gebucht sind, nur für ihren Ersteller sichtbar sein, ergänzt du das im Filter deiner App:

```csharp
var ids = (await scope.ActiveAsync(ct)).ToList();
var standard = await scope.DefaultGroupIdAsync(ct);
return query.Where(s => EF.Parameter(ids).Contains(s.GroupId) && (s.GroupId != standard || s.CreatedBy == user.UserId));
```

!!! warning "Realtime und Einheiten als Kunden"
    `[Realtime]` sendet `type:X` weiterhin an alle mit der Ansichts-Berechtigung. Sind deine Einheiten Kunden in einem Mandanten, sehen Clients anderer Einheiten die IDs und geänderten Eigenschaftsnamen von Datensätzen, die sie nicht öffnen dürfen (und laden neu). Topics pro Gruppe gibt es noch nicht.

Workflow-Genehmiger, Mail an eine Gruppe, Ressourcenberechtigungen, Gruppenrollen und Besitzer verwenden die **direkte** Mitgliedschaft, nicht den Baum.

## Keycloak und andere Anbieter

Benutzer können sich über jeden OpenID-Connect-Anbieter anmelden. Jeder bekommt einen Abschnitt unter `Coworkee:Auth:External:Providers`. Eine externe Anmeldung wird nur dann mit einem bestehenden Konto verknüpft, wenn der Anbieter die E-Mail-Adresse als bestätigt meldet (oder mit `TrustEmail` konfiguriert ist). In der Entwicklung startet `options.UseKeycloak()` im Aspire-AppHost ein Keycloak mit einem Realm, der dieselben Benutzer und Passwörter hat wie die Anwendung.

Benutzer können sich mit einem Passwort, über [Anmeldeanbieter](../security/sign-in-providers.md) (Google, Microsoft, Entra ID, Apple, GitHub und weitere, auch von Administratoren zur Laufzeit hinzugefügt) oder auf beiden Wegen anmelden. Das regelst du mit der Einstellung `Auth.SignInMethods`, auch im laufenden Betrieb.

Die Selbstregistrierung ist aus, solange `Account.AllowRegistration` nicht gesetzt ist. Neue Konten landen immer im System-Mandanten; einen Schalter je Mandant gibt es nicht. Die Registrierung kann eine Freischaltung durch einen Administrator verlangen, dazu eine bestätigte Adresse, erlaubte Adressmuster und hochgeladene Dokumente. Auch die Passwortregeln sind Einstellungen, bis hin zu einem Verlauf von 24 Passwörtern, und jedes Passwortfeld nennt die gerade geltenden Regeln.

Mit [Passkeys](../security/passkeys.md) (WebAuthn) melden sich Benutzer ohne Passwort an und überspringen die Zwei-Schritt-Verifizierung. Sie können bis zu 20 auf der Kontoseite verwalten, und Administratoren können alle Passkeys eines Benutzers entfernen. `Account.Passkeys.Enabled` schaltet Passkeys ein oder aus.

Single-Page-Apps anderer Origins melden sich als öffentliche Clients mit PKCE an (`app.AddSpaClient(...)` im [AppHost](../hosting/aspire.md#single-page-apps)) und rufen die API unter der CORS-Policy von `Coworkee:Cors:Origins` auf ([CORS](../security/clients.md#aufrufe-von-anderen-origins-cors)).

## Schlüssel und persönliche Daten

Skripte und KI-Clients nutzen persönliche API-Schlüssel: `cwk_` plus 64 Hex-Zeichen, einmal angezeigt, als SHA-256-Hash gespeichert, bis zu einem Jahr gültig (der Dialog bietet 7 bis 365 Tage). Ein Schlüssel hat nie mehr Berechtigungen als sein Benutzer im Moment, und seine Scopes schränken ihn weiter ein. Nimmst du dem Benutzer eine Rolle weg, verliert sie beim nächsten Request auch der Schlüssel.

Module, die Daten über eine Person speichern, implementieren `IPersonalDataContributor`. Im Reiter *Datenschutz* der Kontoseite können Benutzer dann alles als `personal-data.json` herunterladen oder das Konto löschen.

Darüber listet *Erlaubte Websites* die Websites auf, die der Benutzer auf der Anmeldeseite der Web-Komponenten erlaubt hat, jede mit *Widerrufen*. Die Liste aktualisiert sich live, auch wenn eine Website in einem anderen Tab erlaubt wird. Jede Zustimmung wird als Client-Wert des Benutzers gespeichert: Der Schlüssel ist `widgets.consent.` plus ein Hash der Herkunft der Website, der Wert ist die Herkunft selbst (`https://shop.example.com`). Widerrufen löscht den Wert, und die Website fragt bei der nächsten Anmeldung dort erneut.

**Stand:** Version 0.1.x. Namen können sich hier zwischen Releases noch ändern; was anzupassen ist, steht im [Änderungsprotokoll](../reference/changelog.md).

Referenz: [Anmeldung und Keycloak](../security/authentication.md), [Berechtigungen](../security/permissions.md), [Registrierung und Anmelderegeln](../security/registration.md), [Clients, Sitzungen und Passwortregeln](../security/clients.md), [Anmeldeseiten](../security/sign-in-pages.md), [API-Schlüssel](../security/api-keys.md), [Datenschutz](../security/privacy.md).
