# Dynamische Entitäten

`Coworkee.DynamicEntities` (Server) und `Coworkee.Client.Blazor.DynamicEntities` (Client) lassen Administratoren neue Arten von Datensätzen anlegen, während die App läuft: Kunden, Umzüge, Fälle, Geräte. Ein **Schema** hat Gruppen und typisierte Eigenschaften; veröffentlicht ist es ein Entity Set wie eines in C#: eigene Tabelle, OData mit Filtern, Sortierung, Facetten und Export, Berechtigungen pro Schema, Mandanten, Änderungsprotokoll, Echtzeit, Import, eine Listenseite, ein Bearbeiten-Dialog und eine Seite pro Datensatz. Schemas haben Versionen, Datensätze behalten die Version, mit der sie gespeichert wurden, und ein Datensatz kann zu einem anderen **gehören** (ein Umzug zu seinem Kunden); die Seite des Besitzers zeigt, was zu ihm gehört.

Gedacht für Daten, die die Benutzer der App selbst gestalten und die sonst auf ein Release warten würden. Daten mit eigener Logik (Workflows, Berechnungen im Code, Anbindungen) bleiben kompilierte Entitäten; beide leben nebeneinander, und Code liest und schreibt dynamische Datensätze über [eine typisierte API](#entwickler-api).

![Die Schemas einer App: Titel, Schlüssel, Entity Set, Version, Datensätze, aus dem Code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Einschalten

- **Neue App:** `coworkee new MyApp --dynamic-entities` (braucht die [Dateien](files.md), standardmäßig an; *Everything* enthält es). Mit Beispielen (Standard) bekommt die App auch die [Demo-Schemas](#der-demo-inhalt).
- **Bestehende App:** `coworkee add files dynamicEntities` (oder `coworkee add dynamicEntities`, wenn die Dateien an sind) fügt die Pakete, das Modul, die Client-Registrierung und die Router-Assembly hinzu, dazu die Migration `AddDynamicEntities`.
- **Von Hand:**

```csharp
// API und Migrationen: Tabellen, Endpunkte, Berechtigungen, die Laufzeit, die veröffentlichte Schemas zu Entity Sets macht
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly-Client: Listen unter /data/{Set}, die Datensatzseiten, die Schema-Verwaltung, Navigationseinträge
builder.Services.AddCoworkeeDynamicEntities(baseAddress);
```

`typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly` zu den Assemblies des Routers hinzufügen (in `Routes.razor` und in `AddAdditionalAssemblies` des Web-Hosts), dann eine Migration: Sie bringt die Kerntabellen `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates`, `cw.DynamicSchemaJobs`, `cw.DynamicValueLists`, `cw.DynamicListValues` und `cw.DynamicConstants`. Die Tabellen der Datensätze gehören nicht zu den Migrationen: Das Veröffentlichen eines Schemas legt sie im Datenbankschema `dyn` an und ändert sie.

## Schemas, Eigenschaften und Gruppen

*Administration → System → Schemas* (`DynamicEntities.Schemas.Manage`, nur Host) listet die Schemas mit Titel, Schlüssel, Entity Set, Version, Anzahl der Datensätze und einem Chip für Entwurf, archiviert oder aus dem Code; dort werden Schemas angelegt, importiert, exportiert, archiviert, wiederhergestellt und archivierte endgültig gelöscht. Schemas gelten einmal pro Installation; ihre Datensätze gehören dem jeweiligen Mandanten. „Nur Host“ gilt auch für die API: jede Anfrage an Schemas, Wertelisten, Konstanten, Referenzbilder und Zuordnungen (`[HostOnly]`) beantwortet einem Benutzer eines anderen Mandanten `403 auth.host_only`, auch seinem Administrator.

*Neues Schema* fragt nur nach dem Titel: Der Schlüssel folgt ihm als Name in PascalCase (`Moving customer` → `MovingCustomer`, Umlaute als ae/oe/ue) und das Entity Set als sein Plural (`MovingCustomers`); beide lassen sich im Dialog vor dem Anlegen ändern, das Entity Set bleibt änderbar, solange das Schema ein Entwurf ist.

![Neues Schema: der Titel, der Schlüssel und der Listenname, die ihm folgen](../assets/screenshots/dynamic-entities-new-schema-dark.webp){ .shot loading=lazy }

Ein Schema hat einen **Schlüssel** (`Move`, auch der Name seines Datensatztyps und seiner Berechtigungen), ein **Entity Set** (`Moves`, das OData-Set und die Adresse `/data/Moves`), Titel pro Sprache, ein Icon, eine Anzeigevorlage (`{{Number}} - {{Customer.Name}}`, der Text, der in Verweisen, Suchen und Titeln für einen Datensatz steht), einen Gruppierungsstil (eine Linie, Tabs oder Dock-Panels für Bearbeiten-Dialog und Datensatzseite), einen Berechtigungsmodus, die Mandanten, auf die es beschränkt ist, und ob es in der Navigation erscheint.

![Der Editor eines Schemas aus dem Code: der Hinweis, die Statusleiste, Gruppen mit ihren Eigenschaften](../assets/screenshots/dynamic-entities-editor-light.webp){ .shot loading=lazy }

Eigenschaften liegen in Gruppen und werden innerhalb und zwischen ihnen gezogen. Pro Eigenschaft: Name (nach dem Veröffentlichen fest), Typ, Titel und Beschreibungen pro Sprache, Gruppe, Pflicht (blockiert oder warnt nur), Standardwert, eindeutig, indiziert, Minimum, Maximum, Länge, Muster, in der Liste und im Dialog sichtbar, Facette (aus, Werte, Bereich), durchsuchbar, sensibel (im Änderungsprotokoll maskiert), optional eine Lese- und eine Schreibberechtigung und eine [Formel](#formeln), die den Wert berechnet.

![Der Eigenschaften-Dialog: Name, Typ, Titel, Regeln](../assets/screenshots/dynamic-entities-property-dark.webp){ .shot loading=lazy }

| Typ | Member des Datensatztyps | Spalte |
|---|---|---|
| Text | `string` | Text, 450 Zeichen (`MaxLength` begrenzt Werte, nicht die Spalte) |
| LongText | `string` | Text ohne Grenze |
| Email, Url, Phone | `string` | 320, 2.000 und 50 Zeichen, das Format wird geprüft |
| Choice | `string` | 100 Zeichen; die Auswahlwerte und ihre Titel pro Sprache stehen im Schema |
| Number | `decimal?` | decimal (28, 8) |
| Integer | `long?` | bigint |
| Money | `decimal?` Betrag und `string` `<Name>Currency` | decimal (28, 8) und 3 Zeichen |
| Date | `DateOnly?` | date |
| DateTime | `DateTimeOffset?` | timestamp mit Zeitzone |
| Boolean | `bool?` | boolean |
| Reference | `Guid?` `<Name>Id`, dazu die Navigation `<Name>`, wenn das Ziel ein Schema ist | uuid; keine bei „gehört zu" (der Schlüssel ist `OwnerId`) |
| ValueList | `Guid?`, die Id des [Werts](#wertelisten) | uuid |
| TimeSeries | `string`, JSON `{"2026-01": 1200}` ([Zeitreihen](#zeitreihen)) | Text ohne Grenze |
| Files | keins | keine |

Jede Spalte ist nullable: Pflicht, Bereiche und Muster sind Regeln der Version des Datensatzes, nicht der Datenbank. Eine umbenannte Eigenschaft behält ihre Spalte; ein neuer Typ fügt eine Spalte hinzu (`<Name>_2`), und das Veröffentlichen kann die Werte umwandeln.

## Versionen

Änderungen landen in einem **Entwurf**; die Statusleiste sagt, ob es keine gibt, ob nur kosmetische Änderungen live gingen oder ob der Entwurf veröffentlicht werden muss.

- **Kosmetische Änderungen** (Titel, Beschreibungen, Reihenfolge, Gruppen, Anzeigeoptionen) ändern sofort die aktuelle Version; kein neuer Typ, keine neuen Spalten.
- **Veröffentlichen** zeigt zuerst eine Vorschau: die Änderungen nach Art, neue Spalten, pro umtypisierter Eigenschaft wie viele Werte sich umwandeln und Beispiele der übrigen (mit dem Schalter *Werte umwandeln*), die Anzahl der Datensätze und Probleme, die es verhindern (etwa Duplikate bei neuem *eindeutig*). Veröffentlichen schreibt die nächste Version, ändert die Tabelle in einer Transaktion und gibt jedem Replikat das neue Entity Set ohne Neustart; offene Listen des Sets bekommen die neuen Spalten binnen Sekunden.
- **Datensätze behalten ihre Version.** Ein mit Version 1 gespeicherter Datensatz öffnet mit den Eigenschaften von Version 1, bis er **angehoben** wird: Die Datensatzseite hat *Version anheben* mit einer Vorschau der Änderungen; ein Datensatz, der zu einem anderen gehört, wird mit seinem Besitzer angehoben, ebenso alles unter einem Datensatz. Ein Datensatz, den die neue Version ablehnt (ihm fehlt ein neuer Pflichtwert), bleibt auf seiner Version und sagt warum.
- Tab **Versionen**: jede Version mit Autor, Zeit und Notiz, verglichen mit der davor.
- **Ungenutzte Spalten entfernen** (Menü): Spalten, die keine genutzte Version mehr braucht (eine entfernte Eigenschaft und kein Datensatz auf einer alten Version), werden nach einer Bestätigung als Job gelöscht.
- **Archivieren** blendet ein Schema und seine Datensätze für Benutzer aus; *Wiederherstellen* bringt beides zurück.
- **Endgültig löschen** (Menü oder der Hinweis eines archivierten Schemas) entfernt ein archiviertes Schema mit den Datensätzen aller Mandanten. Der Dialog zählt die Datensätze, ihre Dateien und die Datensätze, die zu ihnen gehören, bietet vorher *Definition exportieren* an (Definition und Versionen; die Datensätze exportiert man aus der Liste) und verlangt den Schlüssel noch einmal getippt. Stattdessen listet er, was das Schema hält: ein anderes Schema, das darauf verweist (in irgendeiner Version oder seinem Entwurf), eine Zuordnung oder API-Bindung, die seine Liste nennt, der Code der App, der es deklariert, oder ein Job auf seinen Datensätzen, der wartet oder läuft. Ein Job (Tab *Jobs*, Art *Endgültig löschen*) entfernt Tabelle, Dateien, Versionen, die auf einen Import wartenden Dokumente, die Referenzbilder, die Datenfilter und geplanten Exporte seiner Liste und die Vergaben seiner Berechtigungen in einer Transaktion, schreibt einen Audit-Eintrag mit den Zahlen in das Protokoll jedes Mandanten, der Datensätze oder Dateien verliert (und des Mandanten, der gelöscht hat), und signalisiert allen Clients: Listen und Navigation aktualisieren sich sofort. Das Änderungsprotokoll des Schemas und seiner Datensätze bleibt. REST: `GET /api/v1/dynamic-schemas/{key}/deletion` und `DELETE /api/v1/dynamic-schemas/{key}?confirm={key}` (die Antwort ist der Job), beide mit `DynamicEntities.Schemas.Manage`. Ein Modul, das den Namen eines Entity Sets speichert, registriert ein `IEntitySetUsage` (Coworkee.OData), damit ein solches Set nicht gelöscht wird, solange es genannt ist.

![Endgültig löschen: was geht, gezählt, und der getippte Schlüssel, sobald nichts das Schema mehr hält](../assets/screenshots/dynamic-entities-delete-schema-dark.webp){ .shot loading=lazy }

![Die Vorschau beim Veröffentlichen: Änderungen, neue Spalten, Datensätze](../assets/screenshots/dynamic-entities-publish-light.webp){ .shot loading=lazy }

![Versionen im Vergleich mit der vorherigen](../assets/screenshots/dynamic-entities-versions-dark.webp){ .shot loading=lazy }

Anheben, Umwandeln und Spalten entfernen laufen als Jobs (`cw.DynamicSchemaJobs`), aufgelistet im Tab *Jobs* des Schemas.

## Verweise und „gehört zu"

Eine Reference-Eigenschaft zeigt auf ein Schema oder auf ein kompiliertes, für OData registriertes Entity Set (etwa Benutzer). Der Bearbeiten-Dialog wählt das Ziel mit einer Suche nach seinem Titel; Listen zeigen den Titel. Bei einem Schema als Ziel hat der Datensatztyp eine Navigationseigenschaft, also funktionieren `$expand=Customer` und `{{Customer.Name}}` in einer Anzeigevorlage; ein kompiliertes Ziel ist ein Schlüssel mit einer Titelsuche (`GET /api/v1/dynamic/lookup/{target}`).

Ein Verweis eines Schemas kann als **gehört zu** markiert werden:

- Die Seite des Besitzers zeigt einen Tab pro Schema, das zu ihm gehört, mit der normalen Tabelle, gefiltert auf den Besitzer, und legt dort neue Datensätze mit gesetztem Besitzer an;
- Löschen des Besitzers löscht, was zu ihm gehört (weich), auf jeder Ebene;
- die Version eines Kindes folgt seinem Besitzer (Anheben des Besitzers hebt seine Kinder an);
- mit dem Berechtigungsmodus **Owner** hat das Kind-Schema keine eigenen Berechtigungen: Wer einen Besitzer sieht, sieht seine Kinder, Bearbeiten am Besitzer erlaubt, sie zu bearbeiten, und Datenfilter des Besitzers gelten.

Schemas, die mit einem einfachen Verweis auf den Datensatz zeigen, bekommen ebenfalls einen Tab, betitelt mit Set und Eigenschaft (*Moves (Helper)*).

![Ein Kunde mit seinen Umzügen in einem Tab, und Version anheben](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

## Wertelisten

Eine **Werteliste** ist eine Menge von Werten, aus denen Eigenschaften wählen und die Formeln lesen: Länder mit ihrem Mehrwertsteuersatz, Umzugsarten mit einem Preis pro m³, Kostenstellen. *Administration → System → Wertelisten* (`DynamicEntities.Schemas.Manage`, nur Host) hat zwei Tabs: die Listen mit ihren Werten und die [Konstanten](#konstanten).

- Eine Liste hat einen **Schlüssel** (`Countries`: ein Großbuchstabe, dann Buchstaben und Ziffern; Eigenschaften nennen die Liste damit, er ändert sich nie), Titel pro Sprache und ihre **Attribute**: Name, Typ (Text, Zahl, Datum, Ja/Nein), ob es einen Wert pro Zeitraum hat, optional einen *Match-Schlüssel* (er kennzeichnet einen Wert, für spätere Importe) und optional eine *Zieleigenschaft*.
- Ein **Wert** hat ein Label (so nennen ihn Importe und die API), Titel pro Sprache, Aliasse (andere Namen, über die ein Import ihn findet), die Tage, an denen er gültig ist, eine Reihenfolge und seine Attributwerte: ein Wert oder einer pro Zeitraum (*ab*, *bis*, beide optional).
- Eine Eigenschaft vom Typ **ValueList** nennt eine Liste. Der Datensatz speichert die Id des Werts und zeigt seinen Titel; der Dialog bietet die heute gültigen Werte an (und den, den der Datensatz hat). Ein neu gewählter Wert muss am Tag des Speicherns gültig sein; ein Datensatz behält einen abgelaufenen Wert.
- **Zieleigenschaft:** Bekommt ein Datensatz beim Speichern einen anderen Wert der Liste und ändert die Speicherung das Ziel nicht selbst, kommt der heute gültige Wert des Attributs in diese Eigenschaft: der Mehrwertsteuersatz des gewählten Landes in das eigene `VatRate` des Datensatzes, das Benutzer danach ändern können.
- Listen, Werte und Konstanten gelten pro Installation, wie Schemas. Wer ein Schema sieht, bekommt mit seiner Beschreibung die Werte (Labels und Titel, keine Attribute) der Listen, die es verwendet; Facetten und Listen zeigen Titel.
- Eine Liste oder ein Wert, die Schemas verwenden, lässt sich nicht löschen, solange sie verwendet werden; ein Attribut oder eine Konstante, die eine Formel liest, wird ebenso abgelehnt (`dynamic.in_use`). Jede Änderung erreicht offene Seiten sofort.

![Die Wertelisten: Verpackung mit einem Preis je Zeitraum neben den Umzugsarten aus dem Code](../assets/screenshots/dynamic-entities-value-lists-light.webp){ .shot loading=lazy }

![Ein Wert einer Liste: Titel, Aliase und sein Preis je Zeitraum](../assets/screenshots/dynamic-entities-list-value-dark.webp){ .shot loading=lazy }

REST: `GET|POST /api/v1/dynamic-value-lists`, `PUT|DELETE /api/v1/dynamic-value-lists/{key}`, `GET|POST .../{key}/values`, `PUT|DELETE .../{key}/values/{id}` (`PUT` mit `?concurrencyToken=`).

### Konstanten

Eine **Konstante** ist ein benannter Wert pro Zeitraum, den Formeln mit `const("Rate")` lesen: ein Mehrwertsteuersatz, ein Treibstoffzuschlag, ein Mindestpreis. Ihre Zeiträume (*ab*, *bis*, eine Zahl, ein Text, ein Datum oder true/false) sagen, welcher Wert an welchem Tag gilt; der Name (ein Großbuchstabe, dann Buchstaben, Ziffern und `_`, also `VatRate` oder `WAY2OFD_URL`) ändert sich nach dem Anlegen nicht. REST: `GET|POST /api/v1/dynamic-constants`, `PUT|DELETE /api/v1/dynamic-constants/{id}`. Auch die Adressen [externer APIs](external-apis.md#verbindungen) lesen sie: `{{Name}}` nimmt den heute gültigen Wert, wenn keine Einstellung so heißt.

## Formeln

Eine Eigenschaft mit einer **Formel** wird vor jedem Speichern aus anderen Werten berechnet; Benutzer können sie nicht ändern (sie ist nie Pflicht; eine Anfrage darf den Wert senden, den sie hat, ein anderer wird mit `dynamic.read_only` abgelehnt). Der Bearbeitungsdialog zeigt das Ergebnis, während getippt wird (`POST /api/v1/dynamic/{set}/compute`, derselbe Code wie beim Speichern), und der Eigenschaften-Dialog prüft eine Formel beim Tippen.

![Der Bearbeiten-Dialog rechnet Schätzung und Schätzung brutto beim Tippen: Volumen, Verpackung und Kartons](../assets/screenshots/dynamic-entities-formula-dark.webp){ .shot loading=lazy }

```text
{Volume} * {Type.Rate}                                  eine Eigenschaft, ein Attribut des Werts der Werteliste
round({Volume} * const("Rate"), 2)                      eine Konstante, gültig am Tag der Berechnung
if({Status} = "Done", {Price}, 0)
{Customer.Name} & " (" & {Number} & ")"                 eine Eigenschaft des verwiesenen Datensatzes
{owner.Discount}                                         eine Eigenschaft des Datensatzes, zu dem er gehört
sum(children("Positions").Amount)                        die Datensätze, die zu diesem gehören
on({Date}, const("Rate"))                                die Konstante, gültig am Datum des Datensatzes
```

**Formeln schreiben.** Jede Stelle, die eine Formel nimmt (der Eigenschaften-Dialog, Zuordnungen, berechnete Felder des Imports, Bindungen externer APIs), nutzt denselben Editor, `FormulaField`:

- Nach `{` listet er die Namen, die die Formel lesen darf, mit ihren Typen; eine Referenz geht mit ihren Mitgliedern weiter (bis zu drei Schritte, `{Customer.Country.Code}`), eine Sammlung setzt `children("Items")` ein, und der Eigenschaften-Dialog ergänzt `owner.` und die Sets unter dem Schema. Ein Wort listet die Funktionen mit Signatur und Beschreibung; innerhalb von `children("` die Sets. ↑↓ wählen, Enter oder Tab einfügen, Esc schließt, Strg+Leertaste öffnet die Liste überall.
- Die Formel wird beim Tippen geprüft: ein Name oder eine Funktion, die es nicht gibt, wird mit dem nächstliegenden genannt (`{Volme} gibt es nicht. Meinten Sie {Volume}?`), eine Funktion mit falscher Zahl von Werten zeigt ihre Signatur.
- Der Baum-Knopf am Ende der Eingabe (und das Panel neben den Regeln einer Zuordnung) öffnet den **Feld-Explorer**: die Felder als durchsuchbarer Baum; ein Klick setzt das Feld an der Cursorposition der zuletzt fokussierten Formel ein.
- Die Namen kommen vom Server, so wie der Benutzer sie lesen darf (`GET /api/v1/data/{set}/formula-fields`): eine Eigenschaft mit einer Leseberechtigung, die ihm fehlt, oder ein Set, das er nicht lesen darf, wird nicht angeboten.

![Der Formel-Editor: nach { die Felder der Quelle mit ihren Typen, eine Referenz öffnet sich zu ihren Mitgliedern](../assets/screenshots/dynamic-entities-formula-editor-light.webp){ .shot loading=lazy }

- **Werte:** Zahlen, Texte, Daten, Ja/Nein, leer. Rechnen mit `+ - * /`, Vergleiche `= != < <= > >=`, `and`, `or`, `not`, `&` verbindet Texte. Ein leerer Wert in einer Rechnung oder einem Größenvergleich ergibt leer; `=` und `!=` behandeln leer als Wert.
- **Funktionen:** `if`, `coalesce`, `min`, `max`, `sum`, `avg`, `count`, `abs`, `round`, `floor`, `ceiling`, `today`, `date`, `year`, `month`, `day`, `addDays`, `addMonths`, `days`, `months`, `len`, `upper`, `lower`, `const("Name")`, `on(date, expression)`, `children("Set").Property`.
- **Pfade:** `{Property}`, `{Reference.Property}` (bis zu vier Schritte), `{ValueList.Attribute}`, `{owner.Property}`. Eine Formel darf andere berechnete Eigenschaften lesen; die Reihenfolge folgt dem, was jede liest, und ein Zyklus wird beim Veröffentlichen abgelehnt.
- **Tag der Berechnung:** Konstanten und Attribute mit Zeiträumen nehmen den Wert des Tages, an dem der Datensatz berechnet wird (Speichern, Neuberechnung), eines Monats in einer [Zeitreihe](#zeitreihen) oder des Datums, das `on(date, ...)` nennt.
- **Fehler:** Eine Formel, die sich nicht berechnen lässt (Division durch null, ein Text, wo eine Zahl hingehört), lehnt das Speichern mit `dynamic.formula_error` an ihrer Eigenschaft ab; nichts wird halb berechnet gespeichert.
- **Berechtigungen:** Eine Formel darf eine Eigenschaft mit Leseberechtigung nur lesen, wenn die berechnete Eigenschaft dieselbe Leseberechtigung hat oder sensibel ist; ein Schema kann keine eingeschränkten Member eines anderen Schemas lesen. Sonst lehnt das Veröffentlichen ab.
- **Was folgt:** Das Speichern eines Datensatzes berechnet seine Besitzer die Kette hinauf, die sein Set mit `children(...)` zusammenfassen, dann die Datensätze unter jedem geänderten Besitzer, die `owner.` lesen. Die Änderung eines verwiesenen Datensatzes (`{Customer.Name}`), einer Werteliste oder einer Konstante ändert gespeicherte Werte nicht von selbst: Eine Änderung an Liste oder Konstante stellt eine **Neuberechnung** der Schemas ein, die sie lesen, und *Formeln neu berechnen* im Menü des Schemas (`POST /api/v1/dynamic-schemas/{key}/recompute`) startet eine von Hand. Die Neuberechnung läuft als Job (Tab *Jobs* des Schemas) über die Datensätze aller Mandanten, speichert jeden geänderten Datensatz mit Protokolleintrag und Echtzeit-Nachricht, zählt Datensätze, die sie nicht berechnen konnte, und behält deren Werte.
- **Anheben:** Das Anheben eines Datensatzes auf eine Version mit neuen Formeln berechnet sie; die Vorschau führt sie als *Berechnet*.

`Coworkee.Formulas` ist die Sprache als Paket ohne Abhängigkeiten (`Formula.Parse(text).Evaluate(context, FormulaScope.On(today))`), für Code der App, der dieselben Ausdrücke braucht.

## Zeitreihen

Eine Eigenschaft **TimeSeries** hält eine Zahl pro Monat zwischen zwei Daten: *Von* und *Bis* nennen ein Datum des Datensatzes (`Start`) oder des Datensatzes, zu dem er gehört (`owner.Start`), bis zu 600 Monate. Der Bearbeitungsdialog zeigt ein Feld pro Monat und die Summe; Monate außerhalb des Zeitraums werden abgelehnt, und ein Zeitraum ohne beide Daten hat noch keine Monate.

- Die Liste und Formeln sehen das **Aggregat**, das die Eigenschaft nennt: die Summe, den Durchschnitt oder den Wert des letzten Monats (`{Revenue}` in einer Formel).
- Eine Zeitreihe kann selbst eine Formel haben: Sie wird pro Monat berechnet, mit dem Monat als Tag der Berechnung, so nimmt `{Hours} * const("Rate")` den Satz jedes Monats, und `{Planned}` darin ist der Wert dieses Monats einer anderen Zeitreihe.
- Der Wert liegt als JSON in einer Spalte (`{"2026-01": 1200, "2026-02": 950}`), deshalb lässt sich das Aggregat in Listen nicht sortieren oder filtern.

![Ein Kundenvertrag: geplanter Umsatz je Monat von Kunde seit bis Vertrag bis, mit seiner Summe](../assets/screenshots/dynamic-entities-time-series-light.webp){ .shot loading=lazy }

## Datensätze

Jedes veröffentlichte Schema bekommt eine Liste unter `/data/{Set}` (`CoworkeeDataTable`: Spalten der Eigenschaften, die in der Liste stehen, Suche über die durchsuchbaren Texte, Facetten, Sortierung, Export, Import), einen Dialog zum Anlegen und Bearbeiten und eine Seite pro Datensatz (`/data/{Set}/{id}`) mit den Gruppen als Tabs, Linie oder Dock-Panels und einem Tab pro Set, das zu ihm gehört oder auf ihn verweist; der offene Tab steht in der Adresse (`?tab=`). Listen und Seiten aktualisieren sich, wenn jemand anderes einen Datensatz ändert.

![Die Liste der Demo-Kunden](../assets/screenshots/dynamic-entities-list-light.webp){ .shot loading=lazy }

![Der Bearbeiten-Dialog eines Kunden mit den Gruppen als Tabs](../assets/screenshots/dynamic-entities-dialog-light.webp){ .shot loading=lazy }

Die Datensatzseite hat außerdem einen Tab pro Files-Eigenschaft mit den Anhängen dieses Slots (hochladen, ansehen, löschen mit Bearbeiten), einen Tab *Verlauf* mit jeder Änderung und dem Wiederherstellen eines früheren Stands (mit der Schema-Einstellung *Verlauf* und `Audit.View`) und *Herunterladen als…* mit den Dokumentvorlagen des Sets (mit der Schema-Einstellung *Dokumente* und dem Pdf-Modul).

![Der Tab Unterlagen eines Umzugs: ein Grundriss und eine Inventarliste angehängt](../assets/screenshots/dynamic-entities-files-light.webp){ .shot loading=lazy }

![Der Verlauf eines Umzugs: Status, Volumen und Notizen geändert, jeweils mit Autor und Zeit](../assets/screenshots/dynamic-entities-history-dark.webp){ .shot loading=lazy }

![Herunterladen als…: die Vorlagen Move sheet und Record sheet als PDF, Word oder HTML](../assets/screenshots/dynamic-entities-documents-light.webp){ .shot loading=lazy }

Die REST-Endpunkte sind `POST /api/v1/dynamic/{set}`, `GET|PUT|DELETE /api/v1/dynamic/{set}/{id}` (`PUT` mit `?concurrencyToken=`), `POST /api/v1/dynamic/{set}/compute` (die berechneten Werte für ungespeicherte Eingaben), `GET .../{id}/raise-preview`, `POST .../{id}/raise` und `GET .../{id}/related`; gelesen wird über OData (`/odata/{Set}`).

## Import aus Dokumenten

Mit der [Dokumentextraktion](extraction.md) und einem KI-Modell entstehen Datensätze aus PDFs und Bildern: einer Rechnung, einem Lieferschein, einer Umzugsliste. Der Import liest die Eigenschaften der aktuellen Version, die als **Beim Import aus Dokumenten lesen** markiert sind (Eigenschaftsdialog, Abschnitt *Dokumente*; im Code `.FromDocuments(description, formatHint, aliases)`). Berechnete Eigenschaften, Verweise, Dateien und Zeitreihen werden nicht gelesen.

**Was die KI erfährt.** Das Schema des Imports entsteht aus diesen Eigenschaften: der Titel (Englisch zuerst), der Typ (eine Auswahl wird zur Liste ihrer Werte, Geld bekommt ein Währungsfeld daneben), *Wo der Wert steht* (Beschreibung), *Format*, *Andere Namen in Dokumenten* (Aliase) und *Beispiele*. Eine ValueList-Eigenschaft sendet die Labels ihrer Liste als *bekannte Werte*: Die KI darf mit einem Text antworten, den die Liste nicht hat; er landet dann in der Prüfung. Ein Dokument kann mehrere Datensätze enthalten: Die Antwort ist eine Liste davon.

**Referenzbilder.** In den Dokument-Einstellungen einer Eigenschaft laden Administratoren (`DynamicEntities.Schemas.Manage`) bis zu drei Bilder früherer Dokumente hoch und markieren die Stelle des Werts in Prozent des Bildes (x, y, Breite, Höhe; die Vorschau zeigt den Rahmen) mit einem Hinweis. Die KI bekommt jedes Bild vor dem Dokument, rot umrahmt und als Beispiel beschriftet, dessen Werte sie nicht übernehmen darf. Bilder gelten pro Installation wie Schemas: Verwenden Sie solche ohne personenbezogene Daten, jede Import-Anfrage enthält sie.

![Ein Referenzbild des Volumens: der Rahmen in Prozent des Bildes und ein Hinweis für die KI](../assets/screenshots/dynamic-entities-reference-pictures-dark.webp){ .shot loading=lazy }

**Der Ablauf.** Die Liste eines Sets zeigt *Aus Dokumenten importieren* in der Werkzeugleiste für Benutzer mit den Berechtigungen Create und Import des Sets, wenn das Schema solche Eigenschaften hat und die App ein KI-Modell hat, das der Benutzer ausführen darf. Im Dialog:

1. **Hochladen** von bis zu zehn Dokumenten (PDF oder Bilder, je höchstens 20 MB, auf Viren geprüft). Jedes startet einen Extraktionsjob; das Panel jedes Dokuments zeigt den Fortschritt live und erlaubt Korrekturen der Werte (das [Extraktionspanel](extraction.md#das-panel)).
2. **Prüfen** macht aus den extrahierten Zeilen Datensätze, ohne zu speichern: Werte werden wie im Bearbeiten-Dialog gelesen (ein unpassender Wert wird zum Problem der Zeile); Texte für Wertelisten werden mit der Liste abgeglichen: Label, Alias, Match-Key (ein so markiertes Attribut), dann eine ähnliche Schreibweise (Ähnlichkeit von mindestens 80 % mit einem eindeutig besten Treffer). Jeder Treffer muss eindeutig sein. Texte ohne Treffer stehen unter *Werte, die die Listen nicht haben*: Wählen Sie den Wert, den sie für diesen Import meinen, oder mit `Schemas.Manage` *Als Alias hinzufügen* (die nächsten Importe finden ihn selbst) bzw. *Als neuen Wert hinzufügen*.
3. **Vorhandene Datensätze.** *Vorhandene Datensätze finden über* nennt die Schlüssel-Eigenschaften (Vorgabe: die eindeutigen unter den gelesenen). Eine Zeile, deren Schlüssel denen eines für den Benutzer sichtbaren Datensatzes gleichen, ändert ihn nach der Strategie: *Unverändert lassen* (überspringen), *Leere Werte füllen*, *Von Hand geänderte Werte behalten* (überschreibt nur Werte, die seit Anlage oder letztem Import kein Benutzer geändert hat: gelesen aus dem [Audit-Trail](auditing.md): Ein Wert, der geändert wurde, bevor der Audit-Trail ihn erfasste, gilt als unverändert), *Überschreiben*.
4. **Speichern** legt die Datensätze einzeln mit den Rechten des Benutzers und den Regeln des Sets an oder ändert sie (dieselben Prüfungen wie im Bearbeiten-Dialog). Die Dokumente werden an die gewählte Files-Eigenschaft jedes Datensatzes gehängt, den sie ergeben haben. Der Audit-Eintrag jeder Änderung trägt den Grund *Document import: Dateiname*. Die Zusammenfassung nennt angelegte, geänderte, übersprungene und fehlgeschlagene Zeilen; Dokumente mit einer fehlgeschlagenen Zeile bleiben für einen weiteren Versuch, die anderen werden entfernt.

![Import aus Dokumenten: ein Umzugsauftrag, von einem lokalen Modell gelesen, der Datensatz geprüft, das Dokument an Unterlagen gehängt](../assets/screenshots/dynamic-entities-document-import-light.webp){ .shot loading=lazy }

Dokumente, die auf einen Import warten, gehören dem Benutzer, der sie hochgeladen hat (höchstens 20 gleichzeitig, nach sieben Tagen entfernt). Ohne Extraktionsmodul oder ohne KI-Modell ist der Knopf ausgeblendet, und die API antwortet 403 `dynamic.import_unavailable`; alles läuft auch mit einem selbst gehosteten Modell (Ollama).

REST: `GET|POST /api/v1/dynamic/{set}/imports` (die Datei als Formularfeld `file`, optional `?ownerId=`), `DELETE .../imports/{id}`, `POST .../imports/check`, `POST .../imports/save`; Referenzbilder unter `GET|POST /api/v1/dynamic-schemas/{key}/reference-images` (`?propertyId=&x=&y=&width=&height=&hint=`), `PUT|DELETE /api/v1/dynamic-schemas/reference-images/{id}` und `GET .../{id}/content`.

## Zuordnungen

Eine **Zuordnung** sagt, wie Datensätze eines Sets zu Datensätzen eines anderen werden: eine Formel je Feld des Ziels, in der [Formelsprache](#formeln), über dem Datensatz der Quelle. Quelle und Ziel sind beliebige Sets, dynamisch oder kompiliert (`Customers` zu einem dynamischen `Leads`, `Moves` zu `Offers`). Administratoren mit `DynamicEntities.Mappings.Manage` pflegen sie unter *Administration → System → Zuordnungen* (nur Host): Titel, *Von*, *Nach*, dann eine Zeile je Feld des Ziels (die Felder, die der Import füllen kann; bei einem dynamischen Ziel die Eigenschaften seiner aktuellen Version ohne Formel, Dateien, Zeitreihen und „gehört zu“). Eine leere Formel lässt das Feld leer; ein Pflichtfeld ohne Formel ist markiert (Pflicht durch den Typ oder, bei einem dynamischen Ziel, durch sein Schema). Die Regeln nutzen den [Formel-Editor](#formeln) mit dem Feld-Explorer daneben. Der Editor rechnet jede Regel beim Tippen an fünf Datensätzen der Quelle, nennt die Regeln, die an allen scheitern, und zeigt unter jeder Regel ihren **Live-Wert** (ein Feld, das einen Datensatz aufnimmt, zeigt dessen Titel) für einen Datensatz der Vorschau (*Live-Werte von* oder ein Klick auf eine Zeile der Vorschau). *Nach Namen zuordnen* füllt die leeren Felder aus Feldern der Quelle mit gleichem oder ähnlichem Namen (`CustomerName` aus `Customer_Name`), ein Feld, das einen Datensatz nimmt, auch aus einer Referenz gleichen Namens (`{Customer}`, ihre Id), ohne KI; *Mit KI vorschlagen* erscheint nur, wenn ein KI-Modell eingerichtet ist, und füllt die leeren Felder (die KI sieht Namen, Beschriftungen und Typen der Felder, keine Werte).

![Der Zuordnungs-Editor, dunkel: die Vervollständigung bietet die Mitglieder des Kunden an, rechts die Felder der Quelle](../assets/screenshots/dynamic-entities-mapping-editor-dark.webp){ .shot loading=lazy }

```text
Code      = 'L-' & {Number}
Size      = round({Volume} * 1.1, 2)
Customer  = {Customer.Name}
Contact   = coalesce({Customer.Mail}, 'unknown')
```

![Eine Zuordnung von Umzügen zu Umzugskunden: Nach Namen zuordnen hat vier Felder gefüllt, unter jeder Regel ihr Live-Wert, der Explorer mit den Mitgliedern des Kunden](../assets/screenshots/dynamic-entities-mapping-editor-light.webp){ .shot loading=lazy }

Formeln lesen die Quelle wie die Formeln einer Eigenschaft: `{Feld}`, Referenzen mit `{Ref.Feld}`, `owner.`, `children("Set")`, Wertelisten und Konstanten. Eine Regel liest nur, was der Nutzer lesen darf: Eigenschaften mit Leserecht, Referenzen auf Sets ohne View-Recht und sensible oder verborgene Member kompilierter Sets lassen das Speichern (und die Ansicht) mit den Namen scheitern, die nicht lesbar sind. Referenzierte, übergeordnete und untergeordnete Datensätze werden durch die Zeilen- und [Datenfilter](../features/data-filters.md) des Nutzers gelesen: ein Datensatz, den er nicht sieht, gibt keinen Wert; eine Eigenschaft mit Leserecht eines anderen Datensatzes wird nie gelesen (ein Fehler der Regel), und `children()` liest höchstens 5000 Datensätze je Set und Datensatz.

### Aus einem kompilierten Set

Ein kompiliertes Set liest sich genauso, über das EF-Modell der App: ein einfacher Member (`{Number}`; ein Enum mit seinem Namen, `Sea`), eine Referenz über ihren Pfad (`{PortOfLoading.UnLoCode}`, höchstens drei Referenzen tief) und eine Sammlung über `children("Containers")`, mit einem Member für `sum`, `min`, `max`, `avg` (`sum(children("Containers").Weight)`) oder ohne für `count`. Der Editor bietet die Referenzen und Sammlungen neben den einfachen Membern an. Jede Zeile, die ein Pfad erreicht, wird so gelesen, wie ihr eigenes Set sie für den Nutzer listet: Ein Set, das er nicht sehen darf, lehnt die Regel ab, eine Zeile, die seine Zeilen- oder Datenfilter verbergen, gibt keinen Wert (eine Referenz) oder fällt weg (eine Sammlung), und es zählen nur die Member, die er lesen darf. Eine Sammlung, deren Typ kein eigenes Set hat (Container, die es nur in ihrer Sendung gibt), bietet ihre einfachen Member an, die nicht sensibel sind. Ein Pfad, der bei einem Datensatz endet (`{PortOfLoading}`) oder eine Sammlung wie eine Referenz liest (`{Containers.Number}`), ist ein Fehler seiner Regel, der sagt, was stattdessen zu schreiben ist.

Ein durchgerechnetes Beispiel: Sendungen einer Speditions-App (kompiliert, `CalculatedShipment` mit Häfen, Containern und Transportart) in ein dynamisches Set `ShipmentRecords`, übertragen mit `Number` als Schlüssel, danach an einen Carrier geschickt:

```csharp
public sealed class Shipment : AuditedEntity, IMultiTenant
{
    public Guid TenantId { get; set; }
    public required string Number { get; set; }
    public ShipmentMode Mode { get; set; }                  // Sea, Air, Road
    public Guid? PortOfLoadingId { get; set; }
    public Port? PortOfLoading { get; set; }                // ein eigenes Set ("Ports"), mit Berechtigung und Zeilenfiltern
    public Guid? PortOfDischargeId { get; set; }
    public Port? PortOfDischarge { get; set; }
    public List<ShipmentContainer> Containers { get; set; } = [];   // kein eigenes Set
}
```

```text
Number  = {Number}
From    = {PortOfLoading.UnLoCode}
To      = {PortOfDischarge.UnLoCode}
Mode    = {Mode}
Boxes   = count(children("Containers"))
Weight  = sum(children("Containers").Weight)
```

*Übertragen* schreibt die gewählten Sendungen (höchstens 1000 je Übertragung) in `ShipmentRecords`; mit dem Schlüssel `Number` aktualisiert eine zweite Übertragung sie. Eine [Bindung](external-apis.md#bindungen) auf `ShipmentRecords` (`body.route = {From} & '-' & {To}`) schickt sie dann an die API. Dieselben Regeln funktionieren auch in einer Bindung auf dem kompilierten Set selbst, ohne das dynamische Set dazwischen: siehe das Beispiel dort. Die Datensätze werden mit dem geladen, was die Regeln lesen (eine Abfrage je Sammlung), bevor die Regeln laufen.

**Wo sie wirken.** Die Liste eines Sets und die Seite eines Datensatzes haben ein Menü *Zuordnungen* mit einem Eintrag je Zuordnung aus diesem Set:

- **Ansehen als: *Ziel*** zeigt die Datensätze (die Liste: die ausgewählten Zeilen, ohne Auswahl alle, die der Nutzer sieht, höchstens 200; die Datensatzseite: diesen) als Ziel berechnet, nur lesend. Nichts wird gespeichert, kein Datensatz entsteht. Braucht Leserecht auf der Quelle.
- **Übertragen nach: *Ziel*** macht jeden Datensatz zu einem neuen Datensatz des Ziels (die Liste: die ausgewählten Zeilen, höchstens 1000, ohne Auswahl ist der Eintrag aus und die Bestätigung nennt die Anzahl; die Datensatzseite: diesen). Mit einem **Schlüssel bei wiederholter Übertragung** (ein Zielfeld, das die Zuordnung füllt, z. B. `Code`) wird stattdessen der Datensatz des Ziels mit gleichem Wert aktualisiert, eine erneute Übertragung derselben Datensätze legt also keine Dubletten an; ohne ihn legt jede Übertragung Datensätze an. Der Eintrag erscheint nur Nutzern, die das Ziel importieren dürfen. Zuerst werden die Regeln berechnet; scheitert eine an irgendeinem Datensatz, startet nichts. Die neuen Datensätze laufen durch den [Import](../web/import-export.md) des Ziels als Hintergrundjob (Fortschritt unter *Import und Export*, das Realtime-Topic des Nutzers, fehlerhafte Zeilen als CSV, *Import rückgängig machen*), mit den Rechten des Nutzers: Lesen auf der Quelle, Create und Import auf dem Ziel.

![Anzeigen als: vier ausgewählte Umzüge als Angebote berechnet, nichts gespeichert](../assets/screenshots/dynamic-entities-view-as-dark.webp){ .shot loading=lazy }

Zuordnungen gehören der Installation (wie Schemas), die Datensätze, die sie lesen und schreiben, dem Mandanten des Nutzers. Sets und Zielfelder tragen die Titel ihres Schemas in der Sprache des Nutzers. Änderungen erreichen offene Listen und Editoren live.

**Aus Code.** Jede Operation ist ein Dispatcher-Request (`ListDynamicMappingsQuery`, `GetDynamicMappingQuery`, `SaveDynamicMappingCommand`, `DeleteDynamicMappingCommand`, `GetDynamicMappingFieldsQuery`, `PreviewDynamicMappingQuery`, `SuggestDynamicMappingRulesQuery`, `ViewDynamicMappingQuery`, `TransferDynamicMappingCommand`), so erreichen [Assistent und MCP](ai.md) Auflisten, Ansehen und Übertragen mit denselben Prüfungen; Verwalten braucht `DynamicEntities.Mappings.Manage`. Dahinter `DynamicMappings` (scoped): `ListAsync`, `SaveAsync`, `PreviewAsync`, `ViewAsync(id, ids)`, `TransferAsync(id, ids)`, `SuggestAsync`. Die Auswertung selbst ist `MappingEvaluator` in `Coworkee.OData` (mit dem Datentransfer registriert) und funktioniert auch ohne dynamische Entitäten: `MappingEvaluator.Evaluate(values, rules, today)` rechnet `MappingRule(Target, Formula)` über einem Dictionary (verschachtelte Objekte und JSON eingeschlossen), `EvaluateAsync(set, records, rules)` über Datensätzen eines registrierten Sets mit den Leserechten des Nutzers.

REST: `GET /api/v1/dynamic-mappings` (`?source=`), `GET .../fields?source=&target=`, `POST .../preview`, `POST .../suggest`, `GET|PUT|DELETE .../{id}` (`PUT ?concurrencyToken=`), `POST /api/v1/dynamic-mappings`, `POST .../{id}/view` (Body `{ "ids": [...] }`, oder leer für die ersten 200 sichtbaren Datensätze) und `POST .../{id}/transfer` (Body `{ "ids": [...] }`, Pflicht: eine Übertragung nimmt nie standardmäßig das ganze Set). Der Body von Speichern nimmt `keyTarget`; die Liste antwortet `canTransfer` je Zuordnung.

## Berechtigungen und Mandanten

Jedes Schema definiert `Dynamic.<Key>.View`, `.Create`, `.Edit`, `.Delete`, `.Import` und `.Export` (`DynamicEntitiesPermissions.View("Move")`), im Rollen-Editor unter *Dynamic entities* mit dem Titel des Schemas. Administratoren haben sie über die Systemrolle *Admin*. Eine Eigenschaft kann eine eigene Leseberechtigung (ohne sie ist der Wert in Listen, Dialogen und OData verborgen) und Schreibberechtigung nennen. Mit dem Berechtigungsmodus *Owner* nutzt ein Schema die des Schemas, das sein „gehört zu" nennt.

Datensätze gehören einem Mandanten (`TenantId`, der Abfragefilter des Mandanten); ein Schema kann auf ausgewählte Mandanten beschränkt werden. [Datenfilter](../features/data-filters.md) gelten für dynamische Sets wie für kompilierte.

## Was heute mit dynamischen Sets geht

| Funktion | Dynamische Sets |
|---|---|
| OData (`$filter`, `$orderby`, `$select`, `$expand` von Schema-Verweisen, `$count`) | ja |
| Facetten (Werte, Bereich; ein Verweis oder "gehört zu" zählt nach der Anzeige des Ziels, eine Werteliste nach dem Titel des Werts) und Listensuche (`$search` über durchsuchbare Texte) | ja: die Einstellung *Facette* einer Eigenschaft gehört zum Datensatztyp, eine Änderung veröffentlicht einen neuen Typ |
| Export und Import von Datensätzen (Datentransfer) | ja, mit den Import- und Export-Berechtigungen des Sets |
| Echtzeit (Listen und Datensatzseiten aktualisieren sich) | ja |
| Änderungsprotokoll und [Verlauf](auditing.md) (Änderungen erfasst, sensible Werte maskiert, Wiederherstellen eines früheren Stands) | ja, mit der Einstellung *Verlauf* des Schemas: die Datensatzseite hat einen Tab *Verlauf* für Benutzer mit `Audit.View`; Wiederherstellen ist eine Bearbeitung (Bearbeiten-Berechtigung des Sets, Version und Regeln des Datensatzes) |
| [Berichte](reporting.md) | ja: der Berichtsdesigner bietet veröffentlichte Sets als Quellen an |
| [Webhooks](webhooks.md), [Alarme](alerts.md) | ja, mit `AddAllEntities()`: Ereignisse `<set>.created/updated/deleted` (die Einstellung *Webhooks* des Schemas schaltet sie ab) und Regeln über das Set |
| Export und Löschung personenbezogener Daten | die Versionen, die ein Benutzer veröffentlicht hat, die Jobs, die er gestartet hat, und die Dokumente, die auf seinen Import warten (die Löschung entfernt sie); Werte in Datensätzen sind Daten des Mandanten |
| [Globale Suche](search.md) | ja, mit der Einstellung *Suche* des Schemas: die Anzeige (oder der erste durchsuchbare Text) ist der Titel des Treffers, ein Treffer öffnet die Liste |
| Files-Eigenschaft | ja: ein [Anhang](attachments.md)-Platz pro Files-Eigenschaft und ein Tab auf der Datensatzseite; sichtbar für alle, die den Datensatz sehen, änderbar mit Bearbeiten |
| Dokumente aus Vorlagen | ja, mit der Einstellung *Dokumente* des Schemas: Datensatzseite und Liste bieten *Herunterladen als…*, wenn das Pdf-Modul an ist |
| [Import aus Dokumenten](#import-aus-dokumenten) | ja, mit Extraktionsmodul und KI-Modell: Datensätze aus PDFs und Bildern, vor dem Speichern geprüft |
| [Zuordnungen](#zuordnungen) | ja: ansehen als und übertragen nach einem anderen Set (dynamisch oder kompiliert) mit einer Formel je Feld |
| Kommentare, Tags | nein |

## Entwickler-API

`IDynamicEntities` (scoped) liest und schreibt Datensätze aus dem Code der App, als der aktuelle Benutzer:

```csharp
var moves = dynamicEntities.Set("Moves");                       // das Entity Set oder der Schlüssel des Schemas
var move = await moves.FindAsync(id);                            // null, wenn der Benutzer ihn nicht sehen darf
var number = move!.GetValue<string>("Number");
await moves.UpdateAsync(id, r => r.SetValue("Status", "Done")); // sendet nur, was sich geändert hat
var created = await moves.CreateAsync(new { Number = "M-2", Customer = customerId, Price = 900m, PriceCurrency = "EUR" });
await moves.DeleteAsync(created);

var open = await moves.Query().Where("Status == @0", "Open").OrderBy("Number desc").Take(10).ToListAsync();

public sealed record Move(string Number, DateOnly? Date, decimal? Volume);
var big = await dynamicEntities.Set<Move>("Moves").Query().Where(m => m.Volume > 10).ToListAsync();   // läuft als SQL

dynamic d = move.AsDynamic();                                    // d.Number, d.Status = "Done"
var values = DynamicRecords.From(dynamicEntities.Schema("Moves")!, someObjectOrDictionaryOrJson);
```

- **Wer handelt:** in einem Request der angemeldete Benutzer; in einem Seed-Contributor das System mit allen Berechtigungen im Mandanten des Seeds; in einem Hintergrundjob Benutzer und Mandant des Jobs. Lesen braucht View und sieht, was dieser Benutzer sieht (Mandant, Datenfilter, „gehört zu"). Schreiben geht über die Datensatz-Commands: die Regeln der Version des Datensatzes, die Berechtigungen des Sets, Änderungsprotokoll, Echtzeit, Webhooks. Ein abgelehntes Schreiben wirft `DynamicRecordException` mit den Fehlern (`Errors[0].Code`, etwa `dynamic.required`, `auth.forbidden`, `dynamic.set_not_found`).
- **`Where(string)`** ist System.Linq.Dynamic.Core über die Member des Datensatztyps: ein Verweis ist sein Schlüssel (`CustomerId`), die Währung von Geld `PriceCurrency`.
- **Typisierte Sichten** (`Set<T>`) ordnen die Eigenschaften von `T` oder die Parameter seines Konstruktors nach Namen zu; die erste Nutzung wirft `InvalidOperationException` mit jedem Member, das dem Schema fehlt oder dessen Typ nicht passt.
- **`Schema(keyOrSet)`** liefert das Schema, wie dieser Host es bedient.

### Schemas im Code deklarieren

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddDynamicEntities(o => o
    .ValueList("MoveTypes", l => l
        .Title("en", "Move type").Title("de", "Umzugsart")
        .Attribute("Rate", DynamicAttributeType.Number, perPeriod: true)
        .Value("Private", v => v.Title("de", "Privat").Attribute("Rate", null, new DateOnly(2026, 12, 31), 85).Attribute("Rate", new DateOnly(2027, 1, 1), null, 90))
        .Value("Office", v => v.Alias("Business").Attribute("Rate", null, null, 110)))
    .Schema("Customer", s =>
    {
        s.EntitySet("Customers").Title("en", "Customer").Title("de", "Kunde").DisplayTemplate("{{Name}}").GroupingStyle(DynamicGroupingStyle.Tabs);
        s.Group("Contact", ("en", "Contact"), ("de", "Kontakt")).Group("Contract", ("en", "Contract"), ("de", "Vertrag"));
        s.Text("Name").Required().Unique().Searchable().InGroup("Contact");
        s.Choice("Status", "Active", "Paused").Default("Active").Facet(FacetMode.Values).InGroup("Contract");
        s.Date("Since").InGroup("Contract");
        s.Date("Until").InGroup("Contract");
        s.TimeSeries("Revenue", "Since", "Until").InGroup("Contract");            // eine Zahl pro Monat, die Liste zeigt die Summe
    })
    .Schema("Move", s =>
    {
        s.EntitySet("Moves").DisplayTemplate("{{Number}} - {{Customer.Name}}").PermissionMode(DynamicPermissionMode.Owner);
        s.Text("Number").Required().Unique();
        s.Reference("Customer", "Customer").BelongsTo().Required();
        s.ValueList("Type", "MoveTypes");
        s.Number("Volume").Min(0).Facet(FacetMode.Range);
        s.Number("Estimate").Formula("round({Volume} * {Type.Rate}, 2)");
    }));
```

In einem Modul der App aufrufen (in seinem `ConfigureServices`), damit auch der Migrations-Host es sieht. Ein Schema verweist nur auf Schemas, die vor ihm deklariert oder schon veröffentlicht sind. Der Seed-Contributor `CodeSchemaSync` (Order -100, einmal pro Lauf) veröffentlicht sie, wenn die Migrationen laufen: ein fehlendes Schema wird Version 1 (`Source = Code`), eine geänderte Deklaration die nächste Version, Titel oder Reihenfolge allein ändern die aktuelle. Eine deklarierte Eigenschaft zu entfernen oder umzutypisieren stoppt den Seed mit einer Meldung, die Schema und Eigenschaft nennt; nichts wird geschrieben. Seed-Contributors mit höherer Order laufen danach und können schon Datensätze der neuen Sets schreiben (das `DemoRecords` der Demo tut es).

Eine Werteliste aus dem Code wird vor den Schemas abgeglichen: angelegt, wenn sie fehlt, ihre Titel, Attribute und deklarierten Werte bei jedem Lauf neu gesetzt; Werte aus der Verwaltung bleiben. Die Id eines deklarierten Werts ist in jeder Installation dieselbe, `DynamicValueListBuilder.ValueId("MoveTypes", "Office")`, so können Code und Seeds sie setzen (`CreateAsync(new { Number = "M-2", Type = DynamicValueListBuilder.ValueId("MoveTypes", "Office") })`).

In der Verwaltung sagt ein Schema aus dem Code das; Administratoren können dort Eigenschaften und Gruppen hinzufügen, die Eigenschaften aus dem Code werden angezeigt, nicht entfernt oder geändert (`dynamic.declared_in_code`). In der Oberfläche hinzugefügte Eigenschaften bleiben, wenn sich der Code ändert.

### Namen, die andere Funktionen als Sets lesen

`IEntitySetNameReservation` (in `Coworkee.OData`) nennt Entity-Set-Namen, die eine Funktion als ihre eigenen liest, etwa die berechneten Quellen der [Berichte](reporting.md). Die Schema-Regeln fragen jede registrierte Reservierung und lehnen ein Schema ab, dessen Entity Set (oder Schlüssel) vergeben ist, damit ein dynamisches Set nie hinter dem Namen einer anderen Funktion verschwindet. Eine eigene registrieren, wenn eine Funktion der App Namen wie Entity Sets liest:

```csharp
internal sealed class MyNames : IEntitySetNameReservation
{
    public bool IsTaken(string name) => string.Equals(name, "Dashboards", StringComparison.OrdinalIgnoreCase);
}

services.AddSingleton<IEntitySetNameReservation, MyNames>();
```

## Export und Import von Schemas

*Exportieren* (Liste oder Menü des Editors) schreibt die gewählten Schemas mit allen Versionen als JSON (`GET /api/v1/dynamic-schemas/export?keys=...`); *Importieren* nimmt eine solche Datei (`POST /api/v1/dynamic-schemas/import`, die Datei als Body) und meldet pro Schema: angelegt, Versionen hinzugefügt, als Entwurf importiert, unverändert oder fehlgeschlagen mit Grund. Damit wandern Schemas von einer Test- in eine Produktionsinstallation; Datensätze wandern mit dem Datentransfer des jeweiligen Sets.

## Der Demo-Inhalt

Mit `--samples` (Standard) und der Option deklariert das Template eine Werteliste und zwei Schemas in `src/MyApp.Infrastructure/DemoSchemas.cs`:

- **MoveTypes** (Werteliste): *Private* und *Office*, jeweils mit einem `Rate` pro m³ pro Zeitraum (*Private* 85 bis Ende 2026, 90 ab 2027).
- **DemoCustomer** (`DemoCustomers`, Titel *Demo-Kunde*): `Name` (Pflicht, eindeutig), `Email`, `Phone`, `Since`, `Until`, `Revenue` (Zeitreihe von `Since` bis `Until`), `Status` (Active, Paused, Werte-Facette); Gruppen *Kontakt* und *Vertrag* als Tabs; Anzeige `{{Name}}`.
- **DemoMove** (`DemoMoves`, Titel *Demo-Umzug*): `Number` (Pflicht, eindeutig), `Customer` (gehört zu), `Date`, `Type` (Werteliste *MoveTypes*, Werte-Facette), `Volume` (Minimum 0, Bereichs-Facette), `Estimate` (Formel `round({Volume} * {Type.Rate}, 2)`), `Price` (Geld), `Status` (Open, Planned, Done, Werte-Facette), `Notes`, `Papers` (Dateien); `Number`, `Date`, `Type`, `Volume` und `Price` liest der Import aus Dokumenten; Anzeige `{{Number}} - {{Customer.Name}}`; Berechtigungsmodus Owner.

`src/MyApp.Migrations/DemoRecords.cs` legt in einer neuen Entwicklungsdatenbank drei Kunden mit acht Umzügen an; die gemeinsamen Demo-Rollen bekommen `Dynamic.DemoCustomer.View` (und über den Owner-Modus die Umzüge). Die Namen beginnen mit *Demo*, weil Schlüssel und Entity Set eines Schemas keine Entität der App wiederholen dürfen (die Schemaregeln lehnen einen Namen ab, den eine kompilierte Entität oder ihr Set trägt): Die Starter-Specs *Shop*, *ERP* und *Workshop* haben ein eigenes `Customer`, und das kann jede App haben, die die Option später einschaltet (`coworkee add dynamicEntities`). `tests/MyApp.Api.Tests/DemoSchemaTests.cs` prüft, dass die Schemas veröffentlicht werden, ein Umzug zu seinem Kunden gehört, seine Schätzung aus dem Satz seiner Art berechnet wird und die View-Berechtigung beide liest, ohne zu schreiben. Die drei Dateien löschen, um ohne sie zu starten; die veröffentlichten Schemas bleiben in der Datenbank, bis sie archiviert werden.

## Betrieb

- **Mehrere Replikate:** Ein Veröffentlichen erhöht eine Generationsnummer in `cw.DynamicEntityStates`; jedes Replikat vergleicht sie einmal pro Request, der eine dynamische Route berührt, und baut seine Sets vor der Antwort neu, also sieht kein Request veraltete Spalten. Echtzeit informiert offene Browser.
- **Das Schema `dyn`** enthält eine Tabelle pro Schema (`dyn.Moves`), angelegt und geändert durch Veröffentlichen, nicht durch Migrationen. Datenbank-Backups enthalten es: [Backups](backups.md) und `coworkee db backup` kopieren die ganze Datenbank. Kerntabellen und `dyn` zusammen wiederherstellen.
- **Provider:** PostgreSQL und SQL Server. Unter SQLite heißen die Tabellen `dyn_<Set>` (keine Schemas); es besteht die Tests, ist aber für die Entwicklung gedacht.
- **Keine wiederholende Ausführungsstrategie:** Veröffentlichen, Anheben und Speichern zusammengehöriger Datensätze öffnen eine eigene Transaktion; eine Verbindung mit `EnableRetryOnFailure` endet dort in der Exception von EF. `UseCoworkeeDatabase` und das Template schalten keine Wiederholungen ein.
- **Geladene Typen bleiben:** Jede Form eines Schemas ist ein im Speicher erzeugter Typ; ein alter bleibt geladen, bis der Prozess neu startet (wenige Kilobyte pro Veröffentlichung).

## Grenzen

- „Gehört zu" zielt nur auf Schemas; ein dynamischer Datensatz kann noch nicht zu einem kompilierten Datensatz (einer Sendung) gehören.
- Der Anzeigetext eines Datensatzes wird beim Speichern abgelegt: Einen Kunden umzubenennen ändert die Anzeige seiner Umzüge erst, wenn sie erneut gespeichert werden.
- Schemas, Wertelisten und Konstanten gelten pro Installation, nicht pro Mandant.
- Berechnete Werte werden gespeichert: Ein mit dem heutigen Satz berechneter Wert bleibt, bis der Datensatz erneut gespeichert oder neu berechnet wird; die Änderung eines verwiesenen Datensatzes (`{Customer.Name}`) wird nicht verfolgt.
- Das Aggregat einer Zeitreihe lässt sich in Listen nicht sortieren oder filtern.
- Noch nicht: Mappings und Sendungen an externe APIs (spätere Teile), Kommentare und Tags an Datensätzen.
- Der Import aus Dokumenten speichert in der Anfrage: einige hundert Zeilen pro Prüfen und Speichern sind kein Problem, größere Mengen gehören in den Datentransfer des Sets.
- Das Anheben einer Version schreibt einen Protokolleintrag am Datensatz, bei dem es begann, nicht einen pro geändertem Datensatz.
