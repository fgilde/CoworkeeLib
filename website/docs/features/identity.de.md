---
title: "Identität und Berechtigungen für ASP.NET Core"
description: "Benutzer, Rollen, Gruppen und Berechtigungen bis auf einzelne Ressourcen, ein OpenIddict-Auth-Server mit BFF, Keycloak oder jeder OIDC-Anbieter, API-Schlüssel."
---

# Identity und Sicherheit

Die Anmeldung läuft auf einem eigenen Host, einem OpenID-Connect-Server auf Basis von OpenIddict. Der Web-Host arbeitet als Backend for Frontend: Er wickelt den Code-Flow mit PKCE ab, hält die Tokens in einer serverseitigen Sitzung und gibt dem Browser nur ein Cookie. Die API prüft Bearer-Tokens. Ein Access Token bekommt der Browser nie zu sehen.

Eine neue Installation bekommt Mandant, Administrator und Rollen entweder per Seed aus dem Migrationsdienst (so macht es das Template) oder fragt sie beim ersten Start in einem Einrichtungsassistenten ab. Sharemee startet auf diese Weise.

![Rollenseite: Name und Beschreibung direkt bearbeitbar, darunter die Berechtigungsmatrix nach Modulen gruppiert](../assets/screenshots/role-permissions.webp){ .shot loading=lazy }

## Wer was darf

Berechtigungen sind Strings, die die Module festlegen. Vergeben werden sie an Rollen, Gruppen oder einen einzelnen Benutzer, und der Rolleneditor zeigt sie als Matrix mit einem Schalter pro Gruppe. Ein Request sagt mit `[RequiresPermission]`, was er braucht, und der Dispatcher prüft das, bevor der Handler läuft.

Freigaben gehen auch auf eine einzelne Ressource, etwa einen Ordner, und vererben sich entlang einer Hierarchie, die du mit `IResourceHierarchy` beschreibst. Blazor-Seiten blenden Schaltflächen und Menüeinträge aus, die der Benutzer nicht nutzen darf, aber das ist Kosmetik. Entscheiden tut der Server.

