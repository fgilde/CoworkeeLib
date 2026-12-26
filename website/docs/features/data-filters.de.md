---
title: "Gestaffelte Datenfilter für ASP.NET-Core- und Blazor-Apps"
description: "Administratoren legen pro Entity-Set Filter auf vier Ebenen fest (System, Mandant, Gruppe, Rolle), die Benutzer nie sehen: Zusammenspiel, Details und verknüpfte Sets, Realtime und Admin-Oberfläche."
---

# Gestaffelte Datenfilter

Administratoren legen pro Entity-Set Filter fest, die immer gelten und die Benutzer nie sehen. Es gibt vier Ebenen: **System**, **Mandant**, **Gruppe** und **Rolle**. Die eigenen Filter, Facetten und Zähler eines Benutzers arbeiten nur mit den Zeilen, die übrig bleiben. Dass Zeilen fehlen, erfährt der Benutzer nicht, denn Zähler, Facetten, Suche und Paging werden auf den gefilterten Zeilen berechnet.

Die Filter gelten überall, wo die Bibliothek entscheidet, welche Zeilen ein Benutzer sehen darf: OData-Listen und `$count`, `$expand`-Ziele, Client-Entities (lokale Kopien, Snapshots und Deltas), globale Suche, dynamische Berichte und Exporte. Ist für ein Set kein Filter eingerichtet, kommt kein zusätzliches `Where` dazu. Um das festzustellen, schlägt der Server die Filter des Mandanten im Cache nach (bei kaltem Cache und innerhalb einer Transaktion in der Datenbank).

## Die vier Ebenen

| Ebene | Gilt für | Geschrieben mit |
|---|---|---|
| System | jeder Mandant | `DataFilters.ManageSystem` (nur im System-Mandanten) |
| Mandant | der eigene Mandant | `DataFilters.ManageTenant` |
| Gruppe | Mitglieder einer Gruppe (und ihrer Untergruppen) | `DataFilters.ManageGroups` |
| Rolle | Benutzer, die in einer Rolle arbeiten | `DataFilters.ManageRoles` |

`DataFilters.Bypass` („alle Zeilen sehen“) schaltet für den Inhaber die Ebenen Mandant, Gruppe und Rolle ab, und auch die Systemebene, wenn er zum System-Mandanten gehört. Die eingebaute Rolle Admin hat jede definierte Berechtigung, also haben die Administratoren jedes Mandanten Bypass. Sie sehen die Daten ihres Mandanten ohne dessen eigene Filter, die Systemfilter gelten für sie aber weiter. Nur die Administratoren des System-Mandanten sehen die ungefilterten Daten.

Filter werden als `QueryGroup` des [`QueryBuilder`](data.md) gespeichert und auf dem Server in `$filter` übersetzt. Beim Speichern wird ein Filter gegen das Modell des Sets geprüft. Er wird abgelehnt, wenn er eine Eigenschaft verwendet, die der speichernde Administrator nicht lesen darf (`HideUnless`).

## So greifen die Ebenen ineinander

System, Mandant und die aktiven Rollen des Benutzers werden mit **UND** verknüpft. Ist der Rollenwechsel an und hat der Benutzer eine Rolle gewählt, ist nur diese aktiv. Sonst sind alle Rollen des Benutzers aktiv (direkt und über Gruppen), genau wie der Berechtigungsprüfer sie sieht.

Die Gruppenebene **schränkt nur die Zeilen ein, die über eine Gruppe kommen**. Bei einem Set mit `IGroupRowSource<T>` (siehe unten) ist eine Zeile sichtbar, wenn

```text
NOT rowsOf(aktive Gruppen)
OR rowsOf(Gruppen ohne Filter)
OR (rowsOf(Gi) AND fi ...)
```

In Worten:

- Zeilen, die über keine der aktiven Gruppen zum Benutzer kommen, bleiben dem eigenen Scope der App überlassen.
- Zeilen, die über eine Gruppe ohne Filter kommen, sind sichtbar.
- Zeilen, die über eine Gruppe mit Filtern kommen, müssen deren Filter erfüllen. Der Filter einer Gruppe entfernt nie die Zeilen einer anderen Gruppe.

