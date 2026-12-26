# Resource calendar

`ResourceCalendar` (namespace `Coworkee.Client.Blazor.Components.Calendar`) shows resources (people, rooms, machines) as rows and days as columns, with a bar per item: absences of a team, a shift roster, bookings. Weekends and marked days (public holidays) are shaded, today is highlighted, and overlapping items are stacked in lanes. Every day has a morning and an afternoon half, so half days are shown exactly.

```razor
<ResourceCalendar Resources="_people" Items="_absences" Marks="_holidays"
                  @bind-From="_from" @bind-Span="_span"
                  OnItemClick="OpenAsync" OnRangeSelected="RequestAsync" />
```

```csharp
_people = [new CalendarResource(personId.ToString(), "Ann Lee", "Sales", UserId: userId, Group: "Sales")];
_absences = [new CalendarItem(personId.ToString(), new(2026, 3, 2), new(2026, 3, 6), "Vacation", "#22c55e", HalfStart: true, Tentative: !approved)];
_holidays = [new CalendarDayMark(new(2026, 4, 3), "Good Friday")];
```

- `CalendarResource`: `Group` puts rows under a header; with a `UserId` and no `ResourceTemplate` the row shows the user's avatar (picture and presence) next to `Title` and `Subtitle`. A row grows with its resource cell; the lanes of the bars stay 28px high.
- `CalendarItem`: the first value is the `ResourceId` of its row (an item has no id of its own). `Start` and `End` are inclusive, `HalfStart`/`HalfEnd` start or end the bar at noon, `Tentative` hatches it (pending requests), `Icon` shows a MudBlazor icon in the bar, `Data` holds an object of your own that you get back in `OnItemClick`.
- `CalendarDayMark`: shades a day for every row, or for one row with `ResourceId`.
- `From` and `Span`: the first day shown and the period. `From` defaults to today; a month starts at its first day, a week at the first day of the week of the culture. `Span` is `Week`, `TwoWeeks` or `Month` (default). Both support two-way binding. The toolbar moves by one span, and *Today* goes back. `ToolbarContent` adds your filters to the toolbar, `ShowToolbar="false"` hides it.
- `WorkDays`: days drawn as working days (Monday to Friday by default). `CalendarResource.WorkDays` replaces them for one row, so the free days of part-time people are shaded: `new CalendarResource(id, "Bob Ray", WorkDays: new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday })`.
- Width: the day columns share the available width. A month fits into about 800px; below that the calendar scrolls sideways and fades out at its right edge.
- Further attributes (`id`, `data-testid`, `aria-label`, ...) are set on the root element and override its defaults.
- `ResourceTemplate` lets you render the resource cell of a row yourself, `ResourceHeader` is the text above the resource column, and `Class` styles the root element. `Height` limits the height of the rows (default `auto`; with a CSS length they scroll inside it).
- `OnRangeSelected`: dragging over the days of one row reports a `CalendarRange(Resource, Start, End)`, for example to open a request dialog for those days. Without a handler, dragging is off. A range never starts on an item.
