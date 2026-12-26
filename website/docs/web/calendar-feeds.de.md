# Kalender-Feeds

`Coworkee.Application.Calendar` schreibt iCalendar-Dateien (RFC 5545) für alles, was eine Kalender-App importieren oder abonnieren soll, etwa Abwesenheiten, Termine oder Fristen. `Results.Ics(...)` aus `Coworkee.AspNetCore.Http` gibt sie aus einem Endpunkt zurück.

```csharp
using Coworkee.Application.Calendar;
using Coworkee.AspNetCore.Http;

var calendar = new IcsCalendar { Name = "Team absences", RefreshInterval = TimeSpan.FromHours(1) }.Add(
    IcsEvent.AllDay($"{absence.Id}@my-app", absence.First, absence.Last, $"{name}: vacation") with { Transparent = true },
    new IcsEvent($"{talk.Id}@my-app", IcsTime.InZone(talk.StartsAt, "Europe/Berlin"), "Annual review")
    {
        End = IcsTime.InZone(talk.StartsAt.AddHours(1), "Europe/Berlin"),
        Location = "Room 2",
        Url = new Uri($"{appUrl}/talks/{talk.Id}"),
        Status = IcsStatus.Confirmed,
        Organizer = new IcsPerson(lead.Email, lead.Name),
        Attendees = [new IcsPerson(employee.Email, employee.Name)],
    });

return Results.Ics(calendar);              // text/calendar; charset=utf-8
return Results.Ics(calendar, "talks.ics"); // dasselbe als Download
```

| Teil | Was es schreibt |
|---|---|
| `IcsTime` | `DateOnly` → ganzer Tag (`VALUE=DATE`), `DateTimeOffset` → UTC (`…Z`), `IcsTime.InZone(wallClock, "Europe/Berlin")` (ein `DateTime`) → `TZID=` mit der Ortszeit. Die ersten beiden werden implizit umgewandelt oder kommen aus `IcsTime.Date(day)` und `IcsTime.Utc(instant)`. |
| `IcsEvent` | `Uid` (stabil über Abrufe hinweg, damit Änderungen den Termin ersetzen), `Start`, `Summary`, optional `End` (exklusiv), `Description`, `Location`, `Url`, `Status` (`Tentative`, `Confirmed`, `Cancelled`), `Categories`, `Organizer`, `Attendees`, `Transparent` (blockiert die Zeit nicht), `Stamp`. |
| `IcsEvent.AllDay(uid, first, last, summary)` | Tage von `first` bis `last`, beide eingeschlossen (`DTEND` ist der Tag nach `last`). |
| `IcsCalendar` | `Name` (`X-WR-CALNAME`), `RefreshInterval` (`REFRESH-INTERVAL`, `X-PUBLISHED-TTL`), `ProductId`, `Stamp` (Standard jetzt, wird zu `DTSTAMP`), `ToString()`. |

Text wird maskiert (`\`, `;`, `,` und Zeilenumbrüche), Parameter mit `:;,` stehen in Anführungszeichen. Zeilen werden nach 75 Oktetts umbrochen, ohne ein UTF-8-Zeichen zu teilen. Lange Texte mit Umlauten oder Emojis bleiben deshalb gültig.

!!! note "Zeitzonen"
    `TZID` wird ohne `VTIMEZONE`-Block geschrieben. Google Kalender, Outlook und Apple Kalender kennen IANA-IDs. Für strenge Parser nimmst du stattdessen UTC (`DateTimeOffset`).

## Abonnement-Feeds

Kalender-Apps abonnieren eine Adresse und rufen sie alle paar Stunden ab. Sie schicken kein Cookie und keinen Token-Header, deshalb dient die Adresse selbst als Zugangsdaten:

```csharp
app.MapGet("/api/v1/absences/ics/{token}", async (string token, AbsenceFeed feed, HttpContext http, CancellationToken ct) =>
    {
        if (await feed.RenderAsync(token, ct) is not { } calendar)
        {
            return Results.NotFound();
        }

        http.Response.Headers.CacheControl = "private, max-age=900";
        http.Response.Headers["X-Robots-Tag"] = "noindex";
        return Results.Ics(calendar);
    })
    .AllowAnonymous();
```

- **Token:** 32 Zufallsbytes (`RandomNumberGenerator.GetHexString(64)`) pro Benutzer und Feed, gespeichert mit der Benutzer-ID. Ein neues Token macht die alte Adresse ungültig. Schlag es mit `IgnoreQueryFilters()` nach und rendere als dieser Benutzer (`CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId))`), damit der Feed genau zeigt, was der Benutzer sehen darf.
- **Unbekanntes Token:** `404`, nie `401` (bei `401` würden Kalender-Apps nach einem Passwort fragen).
- **Caching:** `private` verhindert, dass gemeinsame Caches und Proxys die geheime Adresse speichern. Ein `max-age` von 5 bis 60 Minuten reicht, weil die Apps nach ihrem eigenen Plan aktualisieren (Google alle paar Stunden, egal was `RefreshInterval` sagt). Setz kein `no-store`: Outlook lädt den Feed damit bei jedem Öffnen neu.
- **Links:** Biete neben der `https://`-Adresse auch `webcal://host/api/v1/absences/ics/{token}` an. Bei `webcal` öffnen die meisten Apps den Abonnieren-Dialog.
- **Umfang:** Begrenze den Zeitraum, zum Beispiel auf zwei Monate zurück und ein Jahr voraus, statt die ganze Historie auszuliefern.