Filter vererben sich nach unten. Zeilen, die über eine Gruppe kommen, müssen die Filter dieser Gruppe **und** aller übergeordneten Gruppen erfüllen (UND). Eine Untergruppe zeigt also nie mehr, als ihre Obergruppe erlaubt.

Die Gruppenebene entfällt für Benutzer mit `Identity.Groups.ScopeAll`, für Benutzer, die laut der Zeilenquelle der App alles sehen, und für Benutzer ohne Gruppen. Sets ohne `IGroupRowSource<T>` nutzen die Regel „sichtbar, wenn der wirksame Filter mindestens einer Gruppe des Benutzers die Zeile durchlässt“. Hat also eine der Gruppen keinen Filter, sind alle Zeilen sichtbar.

**Beispiel.** Ein Systemfilter auf `ShipmentSummary` behält die Status Complete, Delivered und InProcess. Die Gruppe *Kunde A* behält zusätzlich nur Sendungen aus Hamburg oder Bremen. Die Rolle *Dispatcher* behält nur Complete. Ein Mitglied von Kunde A, das in dieser Rolle arbeitet, sieht abgeschlossene Sendungen von Kunde A aus Hamburg oder Bremen und kann sie wie bisher weiter filtern. Ein Kollege in einer anderen Gruppe verliert wegen des Filters von Kunde A keine Zeile.

## Administratoren: Filter trotzdem anwenden

Manchmal schränken die Datenfilter eines Sets die Zeilen anderer Benutzer ein, aber nicht deine eigenen, weil du `DataFilters.Bypass` oder `Identity.Groups.ScopeAll` hast oder weil du laut der `IGroupRowSource` des Sets alles siehst. Dann zeigt jede `CoworkeeDataTable` über dem Set den Hinweis *Datenfilter gelten für Sie nicht (Administrator).* mit dem Schalter *Trotzdem anwenden*. Der Hinweis erscheint und verschwindet live, wenn sich ein Filter ändert.

Der Schalter gilt für die Sitzung (`DataFilterSwitch`, ein Client-Singleton), und jede offene Tabelle folgt ihm. Solange er an ist, hat jede Anfrage an die eigene API der App (nicht an andere Origins) den Header `X-Coworkee-Apply-Data-Filters: 1`, und der Server wendet die Filter auf dich an wie auf jeden anderen. Das gilt für OData-Listen, Zählungen und Facetten, dynamische Sets und Exporte aus der Tabelle (ein Export, der zum Job wird, behält den Schalter). Ein Download ohne Header verwendet `?applyDataFilters=1`. Lokale Kopien werden nicht benutzt, solange der Schalter an ist, und ihr Abgleich schickt den Header nie mit.

Der Schalter fügt immer nur Filter hinzu. Für Benutzer, für die die Filter ohnehin gelten, ändert er nichts.

![Ein gefiltertes Set für einen Administrator: der Hinweis über der Tabelle, der Schalter an und die Zeilen, die der Filter durchlässt](../assets/screenshots/data-filters-apply-anyway-dark.webp){ .shot loading=lazy }

`GET /api/v1/data-filters/exemption?entitySet=Gadgets` antwortet `{ "exempt": true }`, wenn die Filter des Sets die Zeilen des Benutzers einschränken würden, für ihn aber nicht gelten (false für ein Set, das er nicht lesen darf). Auf dem Server macht `DataFilterScope.Apply()` dasselbe für Code (`DataFilterScope.IsApplied(services)` sagt, ob es an ist), und `DataFilterResolver.IsExemptAsync(set)` beantwortet die Frage.

## Details und Zugriff über den Schlüssel

Jeder Filter hat den Schalter **Gilt auch für Details**, der standardmäßig an ist. Ist er an, antwortet ein Link oder Schlüsselzugriff auf einen herausgefilterten Datensatz mit „nicht gefunden“. Ist er aus, blendet die Liste den Datensatz aus, der Schlüsselzugriff liefert ihn aber noch.

