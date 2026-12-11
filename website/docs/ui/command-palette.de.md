# Befehlspalette

**Strg+K** (**Cmd+K** auf dem Mac) oder der Suchknopf in der App-Leiste öffnet die Befehlspalette: ein Feld für Seiten, Datensätze, Aktionen und den Assistenten. Du brauchst keine Maus: tippen, mit den Pfeiltasten wählen, mit **Enter** öffnen, mit **Esc** schließen. Auf dem Handy öffnet sie sich als Blatt am oberen Rand.

**Enter** direkt nach dem Tippen öffnet den gewählten Eintrag nur, wenn er genau dem Getippten entspricht (ohne Groß-/Kleinschreibung: eine vollständige Sendungsnummer, der Name eines Befehls); sonst, auch solange die Suche noch läuft oder nichts gefunden wurde, öffnet es alle Ergebnisse (`/search?q=`). Hast du einen Eintrag mit den Pfeiltasten oder der Maus gewählt, öffnet **Enter** ihn. **Strg+Enter** (**Cmd+Enter**) öffnet immer alle Ergebnisse; die Fußzeile zeigt das Kürzel.

Was sie findet:

- **Seiten**: die Einträge der Navigation, die der Benutzer sieht, wie das Menü sie zeigt (Anordnung des Administrators, *Sichtbar für*, eigene Links und Ziele, dieselben Regeln für Berechtigung, Feature und Mandant), jeder öffnet wie im Menü: in neuem Tab, oder eine andere Website im Layout auf der Rahmenseite ([Wie ein Eintrag öffnet](client.md#wie-ein-eintrag-offnet)).
- **Datensätze** aus der [globalen Suche](../web/global-search.md) des Servers, sobald zwei Buchstaben dastehen: Benutzer, Dateien, Berichte und die Sets, die deine Module mit `AddGlobalSearch` registrieren. Sie erscheinen Gruppe für Gruppe, sobald die Provider sie finden, der gewählte Eintrag bleibt gewählt, und *Alle Ergebnisse* öffnet `/search?q=` mit einem Filter pro Typ. Datensätze einer [Client-Entity](client-entities.md), deren Kopie im Browser liegt, erscheinen sofort, bevor der Server antwortet, siehe [zuerst die lokalen Kopien](../web/global-search.md#zuerst-die-lokalen-kopien).
- **Aktionen**: dunkler oder heller Modus, ein anderes Theme, eine andere Sprache, eine andere aktive Rolle und deine eigenen Befehle wie *Neues Produkt*.
- **Chat**: *Chatten mit…* wählt eine Person und öffnet einen [Mini-Chat](../modules/chat.md#mini-chats); `@name` listet passende Personen, mit denen du sofort chatten kannst (mit dem Chat-Modul und seiner Berechtigung).
- **Den Assistenten fragen: …** als letzter Eintrag, wenn der [Assistent](../modules/ai.md) eingerichtet ist und der Benutzer chatten darf. Er öffnet das Assistentenfenster mit dem Text im Eingabefeld.

Die Suche ist unscharf: `nwprd` findet *New product*, und die passenden Buchstaben sind hervorgehoben. Solange nichts getippt ist, zeigt die Palette die zuletzt geöffneten Links (*Zuletzt*, im Browser gespeichert).

## Eigene Einträge

```csharp
// eine Aktion: ein Link oder beliebiger Code
builder.Services.AddCommandPaletteCommand(new CommandPaletteCommand("New product", Icons.Material.Outlined.Add,
    CatalogPermissions.Products.Create, Href: "/catalog/products?new=1"));
```

`Permission` blendet den Befehl ohne sie aus, `Keywords` ergänzt Suchwörter, und `Run` (bekommt den `IServiceProvider`) führt Code statt `Href` aus. `?new=1` auf einer Seite mit `CoworkeeDataTable` und `OnCreate` öffnet einmal deren Anlegen-Dialog (mit `CreatePermission` nur für Benutzer, die sie haben), ein Befehl *Neues ...* braucht also nicht mehr. Datensätze registrierst du auf dem Server neben ihrem OData-Set, siehe [Globale Suche](../web/global-search.md).

Für alles andere, was im Browser lebt, schreibst du einen Provider (Daten des Servers gehören in einen Provider der globalen Suche). Er bekommt den bisher getippten Text und liefert Einträge; die Palette filtert und sortiert sie, außer du setzt `Matched = true`, weil du selbst gesucht hast.

```csharp
public sealed class HelpArticles(IHelpApi help) : ICommandPaletteProvider
{
    public async Task<IEnumerable<CommandPaletteItem>> GetItemsAsync(string query, CancellationToken cancellationToken) =>
        query.Length < 3 ? [] : (await help.SearchAsync(query, cancellationToken))
            .Select(a => new CommandPaletteItem("Help", a.Title) { Icon = Icons.Material.Outlined.HelpOutline, Href = a.Url, Matched = true });
}

builder.Services.AddCommandPaletteProvider<HelpArticles>();
```

`Order` sortiert die Gruppen nach ihrem kleinsten Wert (Seiten 0, Datensätze 10, Aktionen 20, der Assistent zuletzt), `Keywords` gibt der Suche weitere Wörter, `Subtitle` ist eine zweite Zeile, und `Run` ersetzt den Link durch eigenen Code. Einträge mit Link erscheinen nach der Benutzung unter *Zuletzt*.
