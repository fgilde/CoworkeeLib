# Ressourcenkalender

`ResourceCalendar` (Namespace `Coworkee.Client.Blazor.Components.Calendar`) zeigt Ressourcen (Personen, Räume, Maschinen) als Zeilen und Tage als Spalten, mit einem Balken je Eintrag: Abwesenheiten eines Teams, ein Schichtplan, Buchungen. Wochenenden und markierte Tage (Feiertage) sind hinterlegt, heute ist hervorgehoben, und überlappende Einträge liegen in Spuren untereinander. Jeder Tag hat eine Vormittags- und eine Nachmittagshälfte, damit halbe Tage genau dargestellt werden.

```razor
<ResourceCalendar Resources="_people" Items="_absences" Marks="_holidays"
                  @bind-From="_from" @bind-Span="_span"
                  OnItemClick="OpenAsync" OnRangeSelected="RequestAsync" />
```

```csharp
_people = [new CalendarResource(personId.ToString(), "Ann Lee", "Vertrieb", UserId: userId, Group: "Vertrieb")];
_absences = [new CalendarItem(personId.ToString(), new(2026, 3, 2), new(2026, 3, 6), "Urlaub", "#22c55e", HalfStart: true, Tentative: !approved)];
_holidays = [new CalendarDayMark(new(2026, 4, 3), "Karfreitag")];
```

- `CalendarResource`: `Group` stellt Zeilen unter eine Überschrift; mit `UserId` und ohne `ResourceTemplate` zeigt die Zeile den Avatar der Person (Bild und Anwesenheit) neben `Title` und `Subtitle`. Eine Zeile wächst mit ihrer Ressourcenzelle; die Spuren der Balken bleiben 28px hoch.
- `CalendarItem`: der erste Wert ist die `ResourceId` seiner Zeile (ein Eintrag hat keine eigene Id). `Start` und `End` zählen mit, mit `HalfStart`/`HalfEnd` beginnt oder endet der Balken mittags, `Tentative` schraffiert ihn (offene Anträge), `Icon` zeigt ein MudBlazor-Icon im Balken, `Data` enthält ein eigenes Objekt, das du in `OnItemClick` zurückbekommst.
- `CalendarDayMark`: hinterlegt einen Tag in allen Zeilen oder mit `ResourceId` in einer.
- `From` und `Span`: der erste angezeigte Tag und der Zeitraum. `From` ist standardmäßig heute; ein Monat beginnt an seinem Ersten, eine Woche am ersten Wochentag der Kultur. `Span` ist `Week`, `TwoWeeks` oder `Month` (Standard). Beide unterstützen Two-Way-Binding. Die Werkzeugleiste blättert um einen Zeitraum weiter, *Heute* springt zurück. `ToolbarContent` ergänzt eigene Filter in der Werkzeugleiste, `ShowToolbar="false"` blendet sie aus.
- `WorkDays`: Tage, die als Arbeitstage gezeichnet werden (standardmäßig Montag bis Freitag). `CalendarResource.WorkDays` ersetzt sie für eine Zeile, so werden die freien Tage von Teilzeitkräften hinterlegt: `new CalendarResource(id, "Bob Ray", WorkDays: new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday })`.
- Breite: Die Tagesspalten teilen sich die verfügbare Breite. Ein Monat passt in etwa 800px; darunter scrollt der Kalender seitlich und läuft am rechten Rand weich aus.
- Weitere Attribute (`id`, `data-testid`, `aria-label`, ...) werden auf das Wurzelelement gesetzt und haben Vorrang vor dessen Standardwerten.
- Mit `ResourceTemplate` zeichnest du die Ressourcenzelle einer Zeile selbst, `ResourceHeader` ist der Text über der Ressourcenspalte, und `Class` gestaltet das Wurzelelement. `Height` begrenzt die Höhe der Zeilen (Standard `auto`; bei einer CSS-Länge scrollen sie darin).
- `OnRangeSelected`: Ziehen über die Tage einer Zeile meldet einen `CalendarRange(Resource, Start, End)`, etwa um einen Antragsdialog für diese Tage zu öffnen. Ohne Handler ist das Ziehen abgeschaltet. Ein Bereich beginnt nie auf einem Eintrag.