Code, der einen einzelnen Datensatz über den Schlüssel liest, läuft in `DataFilterScope.ByKey()`. Die OData-Pipeline macht das für Schlüsselanfragen und `IODataQueries.GetByKeyAsync` für Schlüsselzugriffe im selben Prozess. Was ein Datensatz expandiert, ist weiter eine Liste und bleibt gefiltert.

```csharp
using (DataFilterScope.ByKey())
{
    var shipment = await visible.FirstOrDefaultAsync(s => s.Id == id, ct);
}
```

## Verknüpfte Sets

Zwei Sets können dieselben Daten mit unterschiedlichen Eigenschaften enthalten (`Shipment` und `ShipmentSummary`). Auf der Admin-Seite verknüpfst du solche Sets über ihren gemeinsamen Schlüssel: *(Set, Eigenschaft) → Zielset*. Den Filter schreibst du dann nur einmal, auf dem Set, das die Eigenschaften hat. Ein verknüpftes Set wird über den Schlüssel eingeschränkt: Eine `Shipment`-Zeile ist nur sichtbar, wenn die `ShipmentSummary`-Zeile mit demselben Schlüssel die Filter des Ziels erfüllt (und dessen eigene Verknüpfung, Ketten funktionieren also).

Beide Sets müssen im selben `DbContext` liegen, die Eigenschaft muss den Typ des Schlüssels des Ziels haben, und eine Kette von Verknüpfungen darf nicht zu einem Set zurückführen, das schon in ihr vorkommt. Sonst lässt sich die Verknüpfung nicht speichern. Gibt es das Ziel, die Eigenschaft oder den Schlüssel einer Verknüpfung nicht mehr, zeigt das verknüpfte Set keine Zeilen.

## Ungültige Filter zeigen keine Zeilen

Lässt sich ein gespeicherter Filter nicht mehr übersetzen (eine Eigenschaft wurde umbenannt oder entfernt), bedeutet er für seine Ebene und sein Set „keine Zeilen“. Die Admin-Seite zeigt ihn als ungültig an und nennt den Grund. Benutzer bekommen keinen Fehler, und es werden nie versehentlich Zeilen durchgelassen.

## Welche Zeilen über eine Gruppe kommen: `IGroupRowSource<T>`

Die Bibliothek kann nicht wissen, wie eine App Zeilen mit Gruppen verbindet; deshalb registriert die App pro Set, das über Gruppen erreicht wird, eine Quelle:

```csharp
[RegisterAs(typeof(IGroupRowSource<Shipment>))]
internal sealed class ShipmentRowsOfGroups(IOrgCodes codes, IPermissionChecker permissions) : IGroupRowSource<Shipment>
{
    public async Task<Expression<Func<Shipment, bool>>> RowsOfAsync(IReadOnlyCollection<Guid> groupIds, CancellationToken ct)
    {
        var org = await codes.OfGroupsAsync(groupIds, ct);
        return s => org.Contains(s.OrganisationCode);
    }

    public Task<bool> SeesAllAsync(CancellationToken ct) => permissions.IsGrantedAsync("Shipments.ViewAll", ct);
}
```

`IOrgCodes` und `OfGroupsAsync` stehen für den eigenen Dienst der App, der Gruppen auf die Codes in ihren Zeilen abbildet. `RowsOfAsync` liefert ein Prädikat, das EF Core übersetzt, für die Zeilen genau dieser Gruppen. Untergruppen gehören nicht dazu; um die Untergruppen, die der Benutzer erreicht, kümmert sich die Ebene mit deren eigenen Filtern. Für ein Set ohne Quelle gilt die Regel „Filter irgendeiner Gruppe“.

Achte auf Zeilen, deren Gruppenverknüpfung null ist. Für Benutzer, für die die Gruppenebene gilt, und bei Sets mit Gruppenfiltern verneint der Gruppenteil das Prädikat „kommt über eine Gruppe“ (`NOT rowsOf(aktive Gruppen)`). Mit der Standard-Null-Semantik von EF gilt eine Zeile ohne Gruppenverknüpfung als „nicht über eine Gruppe“ und bleibt dem eigenen Scope der App überlassen. Mit `UseRelationalNulls(true)` bleibt `NOT(NULL)` NULL, solche Zeilen werden also nicht angezeigt.

