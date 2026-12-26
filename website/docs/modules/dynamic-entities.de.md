# Dynamische Entitäten

Mit `Coworkee.DynamicEntities` (Server) und `Coworkee.Client.Blazor.DynamicEntities` (Client) legen Administratoren neue Arten von Datensätzen an, während die App läuft: Kunden, Umzüge, Fälle, Geräte. Dafür beschreiben sie ein **Schema** mit Gruppen und typisierten Eigenschaften. Ist ein Schema veröffentlicht, ist es ein Entity-Set wie eines, das in C# geschrieben ist. Es hat:

- eine eigene Tabelle, Berechtigungen, Mandanten und Audit-Log
- OData mit Filtern, Sortierung, Facetten und Export, dazu Import und Realtime
- eine Listenseite, einen Bearbeiten-Dialog und eine Seite pro Datensatz

Schemas haben Versionen, und Datensätze behalten die Version, mit der sie gespeichert wurden. Ein Datensatz kann außerdem zu einem anderen **gehören**, wie ein Umzug zu seinem Kunden. Die Seite des Besitzers zeigt dann, was zu ihm gehört.

Nutze sie für Daten, die die Benutzer der App selbst gestalten und die sonst auf ein Release warten müssten. Daten mit eigener Logik (Workflows, Berechnungen im Code, Anbindungen) sind in kompilierten Entities besser aufgehoben. Beides kann nebeneinander bestehen, und Code kann dynamische Datensätze über [eine typisierte API](#entwickler-api) lesen und schreiben.

![Die Schemas einer App: Titel, Schlüssel, Entity-Set, Version, Datensätze, aus dem Code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Einschalten

- **Neue App:** `coworkee new MyApp --dynamic-entities`. Die Option braucht die [Dateien](files.md), die standardmäßig an sind; *Everything* enthält sie. Mit Beispielen (Standard) bekommt die App auch die [Demo-Schemas](#der-demo-inhalt).
- **Bestehende App:** `coworkee add files dynamicEntities` oder, wenn die Dateien schon an sind, `coworkee add dynamicEntities`. Das fügt die Pakete, das Modul, die Client-Registrierung, die Router-Assembly und die Migration `AddDynamicEntities` hinzu.
- **Von Hand:**

```csharp
// API und Migrationen: Tabellen, Endpunkte, Berechtigungen, die Laufzeit, die veröffentlichte Schemas zu Entity-Sets macht
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly-Client: Listen unter /data/{Set}, die Datensatzseiten, die Schema-Verwaltung, Navigationseinträge
builder.Services.AddCoworkeeDynamicEntities(baseAddress);
```

Füge `typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly` zu den Assemblies des Routers hinzu (in `Routes.razor` und in `AddAdditionalAssemblies` des Web-Hosts). Lege danach eine Migration an. Sie bringt die Kerntabellen `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates`, `cw.DynamicSchemaJobs`, `cw.DynamicValueLists`, `cw.DynamicListValues` und `cw.DynamicConstants`. Die Tabellen der Datensätze gehören nicht zu den Migrationen: Sie werden im Datenbankschema `dyn` angelegt und geändert, wenn ein Schema veröffentlicht wird.

## Schemas, Eigenschaften und Gruppen

*Administration → System → Schemas* (`DynamicEntities.Schemas.Manage`, nur Host) führt die Schemas mit Titel, Schlüssel, Entity-Set, Version und Anzahl der Datensätze auf. Ein Chip kennzeichnet Entwürfe, archivierte Schemas und Schemas aus dem Code. Hier legst du Schemas an, importierst, exportierst, archivierst und stellst sie wieder her; archivierte kannst du endgültig löschen.

Schemas gelten einmal pro Installation; ihre Datensätze gehören dem jeweiligen Mandanten. „Nur Host“ gilt auch für die API: Jede Anfrage an Schemas, Wertelisten, Konstanten, Referenzbilder und Zuordnungen (`[HostOnly]`) wird Benutzern anderer Mandanten mit `403 auth.host_only` beantwortet, auch deren Administratoren.

*Neues Schema* fragt nur nach dem Titel. Der Schlüssel wird daraus als Name in PascalCase gebildet (`Moving customer` → `MovingCustomer`, Umlaute als ae/oe/ue), das Entity-Set als Plural des Schlüssels (`MovingCustomers`). Beide kannst du im Dialog ändern, bevor das Schema angelegt wird. Das Entity-Set bleibt änderbar, solange das Schema ein Entwurf ist.

![Neues Schema: der Titel, dazu der Schlüssel und der Listenname, die daraus gebildet werden](../assets/screenshots/dynamic-entities-new-schema-dark.webp){ .shot loading=lazy }

Ein Schema hat:

- einen **Schlüssel** (`Move`), der auch der Name seines Datensatztyps und seiner Berechtigungen ist
- ein **Entity-Set** (`Moves`), das OData-Set und die Adresse `/data/Moves`
- Titel pro Sprache und ein Icon
- eine Anzeigevorlage (`{{Number}} - {{Customer.Name}}`), den Text, der in Verweisen, Suchen und Titeln für einen Datensatz steht
- einen Gruppierungsstil für Bearbeiten-Dialog und Datensatzseite: eine Linie, Tabs oder Dock-Panels
- einen Berechtigungsmodus und bei Bedarf die Mandanten, auf die es beschränkt ist
- eine Einstellung, ob es in der Navigation erscheint

![Der Editor eines Schemas aus dem Code: der Hinweis, die Statusleiste, Gruppen mit ihren Eigenschaften](../assets/screenshots/dynamic-entities-editor-light.webp){ .shot loading=lazy }

Eigenschaften liegen in Gruppen; du kannst sie innerhalb einer Gruppe und von einer in die andere ziehen. Für jede Eigenschaft stellst du ein:

- Name (nach dem Veröffentlichen fest), Typ, Titel und Beschreibungen pro Sprache, Gruppe
- Pflicht (blockiert das Speichern oder warnt nur), Standardwert, eindeutig, indiziert
- Minimum, Maximum, Länge, Muster
- ob sie in der Liste und im Dialog sichtbar ist, Facette (aus, Werte, Bereich), durchsuchbar
- sensibel (im Audit-Log maskiert), optional eine Lese- und eine Schreibberechtigung
- eine [Formel](#formeln), die den Wert berechnet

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
| Reference | `Guid?` `<Name>Id`, dazu die Navigation `<Name>`, wenn das Ziel ein Schema ist | uuid; keine bei „gehört zu“ (der Schlüssel ist `OwnerId`) |
| ValueList | `Guid?`, die Id des [Werts](#wertelisten) | uuid |
| TimeSeries | `string`, JSON `{"2026-01": 1200}` ([Zeitreihen](#zeitreihen)) | Text ohne Grenze |
| Files | keins | keine |

Jede Spalte ist nullable, denn Pflicht, Bereiche und Muster sind Regeln der Version des Datensatzes und nicht der Datenbank. Eine umbenannte Eigenschaft behält ihre Spalte. Bekommt eine Eigenschaft einen neuen Typ, kommt eine neue Spalte hinzu (`<Name>_2`), und das Veröffentlichen kann die Werte umwandeln.

## Versionen

Änderungen landen zuerst in einem **Entwurf**. Die Statusleiste sagt, ob es welche gibt, ob nur kosmetische Änderungen live gingen oder ob der Entwurf veröffentlicht werden muss.

- **Kosmetische Änderungen** (Titel, Beschreibungen, Reihenfolge, Gruppen, Anzeigeoptionen) ändern sofort die aktuelle Version. Dabei entstehen kein neuer Typ und keine neuen Spalten.
- **Veröffentlichen** zeigt zuerst eine Vorschau. Sie führt die Änderungen nach Art auf, die neuen Spalten, die Anzahl der Datensätze und Probleme, die das Veröffentlichen verhindern, etwa Duplikate bei einer Eigenschaft, die jetzt *eindeutig* ist. Für jede Eigenschaft mit neuem Typ zeigt sie, wie viele Werte sich umwandeln lassen, mit Beispielen der übrigen; der Schalter *Werte umwandeln* schaltet die Umwandlung ein. Danach schreibt das Veröffentlichen die nächste Version und ändert die Tabelle in einer Transaktion. Jedes Replikat bekommt das neue Entity-Set ohne Neustart, und offene Listen des Sets zeigen die neuen Spalten binnen Sekunden.
- **Datensätze behalten ihre Version.** Ein mit Version 1 gespeicherter Datensatz öffnet sich mit den Eigenschaften von Version 1, bis er **angehoben** wird. Dafür hat die Datensatzseite *Version anheben* mit einer Vorschau der Änderungen. Ein Datensatz, der zu einem anderen gehört, wird zusammen mit seinem Besitzer angehoben, ebenso alles unter einem Datensatz. Lehnt die neue Version einen Datensatz ab, zum Beispiel weil ein neuer Pflichtwert fehlt, bleibt er auf seiner Version und sagt, warum.
- Der Tab **Versionen** zeigt jede Version mit Autor, Zeit und Notiz, verglichen mit der davor.
- **Ungenutzte Spalten entfernen** (Menü) löscht die Spalten, die keine genutzte Version mehr braucht, weil ihre Eigenschaft entfernt wurde und kein Datensatz mehr eine alte Version hat. Das geschieht nach einer Bestätigung als Job.
- **Archivieren** blendet ein Schema und seine Datensätze für Benutzer aus; *Wiederherstellen* bringt beides zurück.
- **Endgültig löschen** (Menü oder der Hinweis eines archivierten Schemas) entfernt ein archiviertes Schema mit den Datensätzen aller Mandanten, siehe [unten](#ein-schema-endgultig-loschen).

![Die Vorschau beim Veröffentlichen: Änderungen, neue Spalten, Datensätze](../assets/screenshots/dynamic-entities-publish-light.webp){ .shot loading=lazy }

![Versionen im Vergleich mit der vorherigen](../assets/screenshots/dynamic-entities-versions-dark.webp){ .shot loading=lazy }

Das Anheben von Datensätzen, das Umwandeln von Werten und das Entfernen von Spalten laufen als Jobs (`cw.DynamicSchemaJobs`), die du im Tab *Jobs* des Schemas findest.

### Ein Schema endgültig löschen

Der Dialog zählt die Datensätze, ihre Dateien und die Datensätze, die zu ihnen gehören. Er bietet vorher *Definition exportieren* an (Definition und Versionen; die Datensätze exportierst du aus der Liste) und verlangt, dass du den Schlüssel noch einmal eintippst.

Braucht noch etwas das Schema, führt der Dialog stattdessen das auf:

- ein anderes Schema, das darauf verweist, in irgendeiner Version oder in seinem Entwurf
- eine Zuordnung oder API-Bindung, die seine Liste nennt
- den Code der App, der es deklariert
- einen Job auf seinen Datensätzen, der wartet oder läuft

Das Löschen läuft als Job (Tab *Jobs*, Art *Endgültig löschen*). In einer Transaktion entfernt er die Tabelle, die Dateien, die Versionen, die auf einen Import wartenden Dokumente, die Referenzbilder, die Datenfilter und geplanten Exporte seiner Liste und die Vergaben seiner Berechtigungen. Er schreibt einen Audit-Eintrag mit den Zahlen für jeden Mandanten, der Datensätze oder Dateien verloren hat, und für den Mandanten, der gelöscht hat. Das Audit-Log des Schemas und seiner Datensätze bleibt. Listen und Navigation aktualisieren sich sofort in allen Clients.

REST: `GET /api/v1/dynamic-schemas/{key}/deletion` und `DELETE /api/v1/dynamic-schemas/{key}?confirm={key}` (die Antwort ist der Job), beide mit `DynamicEntities.Schemas.Manage`. Speichert eines deiner Module den Namen eines Entity-Sets, registriere ein `IEntitySetUsage` (Coworkee.OData), damit das Set nicht gelöscht wird, solange das Modul es noch nutzt.

![Endgültig löschen: die Zahl der Datensätze, die gelöscht werden, und der eingetippte Schlüssel, sobald nichts das Schema mehr braucht](../assets/screenshots/dynamic-entities-delete-schema-dark.webp){ .shot loading=lazy }

## Verweise und „gehört zu"

Eine Reference-Eigenschaft zeigt auf ein Schema oder auf ein kompiliertes Entity-Set, das für OData registriert ist (etwa Benutzer). Im Bearbeiten-Dialog suchst du das Ziel über seinen Titel; Listen zeigen den Titel. Ist das Ziel ein Schema, hat der Datensatztyp eine Navigationseigenschaft, und `$expand=Customer` und `{{Customer.Name}}` in einer Anzeigevorlage funktionieren. Ist das Ziel ein kompiliertes Set, wird nur der Schlüssel gespeichert und der Titel nachgeschlagen (`GET /api/v1/dynamic/lookup/{target}`).

Einen Verweis eines Schemas kannst du als **gehört zu** markieren. Das hat folgende Wirkung:

- Die Seite des Besitzers zeigt einen Tab für jedes Schema, das zu ihm gehört. Der Tab enthält die normale Tabelle, gefiltert auf diesen Besitzer, und dort angelegte Datensätze bekommen den Besitzer gesetzt.
- Mit dem Besitzer wird auch alles (weich) gelöscht, was zu ihm gehört, auf jeder Ebene.
- Ein Kind hat immer die Version, die zu seinem Besitzer passt: Hebst du den Besitzer an, werden seine Kinder mit angehoben.
- Mit dem Berechtigungsmodus **Owner** hat das Kind-Schema keine eigenen Berechtigungen. Wer einen Besitzer sieht, sieht seine Kinder, mit Bearbeiten am Besitzer darf man auch sie bearbeiten, und die Datenfilter des Besitzers gelten.

Schemas, die mit einem einfachen Verweis auf den Datensatz zeigen, bekommen ebenfalls einen Tab. Sein Titel besteht aus Set und Eigenschaft (*Moves (Helper)*).

![Ein Kunde mit seinen Umzügen in einem Tab, und Version anheben](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

## Wertelisten

Eine **Werteliste** ist eine Menge von Werten, aus denen Benutzer in einer Eigenschaft wählen und die Formeln lesen können: Länder mit ihrem Mehrwertsteuersatz, Umzugsarten mit einem Preis pro m³, Kostenstellen. *Administration → System → Wertelisten* (`DynamicEntities.Schemas.Manage`, nur Host) hat zwei Tabs: einen für die Listen mit ihren Werten und einen für die [Konstanten](#konstanten).

- Eine Liste hat einen **Schlüssel** (`Countries`: ein Großbuchstabe, dann Buchstaben und Ziffern), Titel pro Sprache und **Attribute**. Eigenschaften verweisen über den Schlüssel auf die Liste, er ändert sich nie. Ein Attribut hat einen Namen und einen Typ (Text, Zahl, Datum, Ja/Nein) und kann je Zeitraum einen anderen Wert haben. Es lässt sich als *Match-Schlüssel* markieren, der einen Wert bei späteren Importen kennzeichnet, und kann eine *Zieleigenschaft* haben.
- Ein **Wert** hat ein Label (den Namen, den Importe und die API verwenden), Titel pro Sprache, Aliasse (andere Namen, über die ein Import ihn findet), einen Gültigkeitszeitraum und eine Reihenfolge. Zu jedem Attribut hat er einen Wert oder einen pro Zeitraum (*ab*, *bis*, beide optional).
- Eine Eigenschaft vom Typ **ValueList** verweist auf eine Liste. Der Datensatz speichert die Id des Werts und zeigt seinen Titel. Der Dialog bietet die heute gültigen Werte an, dazu den, den der Datensatz schon hat. Ein neu gewählter Wert muss am Tag des Speicherns gültig sein; ein Wert, der inzwischen abgelaufen ist, bleibt am Datensatz.
- **Zieleigenschaft:** Bekommt ein Datensatz beim Speichern einen anderen Wert der Liste, wird der heute gültige Wert des Attributs in diese Eigenschaft kopiert, außer wenn dasselbe Speichern die Eigenschaft selbst ändert. So kommt zum Beispiel der Mehrwertsteuersatz des gewählten Landes in das eigene `VatRate` des Datensatzes, das Benutzer danach ändern können.
- Listen, Werte und Konstanten gelten einmal pro Installation, wie Schemas. Wer ein Schema sehen darf, bekommt auch die Werte der Listen, die es verwendet (Labels und Titel, aber keine Attribute). Facetten und Listen zeigen die Titel.
- Eine Liste oder einen Wert kannst du nicht löschen, solange Schemas sie verwenden, ebenso wenig ein Attribut oder eine Konstante, die eine Formel liest (`dynamic.in_use`). Jede Änderung erreicht offene Seiten sofort.

![Die Wertelisten: Verpackung mit einem Preis je Zeitraum neben den Umzugsarten aus dem Code](../assets/screenshots/dynamic-entities-value-lists-light.webp){ .shot loading=lazy }

![Ein Wert einer Liste: Titel, Aliasse und sein Preis je Zeitraum](../assets/screenshots/dynamic-entities-list-value-dark.webp){ .shot loading=lazy }

REST: `GET|POST /api/v1/dynamic-value-lists`, `PUT|DELETE /api/v1/dynamic-value-lists/{key}`, `GET|POST .../{key}/values`, `PUT|DELETE .../{key}/values/{id}` (`PUT` mit `?concurrencyToken=`).

### Konstanten

Eine **Konstante** ist ein benannter Wert pro Zeitraum, den Formeln mit `const("Rate")` lesen: ein Mehrwertsteuersatz, ein Treibstoffzuschlag, ein Mindestpreis. Ihre Zeiträume (*ab*, *bis* und eine Zahl, ein Text, ein Datum oder true/false) legen fest, welcher Wert an welchem Tag gilt. Der Name besteht aus einem Großbuchstaben, gefolgt von Buchstaben, Ziffern und `_`, etwa `VatRate` oder `WAY2OFD_URL`, und lässt sich später nicht ändern. REST: `GET|POST /api/v1/dynamic-constants`, `PUT|DELETE /api/v1/dynamic-constants/{id}`.

Konstanten funktionieren auch in den Adressen [externer APIs](external-apis.md#verbindungen): `{{Name}}` steht für den heute gültigen Wert, wenn keine Einstellung so heißt.

## Formeln

Eine Eigenschaft mit einer **Formel** wird vor jedem Speichern aus anderen Werten berechnet. Benutzer können sie nicht ändern, und sie ist nie Pflicht. Eine Anfrage darf den aktuellen Wert mitsenden, jeder andere wird mit `dynamic.read_only` abgelehnt. Der Bearbeiten-Dialog zeigt das Ergebnis schon beim Tippen (`POST /api/v1/dynamic/{set}/compute`, derselbe Code wie beim Speichern), und der Eigenschaften-Dialog prüft eine Formel, während du sie tippst.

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

**Formeln schreiben.** Überall, wo du eine Formel eingibst, arbeitest du mit demselben Editor, `FormulaField`: im Eigenschaften-Dialog, in Zuordnungen, in berechneten Feldern des Imports und in Bindungen externer APIs.

- **Vervollständigung.** Nach `{` zeigt er die Namen, die die Formel lesen darf, mit ihren Typen. Eine Referenz geht mit ihren Membern weiter (bis zu drei Schritte, `{Customer.Country.Code}`), eine Sammlung setzt `children("Items")` ein, und der Eigenschaften-Dialog bietet zusätzlich `owner.` und die Sets unter dem Schema an. Tippst du ein Wort, zeigt er die Funktionen mit Signatur und Beschreibung, innerhalb von `children("` die Sets. Mit ↑↓ wählst du aus, Enter oder Tab fügt ein, Esc schließt; Strg+Leertaste öffnet die Liste überall.
- **Prüfung.** Die Formel wird beim Tippen geprüft. Gibt es einen Namen oder eine Funktion nicht, schlägt der Editor den nächstliegenden vor (`{Volme} gibt es nicht. Meinten Sie {Volume}?`). Bei einer Funktion mit der falschen Zahl von Werten zeigt er ihre Signatur.
- **Feld-Explorer.** Die Baum-Schaltfläche am Ende der Eingabe öffnet den **Feld-Explorer**, der die Felder als durchsuchbaren Baum zeigt. In einer Zuordnung ist er auch das Panel neben den Regeln. Ein Klick setzt das Feld an der Cursorposition der Formel ein, die du zuletzt bearbeitet hast.
- **Berechtigungen.** Die Namen kommen vom Server und enthalten nur, was der Benutzer lesen darf (`GET /api/v1/data/{set}/formula-fields`). Eigenschaften, deren Leseberechtigung ihm fehlt, und Sets, die er nicht lesen darf, werden nicht angeboten.

![Der Formel-Editor: nach { die Felder der Quelle mit ihren Typen, eine Referenz öffnet sich zu ihren Membern](../assets/screenshots/dynamic-entities-formula-editor-light.webp){ .shot loading=lazy }

**Wie Formeln berechnet werden.**

- **Werte:** Zahlen, Texte, Daten, Ja/Nein, leer. Du kannst rechnen (`+ - * /`), vergleichen (`= != < <= > >=`), `and`, `or` und `not` verwenden und mit `&` Texte verbinden. Ist ein Wert in einer Rechnung oder in einem Vergleich wie „kleiner als“ leer, ist das Ergebnis leer; `=` und `!=` behandeln leer als Wert.
- **Funktionen:** `if`, `coalesce`, `min`, `max`, `sum`, `avg`, `count`, `abs`, `round`, `floor`, `ceiling`, `today`, `date`, `year`, `month`, `day`, `addDays`, `addMonths`, `days`, `months`, `len`, `upper`, `lower`, `const("Name")`, `on(date, expression)`, `children("Set").Property`.
- **Pfade:** `{Property}`, `{Reference.Property}` (bis zu vier Schritte), `{ValueList.Attribute}`, `{owner.Property}`. Eine Formel darf andere berechnete Eigenschaften lesen. Sie werden in der Reihenfolge berechnet, die sich daraus ergibt, und ein Zyklus wird beim Veröffentlichen abgelehnt.
- **Tag der Berechnung:** Konstanten und Attribute mit Zeiträumen verwenden den Wert für den Tag, an dem der Datensatz berechnet wird (beim Speichern oder bei einer Neuberechnung). In einer [Zeitreihe](#zeitreihen) ist das der Monat und bei `on(date, ...)` das angegebene Datum.
- **Fehler:** Lässt sich eine Formel nicht berechnen (Division durch null, ein Text, wo eine Zahl hingehört), wird das Speichern mit `dynamic.formula_error` an ihrer Eigenschaft abgelehnt. Nichts wird halb berechnet gespeichert.
- **Berechtigungen:** Eine Formel darf eine Eigenschaft mit Leseberechtigung nur lesen, wenn die berechnete Eigenschaft dieselbe Leseberechtigung hat oder sensibel ist. Ein Schema kann keine eingeschränkten Member eines anderen Schemas lesen. Sonst wird das Veröffentlichen abgelehnt.
- **Was mitberechnet wird:** Beim Speichern eines Datensatzes werden auch seine Besitzer berechnet, die ganze Kette hinauf, wenn sie sein Set mit `children(...)` zusammenfassen. Danach folgen die Datensätze unter jedem geänderten Besitzer, die `owner.` lesen.
- **Neuberechnung:** Ändert sich ein verwiesener Datensatz (`{Customer.Name}`), eine Werteliste oder eine Konstante, ändern sich gespeicherte Werte nicht von selbst. Bei einer Werteliste oder Konstante stellt der Server eine **Neuberechnung** der Schemas in die Warteschlange, die sie lesen. *Formeln neu berechnen* im Menü des Schemas (`POST /api/v1/dynamic-schemas/{key}/recompute`) startet eine von Hand. Die Neuberechnung läuft als Job (Tab *Jobs* des Schemas) über die Datensätze aller Mandanten. Sie speichert jeden geänderten Datensatz mit Audit-Eintrag und Realtime-Nachricht. Datensätze, die sie nicht berechnen konnte, werden gezählt und behalten ihre Werte.
- **Anheben:** Wird ein Datensatz auf eine Version mit neuen Formeln angehoben, werden sie berechnet; die Vorschau führt sie als *Berechnet* auf.

`Coworkee.Formulas` enthält die Sprache als Paket ohne Abhängigkeiten (`Formula.Parse(text).Evaluate(context, FormulaScope.On(today))`). Nutze es, wenn anderer Code deiner App dieselben Ausdrücke braucht.

## Zeitreihen

Eine **TimeSeries**-Eigenschaft enthält eine Zahl pro Monat zwischen zwei Daten. *Von* und *Bis* nennen je ein Datum des Datensatzes (`Start`) oder des Datensatzes, zu dem er gehört (`owner.Start`); der Zeitraum darf bis zu 600 Monate umfassen. Der Bearbeiten-Dialog zeigt ein Feld pro Monat und die Summe. Monate außerhalb des Zeitraums werden abgelehnt, und solange eines der Daten fehlt, gibt es keine Monate.

- Listen und Formeln verwenden das **Aggregat**, das du für die Eigenschaft wählst: die Summe, den Durchschnitt oder den Wert des letzten Monats (`{Revenue}` in einer Formel).
- Eine Zeitreihe kann selbst eine Formel haben. Sie wird für jeden Monat berechnet, mit diesem Monat als Tag der Berechnung. `{Hours} * const("Rate")` verwendet also den Satz jedes Monats, und `{Planned}` darin ist der Wert einer anderen Zeitreihe für denselben Monat.
- Der Wert liegt als JSON in einer Spalte (`{"2026-01": 1200, "2026-02": 950}`), deshalb lässt sich das Aggregat in Listen nicht sortieren oder filtern.

![Ein Kundenvertrag: geplanter Umsatz je Monat von Kunde seit bis Vertrag bis, mit seiner Summe](../assets/screenshots/dynamic-entities-time-series-light.webp){ .shot loading=lazy }

## Datensätze

Jedes veröffentlichte Schema bekommt:

- eine Liste unter `/data/{Set}` (`CoworkeeDataTable`) mit den Spalten, die du für die Liste gewählt hast, Suche über die durchsuchbaren Texte, Facetten, Sortierung, Export und Import
- einen Dialog zum Anlegen und Bearbeiten
- eine Seite pro Datensatz (`/data/{Set}/{id}`), mit den Gruppen als Tabs, Linie oder Dock-Panels und einem Tab für jedes Set, das zu ihm gehört oder auf ihn verweist; der offene Tab steht in der Adresse (`?tab=`)

Listen und Seiten aktualisieren sich, wenn jemand anderes einen Datensatz ändert.

![Die Liste der Demo-Kunden](../assets/screenshots/dynamic-entities-list-light.webp){ .shot loading=lazy }

![Der Bearbeiten-Dialog eines Kunden mit den Gruppen als Tabs](../assets/screenshots/dynamic-entities-dialog-light.webp){ .shot loading=lazy }

Die Datensatzseite kann weitere Tabs und Aktionen haben:

- einen Tab pro Files-Eigenschaft mit ihren Anhängen (hochladen, ansehen, löschen; Änderungen brauchen Bearbeiten)
- einen Tab *Verlauf* mit jeder Änderung, aus dem du einen früheren Stand wiederherstellen kannst (braucht die Schema-Einstellung *Verlauf* und `Audit.View`)
- *Herunterladen als…* mit den Dokumentvorlagen des Sets (braucht die Schema-Einstellung *Dokumente* und das Pdf-Modul)

![Der Tab Unterlagen eines Umzugs: ein Grundriss und eine Inventarliste angehängt](../assets/screenshots/dynamic-entities-files-light.webp){ .shot loading=lazy }

![Der Verlauf eines Umzugs: Status, Volumen und Notizen geändert, jeweils mit Autor und Zeit](../assets/screenshots/dynamic-entities-history-dark.webp){ .shot loading=lazy }

![Herunterladen als…: die Vorlagen Move sheet und Record sheet als PDF, Word oder HTML](../assets/screenshots/dynamic-entities-documents-light.webp){ .shot loading=lazy }

Die REST-Endpunkte sind `POST /api/v1/dynamic/{set}`, `GET|PUT|DELETE /api/v1/dynamic/{set}/{id}` (`PUT` mit `?concurrencyToken=`), `POST /api/v1/dynamic/{set}/compute` (die berechneten Werte für ungespeicherte Eingaben), `GET .../{id}/raise-preview`, `POST .../{id}/raise` und `GET .../{id}/related`. Listen liest du über OData (`/odata/{Set}`).

## Import aus Dokumenten

Mit der [Dokumentextraktion](extraction.md) und einem KI-Modell können Benutzer Datensätze aus PDFs und Bildern anlegen: aus einer Rechnung, einem Lieferschein, einer Umzugsliste. Der Import liest die Eigenschaften der aktuellen Version, die als **Beim Import aus Dokumenten lesen** markiert sind (Eigenschaften-Dialog, Abschnitt *Dokumente*; im Code `.FromDocuments(description, formatHint, aliases)`). Berechnete Eigenschaften, Verweise, Dateien und Zeitreihen liest er nicht.

**Was die KI erfährt.** Das Schema des Imports entsteht aus diesen Eigenschaften. Zu jeder enthält es den Titel (Englisch zuerst), den Typ, *Wo der Wert steht* (Beschreibung), *Format*, *Andere Namen in Dokumenten* (Aliasse) und *Beispiele*. Eine Auswahl wird zur Liste ihrer Werte, und Geld bekommt ein zusätzliches Feld für die Währung. Bei einer ValueList-Eigenschaft werden die Labels ihrer Liste als *bekannte Werte* mitgeschickt. Die KI darf trotzdem mit einem Text antworten, der nicht in der Liste steht; er erscheint dann in der Prüfung. Die Antwort ist eine Liste von Datensätzen, weil ein Dokument mehrere enthalten kann.

**Referenzbilder.** In den Dokument-Einstellungen einer Eigenschaft können Administratoren (`DynamicEntities.Schemas.Manage`) bis zu drei Bilder früherer Dokumente hochladen. Sie markieren die Stelle des Werts in Prozent des Bildes (x, y, Breite, Höhe; die Vorschau zeigt den Rahmen) und können einen Hinweis ergänzen. Die KI bekommt jedes Bild vor dem Dokument, rot umrahmt und als Beispiel beschriftet, dessen Werte sie nicht übernehmen darf. Bilder gelten pro Installation, wie Schemas, und werden mit jeder Import-Anfrage mitgeschickt. Nimm deshalb Bilder ohne personenbezogene Daten.

![Ein Referenzbild des Volumens: der Rahmen in Prozent des Bildes und ein Hinweis für die KI](../assets/screenshots/dynamic-entities-reference-pictures-dark.webp){ .shot loading=lazy }

**Der Ablauf eines Imports.** Die Liste eines Sets zeigt *Aus Dokumenten importieren* in der Werkzeugleiste, wenn das Schema solche Eigenschaften hat, die App ein KI-Modell hat, das der Benutzer verwenden darf, und er die Berechtigungen Create und Import des Sets hat. Im Dialog:

1. **Hochladen:** bis zu zehn Dokumente (PDF oder Bilder, je höchstens 20 MB, auf Viren geprüft). Für jedes startet ein Extraktionsjob. Sein Panel zeigt den Fortschritt live, und der Benutzer kann die Werte dort korrigieren (das [Extraktionspanel](extraction.md#das-panel)).
2. **Prüfen** macht aus den extrahierten Zeilen Datensätze, ohne sie zu speichern. Werte werden wie im Bearbeiten-Dialog gelesen; ein unpassender Wert wird als Problem der Zeile gezeigt. Texte für Wertelisten werden mit dem Label, dem Alias und dem Match-Schlüssel (einem so markierten Attribut) verglichen und zuletzt nach ähnlicher Schreibweise (mindestens 80 % Ähnlichkeit und ein eindeutig bester Treffer). Jeder Treffer muss eindeutig sein. Texte ohne Treffer stehen unter *Werte, die die Listen nicht haben*. Dort wählst du den Wert, den sie bei diesem Import meinen. Mit `Schemas.Manage` kannst du auch *Als Alias hinzufügen* wählen, damit die nächsten Importe ihn selbst finden, oder *Als neuen Wert hinzufügen*.
3. **Vorhandene Datensätze.** Unter *Vorhandene Datensätze finden über* wählst du die Schlüssel-Eigenschaften; vorgegeben sind die eindeutigen unter den gelesenen. Passen die Schlüssel einer Zeile zu einem Datensatz, den der Benutzer sehen kann, aktualisiert die Zeile ihn. Du wählst, wie:
    - *Unverändert lassen* überspringt die Zeile.
    - *Leere Werte füllen* füllt nur, was leer ist.
    - *Von Hand geänderte Werte behalten* überschreibt nur Werte, die seit der Anlage oder dem letzten Import kein Benutzer geändert hat. Das wird aus dem [Audit-Log](auditing.md) gelesen; ein Wert, der geändert wurde, bevor das Audit-Log ihn erfasste, gilt also als unverändert.
    - *Überschreiben* ersetzt alle Werte.
4. **Speichern** legt die Datensätze einzeln an oder aktualisiert sie, mit den Berechtigungen des Benutzers und denselben Prüfungen wie im Bearbeiten-Dialog. Die Dokumente werden an die gewählte Files-Eigenschaft jedes Datensatzes gehängt, den sie ergeben haben. Der Audit-Eintrag jeder Änderung trägt den Grund *Document import: Dateiname*. Die Zusammenfassung nennt angelegte, geänderte, übersprungene und fehlgeschlagene Zeilen. Dokumente mit einer fehlgeschlagenen Zeile bleiben für einen weiteren Versuch, die anderen werden entfernt.

![Import aus Dokumenten: ein Umzugsauftrag, von einem lokalen Modell gelesen, der Datensatz geprüft, das Dokument an Unterlagen gehängt](../assets/screenshots/dynamic-entities-document-import-light.webp){ .shot loading=lazy }

Dokumente, die auf einen Import warten, gehören dem Benutzer, der sie hochgeladen hat (höchstens 20 gleichzeitig, nach sieben Tagen entfernt). Ohne Extraktionsmodul oder KI-Modell ist die Schaltfläche ausgeblendet, und die API antwortet mit 403 `dynamic.import_unavailable`. All das funktioniert auch mit einem selbst gehosteten Modell (Ollama).

REST: `GET|POST /api/v1/dynamic/{set}/imports` (die Datei als Formularfeld `file`, optional `?ownerId=`), `DELETE .../imports/{id}`, `POST .../imports/check`, `POST .../imports/save`; Referenzbilder unter `GET|POST /api/v1/dynamic-schemas/{key}/reference-images` (`?propertyId=&x=&y=&width=&height=&hint=`), `PUT|DELETE /api/v1/dynamic-schemas/reference-images/{id}` und `GET .../{id}/content`.

## Zuordnungen

Eine **Zuordnung** legt fest, wie Datensätze eines Sets zu Datensätzen eines anderen werden. Für jedes Feld des Ziels hat sie eine Formel in der [Formelsprache](#formeln), berechnet aus dem Datensatz der Quelle. Quelle und Ziel können beliebige Sets sein, dynamisch oder kompiliert (`Customers` zu einem dynamischen `Leads`, `Moves` zu `Offers`).

Administratoren mit `DynamicEntities.Mappings.Manage` pflegen Zuordnungen unter *Administration → System → Zuordnungen* (nur Host). Eine Zuordnung hat einen Titel, *Von*, *Nach* und eine Zeile je Feld des Ziels. Das sind die Felder, die der Import füllen kann; bei einem dynamischen Ziel die Eigenschaften seiner aktuellen Version außer Formeln, Dateien, Zeitreihen und „gehört zu“. Eine leere Formel lässt das Feld leer. Ein Pflichtfeld ohne Formel wird markiert, ob der Typ es verlangt oder, bei einem dynamischen Ziel, sein Schema.

Die Regeln nutzen den [Formel-Editor](#formeln) mit dem Feld-Explorer daneben:

- **Vorschau.** Beim Tippen wird jede Regel an fünf Datensätzen der Quelle berechnet, und Regeln, die an allen scheitern, werden genannt. Unter jeder Regel siehst du ihren **Live-Wert** für einen Datensatz der Vorschau; ein Feld, das auf einen Datensatz verweist, zeigt dessen Titel. Den Datensatz wählst du unter *Live-Werte von* oder mit einem Klick auf eine Zeile der Vorschau.
- ***Nach Namen zuordnen*** füllt die leeren Felder aus Feldern der Quelle mit gleichem oder ähnlichem Namen (`CustomerName` aus `Customer_Name`), ohne KI. Ein Feld, das auf einen Datensatz verweist, lässt sich auch aus einer Referenz gleichen Namens füllen (`{Customer}`, ihre Id).
- ***Mit KI vorschlagen*** füllt ebenfalls die leeren Felder. Es erscheint nur, wenn ein KI-Modell eingerichtet ist. Die KI sieht Namen, Beschriftungen und Typen der Felder, aber keine Werte.

![Der Zuordnungs-Editor, dunkel: die Vervollständigung bietet die Mitglieder des Kunden an, rechts die Felder der Quelle](../assets/screenshots/dynamic-entities-mapping-editor-dark.webp){ .shot loading=lazy }

```text
Code      = 'L-' & {Number}
Size      = round({Volume} * 1.1, 2)
Customer  = {Customer.Name}
Contact   = coalesce({Customer.Mail}, 'unknown')
```

![Eine Zuordnung von Umzügen zu Umzugskunden: Nach Namen zuordnen hat vier Felder gefüllt, unter jeder Regel ihr Live-Wert, der Explorer mit den Mitgliedern des Kunden](../assets/screenshots/dynamic-entities-mapping-editor-light.webp){ .shot loading=lazy }

Formeln lesen die Quelle wie die Formeln einer Eigenschaft: `{Feld}`, Referenzen mit `{Ref.Feld}`, `owner.`, `children("Set")`, Wertelisten und Konstanten.

Eine Regel liest nur, was der Benutzer lesen darf. Verwendet sie eine Eigenschaft, deren Leseberechtigung ihm fehlt, eine Referenz auf ein Set, das er nicht ansehen darf, oder einen sensiblen oder verborgenen Member eines kompilierten Sets, werden Speichern und Ansehen abgelehnt, und die Meldung nennt, was nicht lesbar ist. Die Zeilen- und [Datenfilter](../features/data-filters.md) des Benutzers gelten auch für referenzierte, übergeordnete und untergeordnete Datensätze: Ein Datensatz, den er nicht sieht, ergibt keinen Wert. Eine Eigenschaft eines anderen Datensatzes, die eine Leseberechtigung hat, wird nie gelesen; die Regel meldet einen Fehler. `children()` liest höchstens 5000 Datensätze je Set und Datensatz.

### Aus einem kompilierten Set

Ein kompiliertes Set können Regeln genauso lesen, über das EF-Modell der App:

- einen einfachen Member (`{Number}`; ein Enum mit seinem Namen, `Sea`)
- eine Referenz über ihren Pfad (`{PortOfLoading.UnLoCode}`, höchstens drei Referenzen tief)
- eine Sammlung über `children("Containers")`, mit einem Member für `sum`, `min`, `max`, `avg` (`sum(children("Containers").Weight)`) oder ohne für `count`

Der Editor bietet die Referenzen und Sammlungen neben den einfachen Membern an.

Jede Zeile auf einem Pfad wird so gelesen, wie ihr eigenes Set sie dem Benutzer zeigen würde. Darf er dieses Set nicht ansehen, wird die Regel abgelehnt. Verbergen Zeilen- oder Datenfilter eine Zeile, ergibt eine Referenz keinen Wert, und eine Sammlung lässt die Zeile weg. Verfügbar sind nur Member, die der Benutzer lesen darf. Hat der Typ einer Sammlung kein eigenes Set (Container, die es nur in ihrer Sendung gibt), werden die einfachen Member angeboten, die nicht sensibel sind.

Ein Pfad, der bei einem Datensatz endet (`{PortOfLoading}`) oder eine Sammlung wie eine Referenz liest (`{Containers.Number}`), ist ein Fehler; die Meldung sagt, was du stattdessen schreiben sollst.

Ein Beispiel: Eine Speditions-App hat Sendungen (kompiliert, `CalculatedShipment` mit Häfen, Containern und Transportart). Sie werden in ein dynamisches Set `ShipmentRecords` übertragen, mit `Number` als Schlüssel, und danach an einen Carrier geschickt:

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

*Übertragen* schreibt die gewählten Sendungen (höchstens 1000 je Übertragung) in `ShipmentRecords`. Wegen des Schlüssels `Number` aktualisiert eine zweite Übertragung sie. Eine [Bindung](external-apis.md#bindungen) auf `ShipmentRecords` (`body.route = {From} & '-' & {To}`) schickt sie dann an die API. Dieselben Regeln funktionieren auch in einer Bindung auf dem kompilierten Set selbst, ohne das dynamische Set dazwischen; siehe das Beispiel dort. Alles, was die Regeln lesen, wird vor ihrer Berechnung mit den Datensätzen geladen, mit einer Abfrage je Sammlung.

**Eine Zuordnung verwenden.** Die Liste eines Sets und die Seite eines Datensatzes haben ein Menü *Zuordnungen* mit Einträgen für jede Zuordnung aus diesem Set:

- **Ansehen als: *Ziel*** zeigt die Datensätze so, wie sie im Ziel aussähen, nur lesend. Nichts wird gespeichert, und kein Datensatz entsteht. In der Liste gilt das für die ausgewählten Zeilen oder, ohne Auswahl, für alle Datensätze, die der Benutzer sieht, höchstens 200; auf der Datensatzseite für diesen Datensatz. Der Benutzer braucht die Leseberechtigung für die Quelle.
- **Übertragen nach: *Ziel*** legt für jeden Datensatz einen neuen Datensatz im Ziel an.
    - In der Liste gilt das für die ausgewählten Zeilen, höchstens 1000. Ohne Auswahl ist der Eintrag deaktiviert, und die Bestätigung nennt die Anzahl. Auf der Datensatzseite gilt es für diesen Datensatz.
    - Du kannst einen **Schlüssel bei wiederholter Übertragung** festlegen, ein Zielfeld, das die Zuordnung füllt, z. B. `Code`. Hat das Ziel schon einen Datensatz mit demselben Wert, wird dieser aktualisiert; überträgst du dieselben Datensätze erneut, entstehen also keine Dubletten. Ohne Schlüssel legt jede Übertragung neue Datensätze an.
    - Der Eintrag erscheint nur Benutzern, die in das Ziel importieren dürfen. Sie brauchen die Leseberechtigung für die Quelle und Create und Import für das Ziel.
    - Zuerst werden die Regeln berechnet. Scheitert eine an irgendeinem Datensatz, startet nichts. Danach laufen die neuen Datensätze als Hintergrundjob durch den [Import](../web/import-export.md) des Ziels, mit den Berechtigungen des Benutzers. Den Fortschritt zeigt *Import und Export*, und er geht an das Realtime-Topic des Benutzers. Fehlerhafte Zeilen gibt es als CSV, und *Import rückgängig machen* nimmt die Übertragung zurück.

![Ansehen als: vier ausgewählte Umzüge als Angebote berechnet, nichts gespeichert](../assets/screenshots/dynamic-entities-view-as-dark.webp){ .shot loading=lazy }

Zuordnungen gehören der Installation, wie Schemas; die Datensätze, die sie lesen und schreiben, gehören dem Mandanten des Benutzers. Sets und Zielfelder erscheinen mit den Titeln ihres Schemas in der Sprache des Benutzers. Änderungen erreichen offene Listen und Editoren live.

**Aus Code.** Jede Operation ist ein Dispatcher-Request (`ListDynamicMappingsQuery`, `GetDynamicMappingQuery`, `SaveDynamicMappingCommand`, `DeleteDynamicMappingCommand`, `GetDynamicMappingFieldsQuery`, `PreviewDynamicMappingQuery`, `SuggestDynamicMappingRulesQuery`, `ViewDynamicMappingQuery`, `TransferDynamicMappingCommand`). [Assistent und MCP](ai.md) können Zuordnungen deshalb mit denselben Prüfungen auflisten, ansehen und übertragen; zum Verwalten braucht es `DynamicEntities.Mappings.Manage`. Hinter diesen Requests steht `DynamicMappings` (scoped) mit `ListAsync`, `SaveAsync`, `PreviewAsync`, `ViewAsync(id, ids)`, `TransferAsync(id, ids)` und `SuggestAsync`.

Die Regeln selbst berechnet `MappingEvaluator` in `Coworkee.OData` (mit dem Datentransfer registriert), der auch ohne dynamische Entitäten funktioniert. `MappingEvaluator.Evaluate(values, rules, today)` berechnet `MappingRule(Target, Formula)` für ein Dictionary, auch mit verschachtelten Objekten und JSON. `EvaluateAsync(set, records, rules)` tut dasselbe für Datensätze eines registrierten Sets, mit den Leseberechtigungen des Benutzers.

REST: `GET /api/v1/dynamic-mappings` (`?source=`), `GET .../fields?source=&target=`, `POST .../preview`, `POST .../suggest`, `GET|PUT|DELETE .../{id}` (`PUT ?concurrencyToken=`), `POST /api/v1/dynamic-mappings`, `POST .../{id}/view` (Body `{ "ids": [...] }`, oder leer für die ersten 200 sichtbaren Datensätze) und `POST .../{id}/transfer` (Body `{ "ids": [...] }`, Pflicht, damit eine Übertragung nie versehentlich das ganze Set nimmt). Beim Speichern kann der Body `keyTarget` enthalten; die Liste liefert `canTransfer` für jede Zuordnung.

## Berechtigungen und Mandanten

Jedes Schema definiert die Berechtigungen `Dynamic.<Key>.View`, `.Create`, `.Edit`, `.Delete`, `.Import` und `.Export` (`DynamicEntitiesPermissions.View("Move")`). Im Rollen-Editor stehen sie unter *Dynamic entities* mit dem Titel des Schemas. Administratoren haben sie über die Systemrolle *Admin*. Eine Eigenschaft kann eine eigene Leseberechtigung haben, ohne die der Wert in Listen, Dialogen und OData verborgen ist, und eine eigene Schreibberechtigung. Mit dem Berechtigungsmodus *Owner* nutzt ein Schema die Berechtigungen des Schemas, zu dem es gehört.

Datensätze sind nach Mandanten getrennt (`TenantId`, der Abfragefilter des Mandanten), und ein Schema kann auf ausgewählte Mandanten beschränkt werden. [Datenfilter](../features/data-filters.md) gelten für dynamische Sets wie für kompilierte.

## Was heute mit dynamischen Sets geht

| Funktion | Dynamische Sets |
|---|---|
| OData (`$filter`, `$orderby`, `$select`, `$expand` von Schema-Verweisen, `$count`) | ja |
| Facetten (Werte, Bereich) und Listensuche (`$search` über durchsuchbare Texte) | ja. Bei einem Verweis oder „gehört zu“ sind die Facettenwerte die Anzeigetexte des Ziels, bei einer Werteliste die Titel der Werte. Die Einstellung *Facette* einer Eigenschaft gehört zum Datensatztyp, eine Änderung veröffentlicht also einen neuen Typ |
| Export und Import von Datensätzen (Datentransfer) | ja, mit den Import- und Export-Berechtigungen des Sets |
| Realtime (Listen und Datensatzseiten aktualisieren sich) | ja |
| Audit-Log und [Verlauf](auditing.md) (Änderungen erfasst, sensible Werte maskiert, Wiederherstellen eines früheren Stands) | ja, mit der Einstellung *Verlauf* des Schemas. Die Datensatzseite hat dann einen Tab *Verlauf* für Benutzer mit `Audit.View`. Wiederherstellen zählt als Bearbeitung, es gelten also die Bearbeiten-Berechtigung des Sets sowie Version und Regeln des Datensatzes |
| [Berichte](reporting.md) | ja: der Berichtsdesigner bietet veröffentlichte Sets als Quellen an |
| [Webhooks](webhooks.md), [Alarme](alerts.md) | ja, mit `AddAllEntities()`: Ereignisse `<set>.created/updated/deleted` (die Einstellung *Webhooks* des Schemas schaltet sie ab) und Regeln für das Set |
| Export und Löschung personenbezogener Daten | umfasst die Versionen, die ein Benutzer veröffentlicht hat, die Jobs, die er gestartet hat, und die Dokumente, die auf seinen Import warten (die Löschung entfernt diese Dokumente); Werte in Datensätzen sind Daten des Mandanten |
| [Globale Suche](search.md) | ja, mit der Einstellung *Suche* des Schemas. Titel eines Treffers ist der Anzeigetext oder der erste durchsuchbare Text; ein Klick öffnet die Liste |
| Files-Eigenschaft | ja: ein [Anhang](attachments.md)-Slot pro Files-Eigenschaft und ein Tab auf der Datensatzseite. Wer den Datensatz sieht, sieht die Dateien; zum Ändern braucht es Bearbeiten |
| Dokumente aus Vorlagen | ja, mit der Einstellung *Dokumente* des Schemas: Datensatzseite und Liste bieten *Herunterladen als…*, wenn das Pdf-Modul an ist |
| [Import aus Dokumenten](#import-aus-dokumenten) | ja, mit Extraktionsmodul und KI-Modell: Datensätze aus PDFs und Bildern, vor dem Speichern geprüft |
| [Zuordnungen](#zuordnungen) | ja: ansehen als und übertragen nach einem anderen Set (dynamisch oder kompiliert) mit einer Formel je Feld |
| Kommentare, Tags | nein |

## Entwickler-API

`IDynamicEntities` (scoped) liest und schreibt Datensätze aus dem Code der App, als der aktuelle Benutzer:

```csharp
var moves = dynamicEntities.Set("Moves");                       // das Entity-Set oder der Schlüssel des Schemas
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

- **Berechtigungen der Aufrufe:** Die API handelt immer im Namen von jemandem. In einem Request ist das der angemeldete Benutzer, in einem Hintergrundjob Benutzer und Mandant des Jobs und in einem Seed-Contributor das System mit allen Berechtigungen im Mandanten des Seeds. Lesen braucht View und liefert, was dieser Benutzer sehen kann (Mandant, Datenfilter, „gehört zu“). Schreiben geht über die Datensatz-Commands, es gelten also die Regeln der Version des Datensatzes, die Berechtigungen des Sets, Audit-Log, Realtime und Webhooks. Ein abgelehntes Schreiben wirft `DynamicRecordException` mit den Fehlern (`Errors[0].Code`, etwa `dynamic.required`, `auth.forbidden`, `dynamic.set_not_found`).
- **`Where(string)`** verwendet System.Linq.Dynamic.Core auf den Membern des Datensatztyps. Bei einem Verweis ist das sein Schlüssel (`CustomerId`), bei der Währung von Geld `PriceCurrency`.
- **Typisierte Sichten** (`Set<T>`) ordnen die Eigenschaften von `T` oder die Parameter seines Konstruktors nach Namen zu. Fehlen dem Schema Member oder passen ihre Typen nicht, wirft die erste Nutzung `InvalidOperationException` und nennt sie alle.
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

Rufe das in einem Modul der App auf (in seinem `ConfigureServices`), damit auch der Migrations-Host es sieht. Ein Schema kann nur auf Schemas verweisen, die vor ihm deklariert oder schon veröffentlicht sind.

Der Seed-Contributor `CodeSchemaSync` (Order -100, einmal pro Lauf) veröffentlicht die Schemas, wenn die Migrationen laufen. Ein fehlendes Schema wird Version 1 (`Source = Code`), eine geänderte Deklaration die nächste Version; ändern sich nur Titel oder Reihenfolge, wird die aktuelle Version angepasst. Entfernst du eine deklarierte Eigenschaft oder änderst ihren Typ, stoppt der Seed mit einer Meldung, die Schema und Eigenschaft nennt, und nichts wird geschrieben. Seed-Contributors mit höherer Order laufen danach und können schon Datensätze der neuen Sets schreiben, wie es `DemoRecords` in der Demo tut.

Wertelisten aus dem Code werden vor den Schemas abgeglichen. Eine fehlende Liste wird angelegt. Ihre Titel, Attribute und deklarierten Werte werden bei jedem Lauf neu gesetzt; Werte, die in der Verwaltung hinzugefügt wurden, bleiben. Die Id eines deklarierten Werts ist in jeder Installation dieselbe, `DynamicValueListBuilder.ValueId("MoveTypes", "Office")`, Code und Seeds können sie also verwenden (`CreateAsync(new { Number = "M-2", Type = DynamicValueListBuilder.ValueId("MoveTypes", "Office") })`).

Die Verwaltung kennzeichnet Schemas, die aus dem Code kommen. Administratoren können ihnen dort Eigenschaften und Gruppen hinzufügen, die Eigenschaften aus dem Code aber weder entfernen noch ändern (`dynamic.declared_in_code`). In der Oberfläche hinzugefügte Eigenschaften bleiben, wenn sich der Code ändert.

### Namen, die andere Funktionen als Sets lesen

Manche Funktionen lesen Namen von Entity-Sets als ihre eigenen, zum Beispiel die berechneten Quellen der [Berichte](reporting.md). Sie reservieren diese Namen mit einer `IEntitySetNameReservation` (in `Coworkee.OData`). Ein Schema, dessen Entity-Set oder Schlüssel reserviert ist, wird abgelehnt; so verschwindet ein dynamisches Set nie hinter dem Namen einer anderen Funktion. Registriere eine eigene Reservierung, wenn eine Funktion deiner App Namen wie Entity-Sets liest:

```csharp
internal sealed class MyNames : IEntitySetNameReservation
{
    public bool IsTaken(string name) => string.Equals(name, "Dashboards", StringComparison.OrdinalIgnoreCase);
}

services.AddSingleton<IEntitySetNameReservation, MyNames>();
```

## Export und Import von Schemas

*Exportieren* (Liste oder Menü des Editors) schreibt die gewählten Schemas mit allen Versionen als JSON (`GET /api/v1/dynamic-schemas/export?keys=...`). *Importieren* liest eine solche Datei (`POST /api/v1/dynamic-schemas/import`, die Datei als Body) und meldet für jedes Schema, ob es angelegt wurde, neue Versionen bekam, als Entwurf importiert wurde, unverändert blieb oder mit welchem Grund es fehlschlug. So bringst du Schemas von einer Test- in eine Produktionsinstallation. Für die Datensätze nimmst du den Datentransfer des jeweiligen Sets.

## Der Demo-Inhalt

Mit `--samples` (Standard) und der Option deklariert das Template eine Werteliste und zwei Schemas in `src/MyApp.Infrastructure/DemoSchemas.cs`:

- **MoveTypes** (Werteliste): *Private* und *Office*, jeweils mit einem `Rate` pro m³ pro Zeitraum (*Private* 85 bis Ende 2026, 90 ab 2027).
- **DemoCustomer** (`DemoCustomers`, Titel *Demo-Kunde*): `Name` (Pflicht, eindeutig), `Email`, `Phone`, `Since`, `Until`, `Revenue` (Zeitreihe von `Since` bis `Until`), `Status` (Active, Paused, Werte-Facette); Gruppen *Kontakt* und *Vertrag* als Tabs; Anzeige `{{Name}}`.
- **DemoMove** (`DemoMoves`, Titel *Demo-Umzug*): `Number` (Pflicht, eindeutig), `Customer` (gehört zu), `Date`, `Type` (Werteliste *MoveTypes*, Werte-Facette), `Volume` (Minimum 0, Bereichs-Facette), `Estimate` (Formel `round({Volume} * {Type.Rate}, 2)`), `Price` (Geld), `Status` (Open, Planned, Done, Werte-Facette), `Notes`, `Papers` (Dateien); `Number`, `Date`, `Type`, `Volume` und `Price` liest der Import aus Dokumenten; Anzeige `{{Number}} - {{Customer.Name}}`; Berechtigungsmodus Owner.

`src/MyApp.Migrations/DemoRecords.cs` legt in einer neuen Entwicklungsdatenbank drei Kunden mit acht Umzügen an. Die gemeinsamen Demo-Rollen bekommen `Dynamic.DemoCustomer.View` und über den Owner-Modus Zugriff auf die Umzüge.

Die Namen beginnen mit *Demo*, weil Schlüssel und Entity-Set eines Schemas keine Entity der App wiederholen dürfen. Die Schemaregeln lehnen einen Namen ab, den eine kompilierte Entity oder ihr Set schon hat: „The name 'Customer' is taken already.“ Die Startvorlagen *Shop*, *ERP* und *Workshop* haben ein eigenes `Customer`, und das kann jede App haben, die die Option später einschaltet (`coworkee add dynamicEntities`).

`tests/MyApp.Api.Tests/DemoSchemaTests.cs` prüft, dass die Schemas veröffentlicht sind, dass ein Umzug zu seinem Kunden gehört, dass seine Schätzung aus dem Satz seiner Art berechnet wird und dass die View-Berechtigung das Lesen von beiden erlaubt, nicht aber das Schreiben. Lösche die drei Dateien, um ohne sie zu starten; veröffentlichte Schemas bleiben in der Datenbank, bis sie archiviert werden.

## Betrieb

- **Mehrere Replikate:** Jedes Veröffentlichen erhöht eine Generationsnummer in `cw.DynamicEntityStates`. Jedes Replikat vergleicht sie einmal pro Request an eine dynamische Route und baut seine Sets bei Bedarf neu auf, bevor es antwortet; kein Request sieht also veraltete Spalten. Offene Browser werden über Realtime informiert.
- **Das Schema `dyn`** enthält eine Tabelle pro Schema (`dyn.Moves`), die beim Veröffentlichen angelegt und geändert wird, nicht durch Migrationen. Datenbank-Backups enthalten es: [Backups](backups.md) und `coworkee db backup` kopieren die ganze Datenbank. Stelle die Kerntabellen und `dyn` immer zusammen wieder her.
- **Provider:** PostgreSQL und SQL Server. Unter SQLite, das keine Schemas kennt, heißen die Tabellen `dyn_<Set>`. SQLite besteht die Tests, ist aber für die Entwicklung gedacht.
- **Keine wiederholende Ausführungsstrategie:** Veröffentlichen, Anheben und Speichern zusammengehöriger Datensätze öffnen eine eigene Transaktion. Mit `EnableRetryOnFailure` an der Verbindung wirft EF dort eine Exception. `UseCoworkeeDatabase` und das Template schalten keine Wiederholungen ein.
- **Typen bleiben im Speicher:** Für jede veröffentlichte Form eines Schemas wird im Speicher ein Typ erzeugt. Alte Typen bleiben geladen, bis der Prozess neu startet (wenige Kilobyte pro Veröffentlichung).

## Grenzen

- „Gehört zu“ funktioniert nur mit Schemas; ein dynamischer Datensatz kann noch nicht zu einem kompilierten Datensatz (einer Sendung) gehören.
- Der Anzeigetext eines Datensatzes wird beim Speichern abgelegt. Benennst du einen Kunden um, zeigen seine Umzüge den neuen Namen erst, wenn sie erneut gespeichert wurden.
- Schemas, Wertelisten und Konstanten gelten pro Installation, nicht pro Mandant.
- Berechnete Werte werden gespeichert. Ein mit dem heutigen Satz berechneter Wert bleibt, bis der Datensatz gespeichert oder neu berechnet wird, und er ändert sich nicht, wenn sich ein verwiesener Datensatz ändert (`{Customer.Name}`).
- Das Aggregat einer Zeitreihe lässt sich in Listen nicht sortieren oder filtern.
- Noch nicht: Mappings und Sendungen an externe APIs (spätere Teile), Kommentare und Tags an Datensätzen.
- Der Import aus Dokumenten speichert innerhalb der Anfrage. Einige hundert Zeilen pro Prüfen und Speichern sind kein Problem; nimm für größere Mengen den Datentransfer des Sets.
- Das Anheben einer Version schreibt einen Audit-Eintrag am Datensatz, bei dem es begann, nicht einen für jeden geänderten Datensatz.
