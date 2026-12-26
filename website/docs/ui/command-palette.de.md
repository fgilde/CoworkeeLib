# Befehlspalette

**Strg+K** (**Cmd+K** auf dem Mac) oder die Suchschaltfläche in der App-Leiste öffnet die Befehlspalette: ein Feld für Seiten, Datensätze, Aktionen und den Assistenten. Du brauchst keine Maus: tippen, mit den Pfeiltasten wählen, mit **Enter** öffnen, mit **Esc** schließen. Auf dem Smartphone öffnet sie sich als Sheet am oberen Rand.

Drückst du direkt nach dem Tippen **Enter**, öffnet sich der gewählte Eintrag nur, wenn er genau dem Getippten entspricht (ohne Groß-/Kleinschreibung), etwa eine vollständige Sendungsnummer oder der Name eines Befehls. Sonst öffnen sich alle Ergebnisse (`/search?q=`), auch solange die Suche noch läuft oder wenn nichts gefunden wurde. Hast du einen Eintrag mit den Pfeiltasten oder der Maus gewählt, öffnet **Enter** ihn. **Strg+Enter** (**Cmd+Enter**) öffnet immer alle Ergebnisse; die Fußzeile zeigt das Kürzel.

Was sie findet:

- **Seiten**: die Navigationseinträge, die der Benutzer sieht, so wie das Menü sie zeigt. Es gelten die Anordnung des Administrators, *Sichtbar für*, eigene Links und Ziele und dieselben Regeln für Berechtigung, Feature und Mandant. Jeder Eintrag öffnet sich wie im Menü, zum Beispiel in einem neuen Tab, oder auf der Rahmenseite, wenn er eine andere Website im Layout zeigt ([Wie ein Eintrag öffnet](client.md#wie-ein-eintrag-offnet)).
- **Datensätze** aus der [globalen Suche](../web/global-search.md) des Servers, sobald zwei Buchstaben getippt sind: Benutzer, Dateien, Berichte und die Sets, die deine Module mit `AddGlobalSearch` registrieren. Sie erscheinen Gruppe für Gruppe, sobald die Provider sie finden, und der gewählte Eintrag bleibt gewählt. *Alle Ergebnisse* öffnet `/search?q=` mit einem Filter pro Typ. Liegt die Kopie einer [Client-Entity](client-entities.md) im Browser, erscheinen ihre Datensätze sofort, bevor der Server antwortet, siehe [zuerst die lokalen Kopien](../web/global-search.md#zuerst-die-lokalen-kopien).
- **Aktionen**: dunkler oder heller Modus, ein anderes Theme, eine andere Sprache, eine andere aktive Rolle und deine eigenen Befehle wie *Neues Produkt*.
- **Chat**: *Chatten mit…* wählt eine Person und öffnet einen [Mini-Chat](../modules/chat.md#mini-chats); `@name` listet passende Personen auf, mit denen du sofort chatten kannst (mit dem Chat-Modul und seiner Berechtigung).
- **Den Assistenten fragen: …** als letzter Eintrag, wenn der [Assistent](../modules/ai.md) eingerichtet ist und der Benutzer chatten darf. Er öffnet das Assistentenfenster mit dem Text im Eingabefeld.

Die Suche ist unscharf: `nwprd` findet *New product*, und die passenden Buchstaben sind hervorgehoben. Solange nichts getippt ist, zeigt die Palette die zuletzt geöffneten Links (*Zuletzt*, im Browser gespeichert).

## Eigene Einträge

```csharp
// eine Aktion: ein Link oder beliebiger Code
builder.Services.AddCommandPaletteCommand(new CommandPaletteCommand("New product", Icons.Material.Outlined.Add,
    CatalogPermissions.Products.Create, Href: "/catalog/products?new=1"));
```

`Permission` blendet den Befehl für Benutzer ohne diese Berechtigung aus, `Keywords` ergänzt Suchwörter, und `Run` (bekommt den `IServiceProvider`) führt Code aus, statt `Href` zu öffnen. Hat eine Seite eine `CoworkeeDataTable` mit `OnCreate`, öffnet `?new=1` einmal deren Anlegen-Dialog (mit `CreatePermission` nur für Benutzer, die sie haben). Ein Befehl *Neues ...* braucht also nicht mehr als diesen Link. Datensätze registrierst du auf dem Server neben ihrem OData-Set, siehe [Globale Suche](../web/global-search.md).

Für alles andere, was es nur im Browser gibt, schreibst du einen Provider (Daten des Servers gehören in einen Provider der globalen Suche). Er bekommt den bisher getippten Text und liefert Einträge. Die Palette filtert und sortiert sie, es sei denn, du hast selbst gesucht und setzt `Matched = true`.

```csharp
public sealed class HelpArticles(IHelpApi help) : ICommandPaletteProvider
{
    public async Task<IEnumerable<CommandPaletteItem>> GetItemsAsync(string query, CancellationToken cancellationToken) =>
        query.Length < 3 ? [] : (await help.SearchAsync(query, cancellationToken))
            .Select(a => new CommandPaletteItem("Help", a.Title) { Icon = Icons.Material.Outlined.HelpOutline, Href = a.Url, Matched = true });
}

builder.Services.AddCommandPaletteProvider<HelpArticles>();
```

`Order` sortiert die Gruppen nach ihrem kleinsten Wert (Seiten 0, Datensätze 10, Aktionen 20, der Assistent zuletzt), `Keywords` ergänzt Wörter für die Suche, `Subtitle` ist eine zweite Zeile, und `Run` ersetzt den Link durch eigenen Code. Einträge mit Link erscheinen, nachdem sie benutzt wurden, unter *Zuletzt*.