## Rollenfilter brauchen `GetRoleIdsAsync`

Rollenfilter gelten für die aktiven Rollen des Benutzers, gelesen über `IPermissionChecker.GetRoleIdsAsync`. Ein eigener Berechtigungsprüfer, der diese Methode nicht implementiert, liefert keine Rollen, **Rollenfilter gelten** für seine Benutzer also **nicht**. Implementiere sie, wenn du den Prüfer ersetzt.

## Vorschau

Der Editor zeigt, wie viele Zeilen ein Filterentwurf durchlässt, bevor er gespeichert wird. `POST /api/v1/data-filters/preview` erwartet dieselben Felder wie das Speichern eines Filters, speichert aber nichts:

```http
POST /api/v1/data-filters/preview
{ "entitySet": "Orders", "layer": "Tenant", "layerKey": null, "query": "{...}" }

200 { "passing": 4, "total": 10, "timedOut": false }
```

`total` zählt die Zeilen, die du als Bearbeiter siehst. Dabei gelten die eigenen Zeilenfilter der App und jeder Datenfilter, der dich betrifft, außer dem, den du gerade bearbeitest (dessen gespeicherter Fassung; ein neuer Entwurf hat keine). Gezählt wird über alle deine Gruppen, unabhängig von der Gruppenauswahl. Hast du **Alle Zeilen sehen**, zählt `total` im System-Mandanten jede Zeile, anderswo die Zeilen, die die Systemfilter übrig lassen. `passing` zählt, wie viele dieser Zeilen auch den Entwurf erfüllen.

Die Vorschau zählt also nur, was du sehen kannst. Ein Mandantenadministrator, für den Systemfilter gelten, oder ein Gruppen- oder Rollenverwalter erfährt nie, wie viele Zeilen die anderen Ebenen verbergen. Die Anfrage braucht die Berechtigung ihrer Ebene, die Leseberechtigung für das Set und dieselben Eigenschaftsprüfungen wie das Speichern (400 bei unbekannten oder geschützten Eigenschaften).

Nach `CoworkeeODataOptions.DataFilterPreviewTimeout` (Standard 5 Sekunden) bricht das Zählen ab, und die Antwort ist `{ "passing": null, "total": null, "timedOut": true }`. Im Code schaltet `DataFilterScope.Off()` die Datenfilter für den aktuellen Ablauf aus; die eigenen Zeilenfilter der App gelten weiter.

## Übersicht

`GET /api/v1/data-filters/overview` liefert pro Entity-Set, wie viele Filter die Ebene des Administrators hat und ob das Set verknüpft ist:

```http
GET /api/v1/data-filters/overview

200 { "layer": "Tenant", "tenantName": "Acme", "sets": [ { "entitySet": "Orders", "layerFilters": 1, "linked": false } ] }
```

Die Ebene ist `System` im System-Mandanten (braucht `DataFilters.ManageSystem`), sonst `Tenant` (braucht `DataFilters.ManageTenant`). Verknüpfungen sind nur im System-Mandanten enthalten.

## Realtime

Jede Änderung an einem Filter lädt offene Tabellen neu und gleicht lokale Kopien ab.

Die Partition einer Client-Kopie enthält einen Fingerabdruck aller Filter, die für den Benutzer eine Rolle spielen: die des Mandanten und die Systemfilter (Ids und Versionen, Verknüpfungen eingeschlossen), die aktiven Rollen mit einem Rollenfilter und, wenn es Gruppenfilter gibt, die aktiven Gruppen. Ändert sich ein Filter oder wechselt der Benutzer Rolle oder Gruppe, wird die Kopie also verworfen, und die sichtbaren Zeilen werden neu geholt. Ohne Filter kommt zur Partition nichts dazu.