Berechtigungen können auch aus Daten kommen: `services.AddComputedPermission(...)` vergibt eine, solange eine eigene Prüfung zutrifft (der Benutzer leitet etwa ein Team), und sie zählt überall, wo eine Rollenvergabe zählt ([berechnete Berechtigungen](../security/permissions.md#berechnete-berechtigungen)). `IPermissionChecker.UsersGrantedAsync` und `GET /api/v1/identity/users/granted` listen, wer eine Berechtigung über Rollen, eigene und Gruppenfreigaben hat ([wer eine Berechtigung hat](../security/permissions.md#wer-eine-berechtigung-hat)), und `ISystemDispatcher` führt einen Request als System mit genau den genannten Berechtigungen aus ([als System handeln](../security/permissions.md#als-system-handeln)).

Auf der Seite eines Benutzers bearbeiten Administratoren alles, von der E-Mail-Adresse bis zur Sperre und zum Zurücksetzen der Zwei-Schritt-Verifizierung. Benutzerverwalter ohne Administratorrolle erreichen nur Benutzer, die keine Berechtigung haben, die ihnen fehlt, nie einen Administrator, und geben nur Berechtigungen weiter, die sie haben ([andere Konten](../security/permissions.md#andere-konten-und-berechtigungen-weitergeben)). *Überall abmelden* und *Sperren* greifen sofort: Tokens enthalten einen Hash des Security Stamps, die API vergleicht ihn bei jedem Request, und mit Redis erfahren es die anderen Instanzen ohne Verzögerung. Offene Tabs der beendeten Sitzungen erfahren es über Realtime (`SessionRevoked`) und melden sich sofort ab. Ihr eigenes Passwort ändern Benutzer auf der Kontoseite oder mit `PUT /api/v1/identity/me/password`; ihre anderen Sitzungen enden, die aufrufende bleibt ([überall abmelden](../security/clients.md#uberall-abmelden-und-sperren)).

Jede Anmeldung ist eine [Sitzung](../security/clients.md#sitzungen): **Administration › Überwachung › Sitzungen** listet, wer wo angemeldet ist (Gerät, Browser, IP-Adresse, App, letzte Aktivität, die Zahl je Benutzer), und beendet eine Sitzung oder alle eines Benutzers, die Benutzerseite zeigt seine, und Benutzer beenden ihre anderen Sitzungen auf der Kontoseite; der Browser einer beendeten Sitzung wird sofort abgemeldet. Die Einstellung *Sitzungen pro Benutzer* (Standard unbegrenzt) und das eigene Limit eines Benutzers bestimmen, wie viele er haben darf; eine Anmeldung darüber beendet die ältesten Sitzungen oder wird abgelehnt.

## Benutzerverwaltung

*Administration › Benutzer* listet die Konten. Das Menü am Ende einer Zeile enthält, was sich mit einem Benutzer tun lässt, jeder Eintrag nur mit seiner Berechtigung: *Rollen…*, *Gruppen…*, *Berechtigungen…* und *Sitzungen…* öffnen dieselben Teile wie die Seite des Benutzers in einem Seitenblatt, betitelt *Rollen von Bob* usw., sofort bedienbar; *Link zum Zurücksetzen des Passworts senden*, *Überall abmelden*, *Sperren* oder *Entsperren*, *Anmelden als* und *Benutzer löschen* wirken auf das Konto. Die Rollenspalte zeigt die Rollen; sie ändern sich über *Rollen…*.

*Importieren* (mit `Identity.Users.Manage`) legt Benutzer aus einer CSV-, Excel- oder JSON-Datei mit ihren Gruppen und Rollen an und ändert sie, nach denselben Regeln wie *Neuer Benutzer*; Passwörter werden nicht importiert, neue Benutzer bekommen die Einladungsmail. Siehe [Benutzer importieren](../web/import-export.md#benutzer).

![Ein Benutzerimport ohne Mailserver: zwei neue Benutzer, der Hinweis, dass sie keine Einladung bekommen, und *Import rückgängig*, dunkel (Code) (englische Oberfläche)](../assets/screenshots/import-users-result-dark.webp){ .shot loading=lazy }

*Neuer Benutzer* (mit `Identity.Groups.ManageMembers`) wählt die Gruppen in einer durchsuchbaren Gruppenauswahl: Das Feld öffnet den Gruppenbaum mit Suche (er lädt nach, Tausende Gruppen sind also kein Problem), Chips darunter listen die gewählten Gruppen; das Schließen eines Chips entfernt nur diese Gruppe. Dieselbe `GroupPickerField` ist eine eigene Komponente:

```razor
<GroupPickerField Label="Gruppen" @bind-Value="groupIds" ShowIncludeSubgroups="true" Max="100" />
```

`Value` ist ein `IEnumerable<Guid>` (`groupIds` entsprechend deklarieren). Im nachladenden Baum zeigen Chips die in dieser Sitzung angehakten Gruppen; mitgenommene Untergruppen und vorgegebene Ids ohne bekannten Namen zählen in der Zusammenfassung und gegen `Max`, bekommen aber keinen Chip. `Nodes` gibt ihr eine feste Menge Gruppen statt des nachladenden Baums, `Max` zeigt darüber einen Fehler (`HasError`) und macht ein umgebendes `MudForm` (einen MudEx-Bearbeitungsdialog) ungültig, er lässt sich also nicht speichern.

Die Seite des Benutzers hat oben den Status und die Aktionen des Kontos und darunter Reiter:

- **Allgemein**: das Profilformular, Sprache, Bild, die Wege der Anmeldung, *Benutzer löschen*.
- **Rollen**: alle Rollen des Mandanten als eine Checkliste: seine Rollen angehakt oben, die übrigen darunter, jeder Teil nach Namen, mit Zähler (*3 von 12 zugewiesen*). Das Filterfeld grenzt beide Teile ein. Anhaken gibt eine Rolle, Haken wegnehmen entzieht sie. Rollen ändern braucht `Identity.Users.Manage`; ohne sind die Kästchen deaktiviert, und wer `Identity.Roles.View` hat, sieht trotzdem alle Rollen.
- **Gruppen**: oben unter *Mitglied in* die Gruppen, in denen er direkt Mitglied ist, als Chips mit ihrem Pfad (*Kunde A / Hamburg*); ein Chip schließen nimmt den Benutzer aus der Gruppe. Darunter der gemeinsame Gruppenbaum (der der Gruppenseite): Er lädt Ebene für Ebene nach und sucht auf dem Server, funktioniert also mit Tausenden Gruppen; angehakte Gruppen sind seine Mitgliedschaften, fett. Anhaken nimmt den Benutzer auf, Haken wegnehmen nimmt ihn heraus, jeder Klick speichert sofort. Die Mitgliedschaft in einer Gruppe reicht schon in ihre Untergruppen, deshalb gibt es keinen Schalter *mit Untergruppen* (ist [*Mitgliedschaft umfasst die Untergruppen*](#reicht-eine-mitgliedschaft-in-die-untergruppen) aus, jede Untergruppe anhaken, in der der Benutzer arbeitet). Mitgliedschaften ändern braucht `Identity.Groups.ManageMembers`; ohne erscheinen nur die Chips.
- **Berechtigungen**: alles, was er über alle seine Rollen hat, mit Herkunft: *Rolle X*, *Rolle X über Gruppe Y*, *Gruppe Y* (an die Gruppe vergeben), *Direkt vergeben* oder *Berechnet* ([berechnete Berechtigungen](../security/permissions.md#berechnete-berechtigungen)). Eine Berechtigung, die eine andere einschließt, zeigt deren Herkunft. Mit `Identity.Permissions.Manage` vergibt ein Kästchen pro Berechtigung sie dem Benutzer direkt; *Nur vorhandene* wechselt zwischen dem, was er hat, und allen Berechtigungen. Der Reiter vergibt nur: Was Rollen und Gruppen geben, ändert sich an der Rolle oder Gruppe. Wie die anderen Reiter hat er den Filter oben und sagt *Nur lesen*, wer ihn nicht ändern darf.
- **Sitzungen**: seine Sitzungen, live, mit seinem Sitzungslimit (`Identity.Sessions.View`).
- **Dateien** (mit `Coworkee.Files`, `Files.View`): die Dateien, die er hochgeladen hat, seine Registrierungsunterlagen getrennt unter *Registrierungsunterlagen* (die brauchen `Files.Registrations.View`, siehe [Registrierung](../security/registration.md)), der Rest unter *Weitere Dateien*, jeweils mit Name, Größe und Datum. Ein Klick öffnet die Vorschau in einem Seitenblatt, der Knopf am Ende lädt die Datei herunter; die Liste lädt live neu, wenn sich Dateien ändern.

Module und Apps fügen danach eigene Reiter hinzu, jeder nur mit seiner Berechtigung sichtbar. Die Komponente bekommt die Id des Benutzers:

```csharp
builder.Services.AddUserDetailTab<UserDocuments>("Documents", DocumentPermissions.Documents.ManageAll, Icons.Material.Outlined.Description, order: 200);
// UserDocuments hat [Parameter] public Guid UserId { get; set; }
```

Hinzugefügte Reiter folgen einander nach `order`; der Reiter *Dateien* der Bibliothek hat 100.

Jedes Häkchen und jedes Entfernen speichert sofort für sich. Die Änderung erscheint, bevor der Server antwortet, die Speichervorgänge laufen nacheinander im Hintergrund, und die Seite bleibt bedienbar, ein Administrator kann also zehn Gruppen hintereinander anhaken. Im Reiter Gruppen folgen die Chips den Klicks sofort, die Änderung eines anderen Administrators erscheint als Chip und Häkchen. Ein Speichern, das der Server ablehnt, nimmt nur sein eigenes Element zurück, und die Snackbar nennt den Grund. Jeder Klick schickt eine Änderung, nicht die ganze Liste: `POST`/`DELETE /api/v1/identity/users/{id}/roles/{roleId}`, `POST /api/v1/identity/groups/{id}/members/add` und `remove`, `POST`/`DELETE /api/v1/identity/permissions/grants/User/{id}/{name}`. Zwei Administratoren am selben Benutzer setzen einander deshalb nie etwas zurück, und die offenen Reiter laden neu, sobald jemand Rollen, Gruppen oder Berechtigungen ändert (`RealtimeTopics.TenantPermissions`). `GET /api/v1/identity/users/{id}/permissions/sources` liefert die Berechtigungen mit Herkunft (`UserPermissionsDto`, `Identity.Users.View`); `ICoworkeeApi` hat `AddUserRoleAsync`, `RemoveUserRoleAsync`, `AddGrantAsync`, `RemoveGrantAsync` und `GetUserPermissionsAsync`.

Die Reiter sind eigene Komponenten in `Coworkee.Client.Blazor.Components.Users`, die nur die Id des Benutzers brauchen; eine App setzt sie also überall ein, auf einer Seite oder in einem Dialog:

```razor
<UserRolesTab UserId="userId" />
<UserGroupsTab UserId="userId" />
<UserPermissionsTab UserId="userId" />
```

```csharp
await dialogs.ShowComponentInDialogAsync<UserGroupsTab>("Gruppen", string.Empty, t => t.UserId = userId, await EditDialogExtensions.SideSheetAsync());
```

## Als anderer Benutzer anmelden

Der Support sieht, was ein Benutzer sieht, ohne sein Passwort zu kennen: *Anmelden als* in der Benutzerliste und auf der Seite des Benutzers braucht `Identity.Users.Impersonate` („Sign in as other users“, enthält `Users.View`, ist nicht Teil von `Users.Manage`). Ziel ist ein anderer aktiver, nicht gesperrter Benutzer desselben Mandanten, und wer schon als jemand anderes angemeldet ist, kann das nicht noch einmal. Das Ziel hat **keine Berechtigung, die dem Aufrufer fehlt**: effektive Berechtigungen aller Rollen auf beiden Seiten, gleich welche Rolle einer als aktive Rolle gewählt hat. Eine Berechtigung auf eine einzelne Ressource (`ResourcePermission`) zählt, es sei denn, der Aufrufer hat sie global oder auf derselben Ressource. Jede Gruppe, in der das Ziel direkt Mitglied ist, muss in den Gruppen des Aufrufers oder ihren Teilbäumen liegen (auch wenn Mitgliedschaften nicht [in die Daten der Untergruppen reichen](#reicht-eine-mitgliedschaft-in-die-untergruppen)); `Identity.Groups.ScopeAll` hebt das auf. Ein Support-Benutzer einer Kundengruppe meldet sich also nicht als Benutzer einer anderen an, ein Mitglied einer übergeordneten Gruppe aber als Mitglieder ihrer Untergruppen. Die API prüft das beim Ausstellen des Tickets (`POST /api/v1/identity/users/{id}/impersonation`, `ICoworkeeApi.StartImpersonationAsync`), der Auth-Server noch einmal beim Einlösen und bei jeder Autorisierung und jedem Token-Refresh der Übernahme.

Das Ticket gilt eine Minute und nur für den angemeldeten Benutzer, der es angefordert hat. Es steht im Query-String (`/bff/impersonate?ticket=...` zur Auth-Server-Seite `/Account/Impersonate`), Request-Logs und der Browserverlauf können es also enthalten; außerhalb der Anmeldung des Aufrufers ist es wertlos, nach einer Minute ohnehin. Der Auth-Server meldet den Browser als Zielbenutzer an und kehrt über `/bff/login` zurück, sodass auch die Sitzung der App wechselt. Ab dann hat jedes Token den Zielbenutzer als `sub` und dazu `impersonator` (Benutzer-ID) und `impersonator_name`, das Access Token außerdem `impersonator_stamp` (ein Hash des Security Stamps des Aufrufers) und `impersonation_started`. `ICurrentUser.ImpersonatorId` liest das in der API, und das Änderungsprotokoll hält es neben dem Benutzer fest (`AuditEntry.ImpersonatorId`, „angemeldet durch“ auf der Protokollseite, `GET /api/v1/audit?impersonatorId=...`). Hintergrundjobs, Outbox-Nachrichten, Integrationsereignisse und vom Benutzer gestartete Elsa-Workflows tragen es weiter (`JobEnvelope`, `OutboxMessage`, `IntegrationMessage`, `ImpersonatedUser(userId, tenantId, impersonatorId)`), sodass auch ihre Änderungen den Aufrufer nennen. Die App-Leiste zeigt, wer als der Benutzer angemeldet ist; *Zurück zu meinem Konto* im Benutzermenü (`/bff/stop-impersonation` zu `/Account/StopImpersonation`) widerruft die Refresh Tokens der Übernahme und meldet den ursprünglichen Benutzer wieder an, dauerhaft, wenn seine eigene Anmeldung dauerhaft war. Beginn und Ende werden geloggt.

Die Übernahme endet bei der nächsten Autorisierung oder dem nächsten Token-Refresh, ihre Tokens werden widerrufen und der Browser abgemeldet, wenn:

- der Aufrufer sich überall abmeldet, ein neues Passwort bekommt, gesperrt oder deaktiviert wird (sein Security Stamp passt nicht mehr zu `impersonator_stamp`); *Zurück zu meinem Konto* meldet den Browser dann ab statt an;
- die Regeln nicht mehr gelten: der Aufrufer hat `Identity.Users.Impersonate` verloren, das Ziel hat eine Berechtigung, Gruppe oder Ressourcen-Berechtigung bekommen, die dem Aufrufer fehlt, oder wurde gesperrt;
- sie länger dauert als `Coworkee:Auth:MaxImpersonationDuration` (`AuthServerOptions.MaxImpersonationDuration`, standardmäßig 8 Stunden).

Die Regeln laufen bei jeder Autorisierung und jedem Refresh erneut: ein paar Abfragen je Refresh einer übernommenen Sitzung, nichts für andere Sitzungen.

Wann immer der Auth-Server eine Übernahme beendet (*Zurück zu meinem Konto*, Ablauf, eine Regel, die nicht mehr gilt, Abmelden dort), schreibt er `ImpersonationEnded(TargetId, ImpersonatorId, SessionId)` in die Outbox. Der Host, der die Outbox abarbeitet (die API), schickt `ImpersonationEnded` mit einem `ImpersonationEndedPayload` auf das Topic der übernehmenden Anmeldung, `session:{sid}` (`RealtimeTopics.Session`), ihre anderen Tabs und Apps erfahren es also sofort statt bei ihrem nächsten Token-Refresh. Nur eine Verbindung, deren Token diese `sid` trägt, darf dem Topic folgen, die eigenen Sitzungen des Ziels erfahren also nichts von der Übernahme oder davon, wer sie gemacht hat. Tokens und ID-Token tragen die `sid`, der BFF gibt sie weiter (`BffUserDto.SessionId`), und `SessionGuard` im Blazor-Layout folgt während einer Übernahme dem Topic seiner Sitzung und meldet sich neu an (`/bff/login`). Eine Single-Page-App folgt `session:{sid}` ihres eigenen Access Tokens genauso.

Nur Clients mit `AllowImpersonation` (`Coworkee:Auth:Clients:<n>:AllowImpersonation`, standardmäßig aus) bedienen eine Übernahme, auch beim Refresh; die anderen, etwa Grafana, Kibana oder AirWorks, antworten mit `access_denied`. Im App-Host schaltet `AddWeb` es für den Web-Client ein. Ein Aufrufer stimmt nie für den Benutzer zu: Ein Client mit expliziter Zustimmung, die der Benutzer nicht selbst erteilt hat, antwortet mit `consent_required`, und die Zustimmungsseite mit 403.

Währenddessen antworten die Kontoseiten des Auth-Servers (Passwort, Zwei-Schritt-Verifizierung, Passkeys, Anwendungen, die erzwungene Passwortänderung und die Zustimmungsseite) mit 403, Abmelden am Auth-Server (`/Account/Logout`, End Session) widerruft die Tokens der Übernahme, und mit `[NotWhileImpersonating]` markierte Requests werden abgelehnt (`auth.impersonating`): die eigene E-Mail-Adresse oder das eigene Passwort ändern, API-Schlüssel anlegen, persönliche Daten exportieren, das Konto löschen, die aktive Rolle wählen sowie Webhooks und Bericht-Abonnements anlegen oder ändern. Die Prüfung gilt auch in Jobs und Handlern, die für den Benutzer handeln. Eigene Requests dieser Art markierst du genauso. Access Tokens aus der Übernahme bleiben bis zu ihrem Ablauf gültig (`AccessTokenLifetime`, standardmäßig 15 Minuten), also höchstens so lange nach *Zurück zu meinem Konto*, der BFF hält sie aber nicht mehr. Die Übernahme bleibt innerhalb eines Mandanten. Ressourcen-Einschränkungen (`IResourceRestriction`), die dem Aufrufer Zugriff wieder nehmen, werden nicht verglichen: Als der Benutzer sieht er, was der Benutzer sieht. Mit `ISystemDispatcher` ausgelöste Arbeit läuft als System und nennt den Aufrufer nicht.

## Gruppenbaum und Geltungsbereich

Gruppen bilden pro Mandant einen Baum und können so Organisationseinheiten sein: Kunden, Tochtergesellschaften, Filialen. Eine Gruppe hat eine optionale übergeordnete Gruppe und einen `Code`, einen Pfad aus 5-stelligen Segmenten (`00001.00003`), den nur die Handler pflegen. Du legst eine Gruppe unter einer übergeordneten an, verschiebst sie (`PUT /api/v1/identity/groups/{id}/parent`, der Teilbaum zieht mit) oder löschst sie, womit auch ihre Untergruppen verschwinden. Namen sind unter Geschwistern eindeutig, die Tiefe ist auf 16 begrenzt. Gruppen einer bestehenden App werden zu Wurzeln; der Migrationshost vergibt ihre Codes beim nächsten Lauf.

Benutzer sind Mitglied in beliebig vielen Gruppen. **Einheiten vergeben von sich aus nichts**: Eine Gruppe bestimmt nur, was ein Benutzer sieht. Gruppen können weiterhin Rollen tragen (Reiter Rollen), aber die Rolle einer übergeordneten Gruppe erben ihre Untergruppen nicht. Mitglieder werden mit `Identity.Groups.ManageMembers` (in `Identity.Groups.Manage` enthalten) hinzugefügt, entfernt oder alle auf einmal in eine andere Gruppe verschoben. *Mitglied hinzufügen* im Reiter Mitglieder öffnet die [Benutzerauswahl](../fundamentals/event-targets.md#benutzer-wahlen-in-blazor) ohne *Alle, auf die der Filter passt*: Sie bietet nur Benutzer an, die noch keine Mitglieder sind, nimmt mehrere auf einmal (Suche, Facetten, *Benutzer hinzufügen*) und fügt sie mit einem Aufruf hinzu, wenn du auf *Hinzufügen (n)* klickst (`POST /api/v1/identity/groups/{id}/members/add`, `ICoworkeeApi.AddGroupMembersAsync`). `Identity.Groups.ScopeAll` („Work in any group") macht jede Gruppe des Mandanten zugänglich, für Operatoren ohne eigene Einheit; Administratoren mit allen Berechtigungen haben sie. Die Baum-Endpunkte (`/groups/children`, `/groups/tree`) akzeptieren `Groups.View` oder `ScopeAll`.

Sind Einheiten Kunden, beschränkt `Coworkee:Identity:GroupScopedAdministration` Verwalter ohne `ScopeAll` auf ihre Gruppen, deren Untergruppen und Mitglieder: Die Seiten Benutzer und Gruppen, der Gruppenbaum (er beginnt bei den obersten Gruppen ihrer Reichweite), der Dialog *Neuer Benutzer* (der neue Benutzer tritt einer ihrer Gruppen bei), OData, Suche und KI-Werkzeuge zeigen nur diese, und Benutzer, die auch zu einer anderen Einheit gehören, ändert nur, wer alle ihre Gruppen erreicht. Siehe [gruppenbezogene Verwaltung](../security/permissions.md#gruppenbezogene-verwaltung).

Welche Zeilen die Mitglieder einer Gruppe sehen, lässt sich mit [Datenfiltern](data-filters.de.md) weiter einschränken: Filter pro Gruppe und Rolle, die Benutzer nie sehen.

Auf der Gruppenseite lädt der Baum bei Bedarf nach, mit Suche, Zählern und den Reitern Allgemein, Mitglieder und Rollen. `?group={id}` springt direkt zu einer Gruppe. Apps ergänzen eigene Reiter:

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
| `ActiveAsync` | genau die ausgewählten Gruppen (eine Obergruppe allein ist nur diese Gruppe); `AccessibleAsync`, wenn nichts ausgewählt ist |
| `NodesAsync`, `AncestorsAsync` | `GroupNode(Id, ParentId, Code, Name)` von Gruppen oder der Pfad über einer Gruppe (Wurzel zuerst) |

#### Reicht eine Mitgliedschaft in die Untergruppen?

Die Einstellung `Groups.MembershipIncludesSubgroups` (*Mitgliedschaft umfasst die Untergruppen*, Gruppe *Gruppen*, Bereiche `Global` und `Tenant`, definiert vom Account-Modul) entscheidet, ob ein Mitglied einer Gruppe auch in ihren Untergruppen arbeitet. Sie ist standardmäßig an: Ein Mitglied von P erreicht P mit dem ganzen Teilbaum. Ist sie aus, ist `AccessibleAsync` nur die Mitgliedschaften: Ein Mitglied von P und seinem Kind C arbeitet in genau P und C, nie in den anderen Kindern von P, und sieht ohne Auswahl nur die Zeilen von P und C. Alles, was auf `AccessibleAsync`, `SelectedAsync` und `ActiveAsync` aufbaut, folgt: der Picker und *Alle meine Gruppen*, der Gruppenteil der Datenfilter, gecachte Abfragen, lokale Kopien, Berichte (Sichtbarkeit und die Gruppen, für die ein Bericht freigegeben werden kann), Exporte und `GET /groups/{id}/subtree`. Eine gespeicherte Auswahl einer nicht mehr erreichbaren Gruppe wird ignoriert. `ScopeAll` erreicht weiter jede Gruppe.

Die Einstellung ändert den Datenzugriff, nicht die Verwaltung. Auch wenn sie aus ist, verwaltet ein Gruppenverwalter oder Besitzer von P weiter die Untergruppen von P und deren Mitglieder ([gruppenbezogene Verwaltung](../security/permissions.md#gruppenbezogene-verwaltung), Datenfilter der Untergruppen), *Anmelden als* erreicht weiter Mitglieder der Untergruppen, ein Event-Ziel `Group(P)` benachrichtigt weiter die Mitglieder der Untergruppen von P, und die Datenfilter von P gelten weiter für C.

Eine App setzt ihren eigenen Standardwert in der Konfiguration, `Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups`; Administratoren können ihn auf der Einstellungsseite trotzdem ändern (Reiter System, pro Mandant im Reiter Mandant):

```json title="appsettings.json des API-Hosts"
{ "Coworkee": { "Settings": { "Defaults": { "Groups.MembershipIncludesSubgroups": "false" } } } }
```

```csharp title="Program.cs des API-Hosts, vor builder.Build()"
builder.Configuration["Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups"] = "false";
```

Eine Änderung erreicht alle sofort: Das Account-Modul veröffentlicht das Berechtigungs-Topic (`global:permissions` für den Systemwert, `tenant:permissions` für den eines Mandanten), auf das `GroupScopeState` die Gruppen des Benutzers neu lädt, und das Datenfilter-Signal, auf das offene Tabellen, Berichte und lokale Kopien neu laden. Server-Caches haben die aktiven Gruppen selbst im Schlüssel und liefern daher nie den alten Bereich. Ohne Account-Modul gibt es die Einstellung nicht, und Mitgliedschaften reichen in ihre Untergruppen; ein eigenes `ISubgroupMembershipSwitch` (`Coworkee.Identity.Groups`) entscheidet anders.

Die Auswahl im Picker der App-Leiste speichert der Server pro Benutzer (`cw.GroupSelections`): Nichts ausgewählt heißt alles, was der Benutzer erreicht; einzelne Gruppen ausgewählt heißt genau diese, eine Obergruppe ohne ihre Untergruppen, sofern diese nicht mitgewählt sind. Der Schalter *Untergruppen einbeziehen* des Pickers (standardmäßig an, pro Benutzer im Browser gemerkt) wählt oder löscht den ganzen Teilbaum mit einem Klick; `GET /api/v1/identity/groups/{id}/subtree` (`ICoworkeeApi.GetGroupSubtreeIdsAsync`) liefert die Ids der Untergruppen im Zugriff des Aufrufers. Eine neue Gruppe kommt in die gespeicherte Auswahl der Benutzer, die ihre Obergruppe und alle anderen Kinder der Obergruppe halten (ein ganz ausgewählter Teilbaum), nicht in die der Benutzer, die eine Obergruppe mit Kindern allein gewählt haben; eine ausgewählte Gruppe ohne Untergruppen zählt als ganzer Teilbaum, ihre erste Untergruppe kommt also hinzu. Nur das Anlegen fügt hinzu: Das Verschieben einer Gruppe unter eine ausgewählte tut es nicht, und Gruppen aus dem Gruppenimport bleiben außen vor. *Alle auswählen* ohne Suche kehrt zur leeren Auswahl zurück (alle erreichbaren Gruppen), mit Suche fügt es die Treffer hinzu und bei eingeschaltetem Schalter ihre Untergruppen (nicht im nachladenden Baum von `Identity.Groups.ScopeAll`, der nur die Treffer hinzufügt). Früher gespeicherte Auswahlen und Gruppen von Export-Zeitplänen wandelt der Seed einmalig um (`GroupSelection.Exact`, `ExportSchedule.GroupsExact`) und ergänzt ihre Untergruppen, die Benutzer behalten also ihre Daten; wer den Zugriff auf eine gespeicherte Obergruppe verloren hat, aber noch eines ihrer Kinder erreicht, sieht danach den Teilbaum dieses Kindes statt aller erreichbaren Gruppen und wählt seine Gruppen einmal neu. Eine Auswahl erweitert nie den Zugriff, und eine veraltete (Mitgliedschaft entfernt) wird ignoriert. Sie gilt nur für interaktive Anmeldungen; persönliche API-Schlüssel, MCP, Service-Clients und Hintergrundjobs sehen `AccessibleAsync`. Ohne Benutzer sind alle Listen leer; Ausnahmen (etwa eine Berechtigung „alles sehen") regelt die App. Auswahlen eines Benutzers, die gleichzeitig ankommen (ein Browser schickt seine erste zweimal), werden nacheinander gespeichert: Beide gelingen, die spätere bleibt, nie eine Mischung aus beiden.

Apps schränken ihre Zeilen mit einem Filter ein, der einmal gegen `ActiveAsync` geschrieben wird:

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

Die Auswahl bestimmt, was **Listen** zeigen, nicht, was ein Benutzer öffnen darf. Die Bibliothek schränkt Collections, `$count`, Facetten, Suche, Export, `QueryData`, Client-Entitäten und Berichte nach der Auswahl ein. Lesezugriffe per Schlüssel, die Prüfungen für Anhänge und Social-Funktionen (`VisibleIdsAsync`, also auch die Tag-Verknüpfungszähler), Verlauf, Import-Abgleich, Workflow-Sichtbarkeit und Webhooks laufen ohne Einschränkung, ein Link auf einen Datensatz einer anderen Einheit öffnet sich also weiter. Eigener Code, der Zugriff statt Auflistung meint, wird in `using (GroupScope.Unnarrowed())` gepackt. In der Oberfläche gestartete Exporte halten die Auswahl zum Zeitpunkt der Anforderung fest und der Job läuft unter `GroupScope.Selection(ids)`; sind bis dahin alle festgehaltenen Gruppen veraltet, fällt die Datei auf alles Zugängliche zurück. Der Client-Entity-Spiegel folgt der Auswahl (`IClientEntityPartitionPart`), eine Änderung synchronisiert also die Browser-Kopie neu.

`<GroupScopePicker />` setzt du selbst in die App-Leiste; das Template-Layout enthält ihn nicht, und er blendet sich für Benutzer ohne zugängliche Gruppen aus. Seine Häkchen sind ein Entwurf: Die Auswahl wird einmal gespeichert, wenn die Liste schließt (ein Klick daneben oder erneut auf den Button), und der Button zeigt das Speichern. Es gibt keinen Übernehmen- oder Abbrechen-Button. „Alle auswählen“ hakt jede Gruppe an, die die Liste zeigt (mit Suche: die Treffer, nicht ihre Vorfahren), und behält die Häkchen von vorher; „Alle abwählen“ entfernt sie, das ist „Alle meine Gruppen“ (eine leere Auswahl grenzt nichts ein). Mit `ScopeAll` kann „Alle auswählen“ Tausende Gruppen anhaken; `SelectGroups` nimmt sie in einer Anfrage an. Die Suche bleibt sichtbar, während die Liste scrollt. Datentabellen laden bei einer Änderung der Auswahl neu (`GroupScopeState`). Ebenso live, wenn sich die Gruppen ändern, die der Benutzer wählen darf: Ein Administrator fügt eine Mitgliedschaft hinzu oder entfernt sie, verschiebt oder löscht eine Gruppe. `GroupScopeState` folgt dem Berechtigungs-Topic des Mandanten (`RealtimeTopics.TenantPermissions`), lädt die Gruppen des Benutzers einmal pro Schub neu und verwirft nur dann, wenn sie oder die gespeicherte Auswahl sich geändert haben, die Client-Kopien des alten Bereichs und löst `Changed` aus; eine entfernte Gruppe verschwindet aus der Auswahl und ihre Zeilen aus Tabellen und Kopien. Und `IClientDataCache` ist die Schnittstelle für eigene clientseitige Caches.

Der Gruppenbaum (Gruppenseite, Auswahl, Gruppen-Auswahldialog) ist eine virtualisierte Liste von Zeilen (`MudVirtualize`, feste Zeilenhöhe von `GroupTree.RowHeight` Pixeln, nach Tiefe eingerückt): Alle obersten Gruppen laden in einem Aufruf, Kinder beim Aufklappen, und nur die sichtbaren Zeilen werden gerendert, Tausende oberste Gruppen (ein Import) scrollen also frei, ohne Seiten und ohne „Weitere anzeigen“. Eine Suche zeigt ihre Treffer mit ihren Vorfahren in derselben Liste. Ein Klick auf eine Zeile wählt sie (in der Auswahl: hakt sie an); Enter ebenso, die Pfeiltasten klappen auf und zu. Ein Deep Link scrollt die gewählte Gruppe ins Bild. Ein Balken zeigt, während der Baum oder die gewählte Gruppe lädt. `ListStyle` (z. B. `max-height:60vh;overflow:auto`) gibt dem Baum einen Scrollbereich unter dem Suchfeld, das sichtbar bleibt.

Der Gruppenimport (`Groups.Manage`) nimmt `Name`, `Description` und `ParentPath` („Kunde A/Hamburg") und ist ein Upsert über den Pfad: Eine Gruppe dieses Namens an diesem Pfad bekommt ihre Beschreibung aktualisiert, sonst wird sie angelegt. Fehlende Eltern werden nicht implizit angelegt (eine frühere Zeile derselben Datei kann sie anlegen); ein unbekanntes Elternteil ist eine Fehlerzeile. Ein `/` im Namen ist per Pfad nicht ansprechbar, leere Pfadsegmente werden ignoriert, eine leere Beschreibung löscht eine vorhandene nicht, und ein Probelauf kann unbekannte Pfade nicht melden (der echte Lauf schon). Die Gruppenseite hat Schaltflächen für Import und Export; das Set `Groups` hat ein berechnetes `ParentPath`, und der Export schreibt `Name`, `Description` und `ParentPath` in Baumreihenfolge, so dass sich ein Export wieder importieren lässt, etwa in einen anderen Mandanten. Das Users-OData-Set liefert `Groups` (die Mitgliedschaften des Benutzers) für Filter wie `Groups/any(m: m/GroupId eq {id})`. Das Set `Groups` enthält `Roles`, aber keine Mitgliederliste, denn eine Gruppe kann Tausende Mitglieder haben: Gezählt oder gelistet werden sie auf `Users` mit diesem Filter.

### Besitzer, Standardgruppe und Standardrolle

**Besitzer** („Account Owner") sind Mitglieder, die im Reiter Mitglieder markiert werden (Stern, `Identity.Groups.ManageMembers`) oder mit `PUT /api/v1/identity/groups/{id}/owners` (`ICoworkeeApi.SetGroupOwnersAsync`). Die Liste ersetzt die Besitzer; Besitzer, die noch keine Mitglieder sind, treten der Gruppe bei, und wer die Gruppe verlässt, ist auch nicht mehr Besitzer. Das Verschieben von Mitgliedern nimmt den Besitz nicht mit. `GroupDto.OwnerIds` listet sie, OData findet sie mit `Users?$filter=Groups/any(m: m/GroupId eq {id} and m/IsOwner)`, und Servercode fragt `IGroupScope.OwnersAsync(groupId)`, etwa für Empfänger von Benachrichtigungen:

```csharp
await notifier.NotifyAsync(await scope.OwnersAsync(groupId, ct), "booking.created", "New booking", text, link, ct);
```

Die **Standardgruppe** ist die Gruppe, der neue Benutzer beitreten. Pro Mandant kann es eine geben (ein gefilterter eindeutiger Index auf `cw.Groups` sorgt dafür; von zwei gleichzeitigen Änderungen kann eine 409 `identity.default_group_conflict` bekommen; in einer Transaktion des Aufrufers wird der Datenbankfehler stattdessen geworfen): der Schalter *Standardgruppe für neue Benutzer* im Reiter Allgemein (`Identity.Groups.Manage`), `PUT /api/v1/identity/groups/default` mit `{ "groupId": ... }` (null hebt sie auf) oder `ICoworkeeApi.SetDefaultGroupAsync`. Ihre Id darf jeder angemeldete Benutzer lesen (`GET /api/v1/identity/groups/default`, `ICoworkeeApi.GetDefaultGroupIdAsync`, `IGroupScope.DefaultGroupIdAsync`). Der Seed legt sie über ihren Namen an:

```csharp
services.AddCoworkeeIdentitySeed(seed =>
{
    seed.DefaultGroup = "Default Organization Unit";
    seed.Roles.Add(new SeedRole("Customer", "Every new user", [ShipmentPermissions.Shipments.View]) { IsDefault = true });
});
```

Eine **Standardrolle** (`Role.IsDefault`, *Wird neuen Benutzern zugewiesen* auf der Rollenseite, `RoleRequest.IsDefault`; null behält den Wert) bekommt jeder neue Benutzer. Systemrollen können keine Standardrolle sein. Wer das Kennzeichen (oder *In der Registrierung angeboten*) einschaltet, braucht `Identity.Users.Manage` und jede Berechtigung der Rolle; sonst scheitert die Anfrage mit 403 (`identity.role_offer_more_permissions`). Eine Rolle, die das Kennzeichen schon hat, lässt sich allein mit `Roles.Manage` umbenennen. Dieselbe Regel gilt für alles andere, was neue Benutzer bekommen: eine Gruppe zur Standardgruppe machen (ihre Rollen und eigenen Berechtigungen), der Standardgruppe Rollen hinzufügen und einer Standardrolle, einer in der Registrierung angebotenen Rolle, einer Rolle der Standardgruppe oder der Standardgruppe selbst Berechtigungen hinzufügen. Der Aufrufer braucht `Identity.Users.Manage` und muss halten, was er weitergibt, so dass `Groups.Manage` oder `Permissions.Manage` allein nicht mehr weitergeben kann, als der Aufrufer hat. Rollen und Berechtigungen anderswo hinzufügen oder entfernen braucht die beteiligten Berechtigungen ebenso ([Berechtigungen weitergeben](../security/permissions.md#andere-konten-und-berechtigungen-weitergeben)); einem bestehenden Benutzer eine Standardrolle oder die Standardgruppe geben nicht.

Beides gilt für **jeden Weg, auf dem ein Benutzer entsteht**: *Benutzer anlegen*, Selbstregistrierung, der Abschluss einer externen Registrierung, das erste Single Sign-on, der Seed und sein Abgleich in der Entwicklung, der erste Administrator eines neuen Mandanten und App-Code, der Benutzer über `UserManager` oder `CreateUser` anlegt (etwa ein Import). Globale Standardrollen gelten in jedem Mandanten, Mandantenrollen in ihrem eigenen. In die Standardgruppe kommt ein neuer Benutzer nur, wenn er beim selben Speichern keiner anderen Gruppe beitritt. Vorhandene Benutzer bleiben unverändert, wenn eine Rolle oder Gruppe zum Standard wird.

Für `IGroupScope` ist die Standardgruppe eine **gewöhnliche Gruppe**: Ihre Mitglieder haben sie in ihren Mitgliedschaften, erreichbaren und aktiven Gruppen. Die Bibliothek verbirgt darin nichts. Eine App, deren in der Standardgruppe gebuchte Datensätze nur ihr Ersteller sehen soll, ergänzt das in ihrem Filter:

```csharp
var ids = (await scope.ActiveAsync(ct)).ToList();
var standard = await scope.DefaultGroupIdAsync(ct);
return query.Where(s => EF.Parameter(ids).Contains(s.GroupId) && (s.GroupId != standard || s.CreatedBy == user.UserId));
```

!!! warning "Echtzeit und Einheiten als Kunden"
    `[Realtime]` sendet `type:X` weiterhin an alle mit der Ansichts-Berechtigung. Sind Einheiten Kunden in einem Mandanten, sehen Clients anderer Einheiten die IDs und geänderten Eigenschaftsnamen von Datensätzen, die sie nicht öffnen dürfen (und laden neu). Themen pro Gruppe sind ein Folgeschritt.

Workflow-Genehmiger, Mail an eine Gruppe, Ressourcenberechtigungen, Gruppenrollen und Besitzer verwenden die **direkte** Mitgliedschaft, nicht den Baum.

## Keycloak und andere Anbieter

Jeder OpenID-Connect-Anbieter kann Benutzer anmelden, jeder bekommt einen Abschnitt unter `Coworkee:Auth:External:Providers`. Mit einem bestehenden Konto verknüpft wird eine externe Anmeldung nur, wenn der Anbieter die E-Mail-Adresse als bestätigt meldet (oder mit `TrustEmail` konfiguriert ist). In der Entwicklung startet `options.UseKeycloak()` im Aspire-App-Host ein Keycloak mit einem Realm, der dieselben Benutzer und Passwörter hat wie die Anwendung.

Ob man sich per Passwort, über [Anmeldeanbieter](../security/sign-in-providers.md) (Google, Microsoft, Entra ID, Apple, GitHub und weitere, auch von Administratoren zur Laufzeit hinzugefügt) oder auf beiden Wegen anmeldet, regelt die Einstellung `Auth.SignInMethods`, auch im laufenden Betrieb. Die Selbstregistrierung (aus, solange `Account.AllowRegistration` nicht gesetzt ist; neue Konten landen immer im System-Mandanten, einen Schalter je Mandant gibt es nicht) kann eine Freischaltung durch einen Administrator verlangen, dazu eine bestätigte Adresse, erlaubte Adressmuster und hochgeladene Dokumente. Auch die Passwortregeln sind Einstellungen, bis hin zu einem Verlauf von 24 Passwörtern, und jedes Passwortfeld nennt die gerade geltenden Regeln.

[Passkeys](../security/passkeys.md) (WebAuthn) melden ohne Passwort an und überspringen die Zwei-Schritt-Verifizierung; Benutzer verwalten bis zu 20 auf der Kontoseite, Administratoren können alle eines Benutzers entfernen, und `Account.Passkeys.Enabled` schaltet sie ab. Single-Page-Apps anderer Origins melden sich als öffentliche Clients mit PKCE an (`app.AddSpaClient(...)` im [AppHost](../hosting/aspire.md#single-page-apps)) und rufen die API unter der CORS-Policy von `Coworkee:Cors:Origins` auf ([CORS](../security/clients.md#aufrufe-von-anderen-origins-cors)).

## Schlüssel und persönliche Daten

Skripte und KI-Clients nutzen persönliche API-Schlüssel: `cwk_` plus 64 Hex-Zeichen, einmal angezeigt, als SHA-256-Hash gespeichert, bis zu einem Jahr gültig (der Dialog bietet 7 bis 365 Tage). Ein Schlüssel hat nie mehr Rechte als sein Benutzer im Moment, und seine Scopes schränken ihn weiter ein; nimmst du dem Benutzer eine Rolle weg, ist sie beim nächsten Request auch beim Schlüssel weg.

Module, die Daten über eine Person speichern, implementieren `IPersonalDataContributor`. Über den Reiter *Datenschutz* der Kontoseite lädt man dann alles als `personal-data.json` herunter oder löscht das Konto. Darüber listet *Erlaubte Websites* die Websites, die der Benutzer auf der Anmeldeseite der Web-Komponenten erlaubt hat, jede mit *Widerrufen*; die Liste aktualisiert sich live, auch wenn eine Website in einem anderen Tab erlaubt wird. Jede Zustimmung ist ein Client-Wert des Benutzers: der Schlüssel `widgets.consent.` plus ein Hash der Herkunft der Website, der Wert die Herkunft selbst (`https://shop.example.com`). Widerrufen löscht den Wert, und die Website fragt bei der nächsten Anmeldung dort erneut.

**Stand:** Version 0.0.1.x, Namen können sich hier zwischen Releases noch ändern; was anzupassen ist, steht im [Änderungsprotokoll](../reference/changelog.md).

Referenz: [Anmeldung und Keycloak](../security/authentication.md), [Berechtigungen](../security/permissions.md), [Registrierung und Anmelderegeln](../security/registration.md), [Clients, Sitzungen und Passwortregeln](../security/clients.md), [Anmeldeseiten](../security/sign-in-pages.md), [API-Schlüssel](../security/api-keys.md), [Datenschutz](../security/privacy.md).
