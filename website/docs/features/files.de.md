---
title: "Dateiablage, Dateimanager und Suche für .NET"
description: "Blob-Speicher auf Festplatte, S3 oder Azure, ein Blazor-Dateimanager mit Vorschau und Ordnerberechtigungen, öffentliche Dateilinks und Suche mit Elasticsearch."
---

# Dateien und Suche

Mit `IBlobStorage` legst du Bytes unter einem Schlüssel ab, öffnest und löschst sie. Ob sie in einem lokalen Ordner, einem S3-Bucket (MinIO geht auch) oder in Azure Blob Storage landen, entscheidet eine einzige Einstellung, `Coworkee:Storage:Provider`:

```csharp
await storage.PutAsync($"documents/{document.Id}", stream, contentType, ct);
await using var content = await storage.OpenReadAsync($"documents/{document.Id}", ct);
```

Für Downloads aus einer Mail erzeugt `BlobLinks` einen signierten Link, der abläuft.

## Die Seite Dateien

Das Files-Modul ergänzt eine Dateiablage für den Mandanten: Ordnerbaum, Kacheln oder Details, Hochladen und Verschieben per Drag and Drop. Ein Doppelklick öffnet die Vorschau in einem Sheet. Rollen kannst du pro Ordner berechtigen, das gilt dann für alles darunter. Uploads werden direkt in den Speicher gestreamt, standardmäßig bis 2 GB pro Datei. Eine hochgeladene HTML- oder SVG-Datei kannst du ansehen, ihre Skripte laufen aber nicht.

Die Seite ist live: Wenn jemand anderes eine Datei oder einen Ordner hochlädt, umbenennt, verschiebt oder löscht, siehst du das nach einem Moment, und der Ordner, in dem du bist, bleibt offen. Wird ein Upload abgelehnt, nennt die Seite den Grund, etwa den Virenscanner.

In Formularen wählst du Dateien mit `CoworkeeFilePicker`:

```razor
<CoworkeeFilePicker @bind-Value="_logoId" Accept="image/*" Label="Logo" />
```

Die Bibliothek nutzt ihn selbst. Der Theme-Editor holt sein Logo aus den Dateien, die Anmeldeseite ihr Hintergrundbild oder -video.

![Die Seite Themes mit der Karte Anmeldeseite: Layouts Card, Split und Slide und das Feld für die Bild- oder Videoadresse](../assets/screenshots/themes-light.webp){ .shot loading=lazy }

Hintergrundbild und -video müssen ohne Sitzung laden, deshalb kommen sie aus einer öffentlichen Datei. Jede einzelne Datei kannst du öffentlich machen (*Öffentlich machen*, dann *Öffentlichen Link kopieren*); sie ist danach unter `/api/v1/files/public/{id}/{name}` für jeden abrufbar. Browser cachen sie höchstens fünf Minuten. Machst du sie wieder privat, wirkt das also kurz danach. `PublicFileChooser.ChooseAsync(...)` lässt den Benutzer eine Datei wählen, fragt nach und veröffentlicht sie, alles in einem Aufruf.

Eine private Datei kannst du auch für kurze Zeit freigeben: *Temporären Link kopieren* (`POST /api/v1/files/{id}/token`) liefert einen Link, der sie fünf Minuten lang ohne Anmeldung öffnet ([temporäre Links](../modules/files.md#temporare-links)).

Administratoren sehen die Dateien eines Benutzers auf dessen Seite im Reiter *Dateien*, Registrierungsunterlagen und andere Uploads getrennt ([Benutzer](identity.md#benutzerverwaltung)).

## Dateien an einem Datensatz

Mit [Anhängen an Datensätzen](../modules/attachments.md) hängst du Dateien in benannten Slots an eine Zeile deiner eigenen Entity (`services.AddRecordAttachments<LeaveRequest>("LeaveRequests", a => a.Slot("certificate", ...))`). Wer die Zeile in ihrem OData-Set sieht, darf auch ihre Dateien lesen. Die Komponente `RecordAttachment` lädt sie hoch, zeigt und löscht sie.

## Suche

`Coworkee.Search` beschreibt einen Index, das Elasticsearch-Paket setzt ihn um, und deine App entscheidet, was hineinkommt:

```csharp
var schema = new SearchSchema("myapp-products",
[
    new SearchField("name", SearchFieldType.Text),
    new SearchField("brand", SearchFieldType.Keyword),
]);
await index.EnsureAsync(schema, ct);
```

Volltext, Filter, Facetten und Cursor-Paging werden unterstützt. `CreateIndexAsync` und `SwapAsync` bauen einen Index im Hintergrund neu auf und schalten den Alias ohne Ausfallzeit um.

Die [globale Suche](../web/global-search.md) braucht keinen Index. Sie ist eine einzige Suche über Benutzer, Rollen, Gruppen, Dateien, Berichte, Chats und die Sets, die du mit `AddGlobalSearch<T>` registrierst, mit denselben Berechtigungen und Zeilenregeln wie die Listen. Die Befehlspalette und `/search` nutzen sie; einen Elasticsearch-Alias nimmst du mit `AddGlobalSearchIndex` dazu.

**Stand:** Öffentliche Dateien kamen mit [0.0.1.24](../reference/changelog.md) und brauchen in Apps mit dem Files-Modul eine Migration. Ordner lassen sich nicht öffentlich machen; du veröffentlichst jede Datei einzeln.

Referenz: [Dateiablage](../modules/storage.md), [Dateien](../modules/files.md), [öffentliche Dateien](../modules/files.md#offentliche-dateien), [Anhänge an Datensätzen](../modules/attachments.md), [Suche](../modules/search.md), [Globale Suche](../web/global-search.md).