Änderungen werden als Signale ohne Nutzdaten (weder Entity-Name noch Id noch Filterinhalt) und ohne Akteur veröffentlicht. Entities implementieren `IHasRealtimeSignals`, um die Topics zu nennen, und der Ereignistyp ist `RealtimeEventTypes.Signal`. Mandanten-, Gruppen- und Rollenfilter signalisieren auf `tenant:data-filters` (nur im eigenen Mandanten), Systemfilter und Verknüpfungen auf `global:data-filters`. „Signal“ ist ein reservierter Ereignisname, eine App darf ihn also nicht für eigene Ereignisse verwenden.

Filter, Mitgliedschaften und Rollen wirken für angemeldete Benutzer ohne Neuladen. Auch diese Änderungen signalisieren `tenant:data-filters`, einmal pro Speichern, über `IRealtimeTopicMapper.SignalsFor`: eine Rolle zuweisen, ein Gruppenmitglied hinzufügen oder entfernen, die Rollen einer Gruppe ändern, eine Gruppe verschieben und die aktive Rolle wechseln. Offene Tabellen, Berichte und lokale Kopien folgen. Eine lokale Kopie, deren Partition sich geändert hat, wird verworfen, und die Tabellen, die sie zeigen, laden neu.

## Admin-Oberfläche

- **Datentypen** listet jedes Entity-Set mit seinen Client-Entity-Einstellungen auf. Du kannst nach Set- oder Typname suchen, und zwei Chips zeigen nur Sets mit lokaler Kopie oder nur Sets mit Datenfiltern. Jede Zeile endet mit denselben Aktionen: Stift (lokale Kopie), Zurücksetzen und ein Filter-Symbol, das die Filter der Zeile darunter öffnet. Ist das Set gefiltert, ist das Filter-Symbol eingefärbt und zeigt eine Zahl (Filter deiner Ebene plus Verknüpfung). So siehst du auf einen Blick, welche Sets gefiltert sind. Der Bereich heißt im System-Mandanten „Filter für alle Mandanten“ (Systemebene und Verknüpfungseditor), in jedem anderen Mandanten „Filter für Mandant Acme“ (nur die Ebene dieses Mandanten). Gruppen- und Rollenfilter bearbeitest du auf der Gruppen- und der Rollenseite. Die Zahlen folgen Änderungen live.
- Der Reiter **Datenfilter** auf der Gruppenseite und der Rollenseite bearbeitet die Filter dieser Gruppe oder Rolle.
- Der Filtereditor ist der `QueryBuilder`. Du kannst Regeln und Gruppen per Drag and Drop in andere Gruppen oder an andere Positionen ziehen (oder über das Knotenmenü: hoch, runter, in eine Gruppe, aus einer Gruppe), eine Gruppe zwischen UND und ODER umschalten, angehakte Bedingungen in eine neue Gruppe einpacken und eine Gruppe auflösen. Auflösen geht nur, wenn die Bedeutung gleich bleibt: Die Logik der Gruppe entspricht der ihrer übergeordneten Gruppe, oder sie hat höchstens einen Eintrag, und sie ist nicht negiert.
- Bei einem Schlüsselfeld wählst du Zeilen aus, statt Guids zu tippen. Das gilt für einen Fremdschlüssel (`BrandId` neben der Navigation `Brand`), den Schlüssel des Ziels einer Navigation (`Brand.Id`), den eigenen Schlüssel des Sets und die Eigenschaft einer [Verknüpfung](#verknupfte-sets). Die Auswahl durchsucht die Zeilen des Sets, auf das das Feld zeigt, nach ihrem Text (`Name`, sonst `DisplayName`, `Title`, `Code`, ... oder die erste Texteigenschaft) und zeigt sie mit Namen, auch Schlüssel, die früher ohne Namen gespeichert wurden. Du kannst einen Schlüssel auch einfügen, selbst wenn du das Set nicht lesen darfst. Die Zeilen kommen aus deiner eigenen Abfrage des Sets. In der Ebene *System*, die für alle Mandanten gilt, bietet die Auswahl daher nur Zeilen deines eigenen Mandanten an; Schlüssel anderer Mandanten fügst du ein, und sie werden als Schlüssel angezeigt. `GET /api/v1/data-filters/fields/{set}` nennt dieses Set je Feld (`reference`: Entity-Set, Schlüssel, Texteigenschaften).
- Felder sind die Eigenschaften des Sets und die seiner einwertigen Navigationen (`Brand.Name`). Ein über die API oder den Assistenten gespeicherter Filter darf auch einen Pfad mit Schrägstrichen (`Brand/Name`) oder über mehrere Navigationen (`Parent/Brand/Name`) enthalten, wie in einem OData-`$filter`. Gespeichert wird er mit Punkten in der Schreibweise des Modells. Der Editor bietet einen tieferen Pfad mit der Werteingabe seines Typs an (eine Zahl, ein Datum, die Werte einer Enum, die Zeilenauswahl eines Schlüssels), wie `GET /api/v1/data-filters/fields/{set}?path=Parent.Brand.Id` ihn auflistet. Ein Pfad, den es im Modell nicht mehr gibt, wird so angezeigt, wie er geschrieben ist. Ein Pfad über eine Sammlung oder zu einer unbekannten Eigenschaft wird abgelehnt (400).
- Unter dem Titel des Editors steht, für wen der Filter nicht gilt: Inhaber von **Alle Zeilen sehen** (die Administratoren des Mandanten; bei Systemfiltern die des System-Mandanten). Unter dem Builder steht eine Live-Vorschau, zum Beispiel „4 von 1.200 Zeilen, die Sie sehen, passieren diesen Filter“. Sie wird über den Vorschau-Endpunkt berechnet, nur während jemand bearbeitet, 400 ms nach der letzten Änderung. Eine Filterliste, die sich öffnet oder nach einer Änderung anderswo neu lädt, zählt nichts. Dauert das Zählen zu lange, steht dort „Vorschau nicht verfügbar: Das Zählen hat zu lange gedauert.“; solange der Entwurf ungültig ist, fehlt die Zeile.

Zum Lesen und Schreiben brauchst du die Berechtigung der Ebene; die Seite und der Navigationseintrag sind für jeden sichtbar, der eine der `DataFilters.Manage*`-Berechtigungen hat.

![Datentypen, eingegrenzt auf Sets mit Datenfiltern, der Filter von Products für alle Mandanten unter seiner Zeile geöffnet](../assets/screenshots/data-filters-light.webp){ .shot loading=lazy }

Hier ist *Datentypen* mit dem Chip *Nur mit Datenfiltern* eingegrenzt. Der Filter von *Products* für alle Mandanten ist unter seiner Zeile geöffnet, mit der Regel als Text unter dem Builder.

## Gruppen- und Rollenfilter

Der Gruppenbaum und die Rollentabelle zeigen, welche Gruppen und Rollen Datenfilter haben, du musst sie also nicht einzeln öffnen. Eine Gruppe oder Rolle mit Filtern hat ein eingefärbtes Filter-Symbol mit einer Zahl (Anzahl der Filter). Bei den anderen erscheint nichts, deshalb bleibt auch ein Baum mit Tausenden Gruppen lesbar.

Das Symbol öffnet den Reiter **Datenfilter** der Gruppe oder Rolle (der Link `?group={id}&tab=data-filters` auf der Gruppenseite, `/cw/admin/roles/{id}?tab=data-filters` auf der Rollenseite). Der Chip **Nur mit Datenfiltern** über dem Baum zeigt nur die gefilterten Gruppen, als flache Liste mit ihrem Pfad („Kunde A / Hamburg“). Über der Rollentabelle grenzt er die Tabelle auf die gefilterten Rollen ein. Symbol und Chip brauchen `DataFilters.ManageGroups` oder `DataFilters.ManageRoles`.

Die Seite lädt die Filter einmal (`GetDataFiltersAsync(layer: Group)` oder `Role`, gezählt nach `LayerKey`), nicht einmal pro Knoten. Sie lädt sie neu, wenn das Realtime-Topic `DataFilterTopics.TenantChanged` ausgelöst wird, und geöffnete Baumknoten bleiben offen.

![Der Gruppenbaum mit Filter-Symbolen an Europe und Germany und der Reiter Datenfilter von Germany](../assets/screenshots/data-filters-group-dark.webp){ .shot loading=lazy }

Die Gruppe *Germany* liegt unter *Europe*. Beide haben im Baum ein Filter-Symbol mit Zahl, und der Reiter zeigt den Filter von Germany.

![Der Reiter Datenfilter der Rolle Product Manager mit einer Regel und einer verschachtelten ODER-Gruppe](../assets/screenshots/data-filters-role-light.webp){ .shot loading=lazy }

Der Filter der Rolle *Product Manager* verknüpft einen Preisbereich über UND mit einer verschachtelten ODER-Gruppe aus zwei Bedingungen.

Filter werden mit ihrer Gruppe oder Rolle gelöscht: Löschst du eine Gruppe (samt der Gruppen darunter) oder eine Rolle, verschwinden ihre Gruppen- oder Rollenfilter im selben Speichervorgang, und alle bekommen das Signal `TenantChanged`. Der Seed-Contributor `DataFilterOrphansSeed` entfernt Filter, die ältere Versionen nach dem Löschen ihrer Gruppe oder Rolle hinterlassen haben. Er läuft bei jedem Seed-Lauf und ändert nichts mehr, sobald sie weg sind.

## Gruppenbezogene Verwaltung

Ist die [gruppenbezogene Verwaltung](../security/permissions.de.md#gruppenbezogene-verwaltung) eingeschaltet, richten sich die Gruppen- und die Rollenebene nach der Reichweite des Verwalters (`IDataFilterReach` in `Coworkee.Application.Groups`, vom Identity-Modul aus `AdminReach` gebildet):

| Aufrufer | Gruppenfilter | Rollenfilter |
|---|---|---|
| mandantenweit: Administratoren, Inhaber von `Identity.Groups.ScopeAll`, das System oder die Einstellung aus | jede Gruppe des Mandanten | jede Rolle des Mandanten |
| beschränkt, mit `DataFilters.ManageGroups` oder `DataFilters.ManageRoles` | listet die der Gruppen in seiner Reichweite auf; speichert, prüft in der Vorschau und löscht die der Gruppen **unter** seinen eigenen obersten Gruppen | keine: `403 data_filters.forbidden` |

- **Filter deiner eigenen obersten Gruppen legt ein übergeordneter Administrator fest.** Deine obersten Gruppen sind deine Mitgliedschaften (ohne die Standardgruppe), über denen keine andere Mitgliedschaft liegt. Ihre Filter schränken ein, was du siehst. Du kannst sie lesen, aber weder speichern noch in der Vorschau prüfen noch löschen (`403 data_filters.forbidden`), sonst könntest du deine eigene Sicht erweitern. Eine Gruppe unter einer deiner obersten Gruppen, in der du Mitglied bist (etwa eine selbst angelegte, der du beigetreten bist), ist eine gewöhnliche Untergruppe. Auch ein Mitglied jeder Gruppe ist hier beschränkt; mandantenweit sind nur die Aufrufer der ersten Zeile.
- Gruppen außerhalb der Reichweite fehlen in `GET /api/v1/data-filters`. Wer für eine davon einen Filter speichert oder in der Vorschau prüft, bekommt `403 data_filters.forbidden`, mit demselben Code und derselben Meldung wie für eine Id, zu der es keine Gruppe gibt. So lässt sich nicht herausfinden, welche Ids existieren. Das Löschen eines Filters einer solchen Gruppe antwortet `404 data_filters.not_found`.
- Ein beschränkter Verwalter, dessen einzige Gruppe die Standardgruppe ist, sieht keine Gruppenfilter (leere Liste) und kann keine speichern.
- **Schlüssel müssen existieren:** Ein mandantenweiter Aufrufer, der einen Gruppen- oder Rollenfilter speichert oder in der Vorschau prüft, dessen `LayerKey` keine Gruppe (`IGroupScope.NodesAsync`) oder Rolle des Mandanten bezeichnet, bekommt `400` mit dem Feld `layerKey` („Diese Gruppe oder Rolle gibt es nicht.“).

**Was ein beschränkter Gruppenverwalter auf den Admin-Seiten sieht.** Die Gruppenseite lädt seine eigenen obersten Gruppen einmal (`GET /api/v1/identity/groups/locked`, `ICoworkeeApi.GetLockedGroupIdsAsync`: ihre Ids, leer für mandantenweite Aufrufer; `Identity.Groups.View`) und erneut, wenn sich Gruppen ändern (Realtime). `GroupDto.Locked` enthält dieselbe Angabe in der Gruppenliste.

- Auf seinen eigenen obersten Gruppen zeigt der Reiter **Datenfilter** die Filter als Text unter dem Hinweis „Von einem übergeordneten Administrator festgelegt“ („Keine Datenfilter.“, wenn es keine gibt), ohne Builder, Speichern, Entfernen und „Filter hinzufügen für“. Auf den Gruppen darunter lassen sich die Filter wie gewohnt bearbeiten.
- **Verschieben** (Reiter Allgemein und Knotenmenü) und **Löschen** (Knotenmenü) sind auf seinen eigenen obersten Gruppen deaktiviert, mit dem Tooltip „Deine eigene oberste Gruppe: Ein übergeordneter Administrator verschiebt oder löscht sie.“; der Reiter **Rollen** ist dort schreibgeschützt und nennt den Grund. Umbenennen bleibt erlaubt. Ein Verschieben oder Löschen, das trotzdem beim Server ankommt (veraltete Seite), zeigt die übersetzte Fehlermeldung `identity.root_group_locked`.
- Der Reiter **Datenfilter** einer Rollenseite zeigt für einen beschränkten Verwalter nichts an. Die Listenanfrage antwortet `403`, und im Reiter steht „Nur ein Administrator des ganzen Mandanten verwaltet diese Filter.“ statt eines Fehlers.

`DataFilterList` hat denselben Schalter für eigene Seiten:

```razor
<DataFilterList Layer="DataFilterLayer.Group" LayerKey="group.Id" ReadOnly="group.Locked" />
```

Beispiel: der Verwalter der Gruppe P (Untergruppe S, benachbarte oberste Gruppe Q außerhalb seiner Reichweite) mit `DataFilters.ManageGroups`:

```http
PUT /api/v1/data-filters  { "entitySet": "Shipments", "layer": "Group", "layerKey": "<S>", "query": "…" }  → 200
PUT /api/v1/data-filters  { "entitySet": "Shipments", "layer": "Group", "layerKey": "<P>", "query": "…" }  → 403 data_filters.forbidden (über ihm festgelegt)
PUT /api/v1/data-filters  { "entitySet": "Shipments", "layer": "Group", "layerKey": "<Q>", "query": "…" }  → 403 data_filters.forbidden (dieselbe Antwort wie für eine unbekannte Id)
GET /api/v1/data-filters?layer=Group                                                                       → die Filter von P und S
GET /api/v1/data-filters?layer=Role                                                                        → 403 (nur mit ManageRoles)
```

Ohne das Identity-Modul ist `IDataFilterReach` mandantenweit (das OData-Modul registriert die Vorgabe mit `TryAdd`, das Identity-Modul ersetzt sie). Schreibst du eigene Requests, die Gruppenfilter ändern, prüfst du sie genauso:

```csharp
var reach = await dataFilterReach.GetAsync(ct);                               // einmal pro Anfrage lesen
if (!reach.TenantWide && !reach.Editable.Contains(groupId)) return Forbidden; // keine Gruppe unter seinen obersten Gruppen
var visible = reach.TenantWide ? filters : filters.Where(f => reach.Readable.Contains(f.GroupId));
```

## Umstieg auf eine Version mit Datenfiltern

Die Tabellen `cw.DataFilters` und `cw.DataFilterLinks` müssen existieren, bevor die App startet: Jede Abfrage eines Entity-Sets schlägt sie bei kaltem Cache nach. Leg deshalb zuerst eine App-Migration an (`coworkee migrations add AddDataFilters`) und wende sie an; die Bibliothek bringt keine eigene Migration mit. Das Abfragemodell ist nach `Coworkee.Contracts.Query` umgezogen; siehe das [Änderungsprotokoll](../reference/changelog.de.md).
