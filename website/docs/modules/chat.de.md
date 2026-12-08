# Chat

`Coworkee.Chat` ergänzt Direkt- und Gruppenchats zwischen den Personen eines Mandanten: formatierte Nachrichten, Erwähnungen von Personen und Datensätzen, Antworten, Reaktionen, Dateien und Bilder, Bearbeiten und Löschen, Lesebestätigungen und wer gerade schreibt. Alles erreicht die Mitglieder über den [Realtime-Hub](realtime.md) auf ihrem Topic `user:{id}`, jeder offene Tab aktualisiert sich sofort.

![Chat-Seite](../assets/screenshots/chat-light.webp){ .shot }

```csharp
[DependsOn(typeof(CoworkeeChatModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Das Modul hängt von den Modulen Identity, Realtime, Storage und Hintergrundjobs ab (Dateien landen im [Blob-Speicher](storage.md), ein Job löscht nie gesendete Dateien). Erwähnungen benachrichtigen über das Benachrichtigungsmodul (siehe [Realtime und Benachrichtigungen](realtime.md#benachrichtigungen)), wenn die App es hat. Die Vorlage fügt es mit der Option `chat` hinzu (standardmäßig an).

Chatten braucht die Berechtigung `Chat.Use` (*Mit Personen des Mandanten chatten*); sie zeigt die Seite *Chat* (`/chat`, `?c={id}` öffnet einen Chat) in der Navigation. Die Seite füllt im Layout der Bibliothek das Fenster unter ihrem Kopf (in einem eigenen Layout 75 % des Fensters); siehe [Panels, Fenster und die Chat-App](#panels-fenster-und-die-chat-app). Freie Gruppenchats anlegen braucht `Chat.Groups.Create` (*Gruppenchats erstellen*, schließt `Chat.Use` ein); die Chats der eigenen Gruppen brauchen nur `Chat.Use`. Chats findet auch die [globale Suche](../web/global-search.md) (Provider `chats`).

Niemand liest einen Chat, in dem er nicht ist: Keine Berechtigung (auch nicht die eines Administrators) öffnet die Nachrichten anderer.

## Panels, Fenster und die Chat-App

![Chatseite mit zwei Chats nebeneinander](../assets/screenshots/chat-panels-light.webp){ .shot }

Auf breiten Bildschirmen (ab dem Breakpoint `md`, 960 px) ist die Chatseite ein [`MudExDockLayout`](https://www.mudex.org/) von MudBlazor.Extensions: Die Liste und jeder offene Chat sind Panels.

- Ein in der Liste gewählter Chat öffnet sich als Tab neben dem Chat im Vordergrund; ein schon offener kommt nach vorn. Einen Tab an den Rand eines anderen Panels ziehen zeigt Chats nebeneinander, Panels lassen sich an ihren Rändern in der Größe ändern, das Kreuz des Tabs schließt einen Chat. Die Liste lässt sich nicht schließen; sie startet mit 340 px und lässt den Rest den Chats, schmale Panels lassen im Kopf die Mitglieder-Avatare und die Anzahl weg und behalten seine Buttons.
- Ein Chat in einem Tab hinter einem anderen markiert nichts als gelesen: Seine Nachrichten bleiben ungelesen (der Tab zeigt ihre Zahl, *Bob (2)*), bis er nach vorn kommt.
- *In eigenem Fenster öffnen* im Kopf eines Chats verschiebt ihn in ein eigenes Browserfenster und nimmt ihn aus dem Dock. Das Fenster zeigt nur diesen Chat (`/chat/app?c={id}&solo=1`); denselben Chat erneut öffnen holt sein Fenster nach vorn. *Den Chat in einem eigenen Fenster öffnen* über der Liste öffnet dort den ganzen Chat (`/chat/app`). Ausblenden oder Verlassen des Chats schließt sein Fenster.
- Die Anordnung bleibt: Die offenen Chats, was nebeneinander oder als Tab liegt, die Größen und der Tab im Vordergrund kommen nach dem Neuladen wieder, pro Benutzer und Browser (`localStorage`, die Seite und `/chat/app` jeweils eigen). Ein Chat, den der Benutzer nicht mehr sehen darf (ausgeblendet, verlassen, aus ihm entfernt), fällt still weg; der Chat in der Adresse (`?c=`) kommt nach vorn. Wer den letzten Chat schließt, verwirft die Anordnung.
- Auf Smartphones zeigt die Seite wie bisher die Liste oder einen Chat mit Zurück-Pfeil.

Die Fenster sind eigene Seiten der App, keine verschobenen Teile der Chatseite: Jedes meldet sich mit demselben Cookie an, hat eine eigene Realtime-Verbindung und bekommt jede Nachricht, Lesemarke und Änderung live, auch wenn das Fenster, das es geöffnet hat, weiternavigiert oder geschlossen wurde. Dialoge, Menüs und die Erwähnungsliste öffnen sich im Fenster selbst. Blockiert der Browser Pop-ups, erscheint *Das Fenster konnte nicht geöffnet werden. Erlaube Pop-ups für diese Seite.*

Eine neue Nachricht zeigt ihre Snackbar nur dort, wo noch niemand den Chat sieht: Die Fenster eines Benutzers im selben Browser sagen einander, welche Chats sie zeigen (ein `BroadcastChannel` pro Benutzer; die Panels im Vordergrund, die offenen Mini-Chats, ein eigenes Fenster, die Chat-App). Ein Fenster zählt, solange es sichtbar ist; minimiert oder als Tab im Hintergrund zeigt es nichts, geschlossen meldet es sich ab. Liegt der Chat in einem eigenen Fenster neben der App, bleibt die App für ihn still.

![Der Chat für sich, als App installiert](../assets/screenshots/chat-app-dark.webp){ .shot }

### Der Chat als eigene App

`/chat/app` (Seitenschlüssel `chat-app` der Bibliothek) ist der Chat ohne App-Leiste, Navigation, Fußzeile, Mini-Chats und Assistent, fensterfüllend. Seine Seiten verlinken ein eigenes Web-Manifest (`/bff/pwa/chat.webmanifest`: Id, `start_url` und `scope` `/chat/app`, Name *{App} Chat*, Kurzname *Chat*, als Icon eine Sprechblase in der Farbe der App-Leiste von `/bff/pwa/chat-icon`), daher installieren Chrome und Edge ihn als zweite App neben der App selbst: über das Installieren-Symbol in der Adressleiste auf `/chat/app` oder *Den Chat als App installieren* über der Liste, sobald der Browser es anbietet. Installiert hat er ein eigenes Fenster, Taskleisten-Symbol und Startmenü-Eintrag und öffnet direkt den Chat.

Er braucht die [installierbare App](../ui/phones-and-pwa.md#installierbare-app) (`CoworkeePwa` in `App.razor`, Template-Option `pwa`); ohne sie funktioniert `/chat/app` im Browser, lässt sich aber nicht installieren. Die Seite abschalten (`Pages.Disable("chat-app")`) entfernt auch die Fenster-Knöpfe der Chatseite und der Mini-Chats.

## Personen finden

*Chatten mit…*, *Neue Gruppe*, *Personen hinzufügen* und `@name` in der Befehlspalette fragen alle den Server, eine Seite nach der anderen: zuerst Personen mit Direkt-Chat (neueste zuerst), dann die übrigen nach Namen, gesucht in Vorname, Nachname und E-Mail während des Tippens (nach 300 ms Pause). Die Auswahl lädt nie den ganzen Mandanten und bleibt so auch bei zehntausenden Personen schnell; *Mehr anzeigen* lädt die nächste Seite, lange Listen werden virtualisiert.

In einem Chat bietet `@` seine **Mitglieder** an (ohne den Schreibenden), nach Namen gesucht (`GET /api/v1/chat/chats/{id}/members`): Nur sie lesen die Nachricht und erfahren von der Erwähnung. Ohne Chat (`ChatMentionSource` ohne einen) sucht `@` unter denselben Personen, acht auf einmal, beste Treffer zuerst (`GET /api/v1/chat/people`): Vor- und Nachnamen, die mit dem ersten Wort beginnen, dann Namen, die es enthalten, dann Treffer nur über die E-Mail. So drängt ein Chatpartner, dessen E-Mail das Wort nur enthält (etwa die Firmendomain), die gemeinte Person nie aus der Liste. Jedes Wort muss passen, `@anna sm` grenzt also über Vor- und Nachnamen ein. Der Editor wartet eine Pause von 150 ms zwischen den Tasten ab, und eine neuere Suche antwortet für ältere, die noch laufen. Bei TipTap beendet ein Leerzeichen die Erwähnung, dort also nach Vor- oder Nachnamen suchen; Quill nimmt auch Leerzeichen.

Wer gefunden wird:

- standardmäßig alle Aktiven des Mandanten;
- mit der Einstellung *Nur mit Personen meiner Gruppen chatten* (`Chat.PeopleOfMyGroupsOnly`, global oder pro Mandant, standardmäßig aus) nur Personen, die eine Gruppe mit dem Benutzer teilen: Mitglieder seiner Gruppen und, solange `Groups.MembershipIncludesSubgroups` an ist, der Gruppen darüber und darunter. Die Standardgruppe (jeder neue Benutzer tritt ihr bei) zählt für niemanden. Wer `Identity.Groups.ScopeAll` hat, findet weiter alle. Bestehende Chats bleiben.

## Schreiben

- Das Eingabefeld ist der `RichTextEditor` der Bibliothek (TipTap oder Quill, wie der Admin es in der Einstellung *Rich-Text-Editor* gewählt hat, siehe [Mailing](mailing.md#vorlage-bearbeiten)) mit kurzer Werkzeugleiste: fett, kursiv, durchgestrichen, Code, Zitat, Listen, Link. TipTap versteht beim Tippen auch Markdown-Kürzel (`**fett**`, `*kursiv*`, `- ` Liste, `> ` Zitat, `` ` `` Code).
- **Enter** sendet, **Umschalt+Enter** bricht die Zeile um. Ist eine Erwähnungsliste offen, wählt Enter den Eintrag.
- **`@`** schlägt die Mitglieder des Chats vor. Eine Erwähnung verlinkt auf die Seite der Person (`/people/{id}`, Seitenschlüssel `person`) und zeigt immer ihren aktuellen Namen.
- **`#`** schlägt Datensätze aus der [globalen Suche](../web/global-search.md) vor (jeder Provider, den der Schreibende nutzen darf, außer Chats). Die Erwähnung verlinkt auf die Seite des Datensatzes. Jeder Leser sieht sie nur, wenn seine eigene Suche den Datensatz findet; sonst erscheint sie als *#eingeschränkt* mit Schloss, ohne Bezeichnung und Link. Eine Erwähnung eines Datensatzes, den der Schreibende nicht sehen darf, wird abgelehnt.
- **Dateien**: über die Büroklammer, per Drag-and-drop auf das Eingabefeld oder durch Einfügen eines Bildes. Uploads zeigen ihren Fortschritt und öffnen sich im Datei-Viewer, sobald sie oben sind. Bilder erscheinen direkt als kleines WebP, das der Server erzeugt (`/thumbnail`, höchstens 480 px, aufrecht gedreht), andere Dateien als Chip; ein Klick öffnet die Datei in `MudExFileDisplay` (siehe [Dateien anzeigen](files.md#dateien-anzeigen)). Nur Mitglieder des Chats laden sie (`GET /api/v1/chat/attachments/{id}`), ausgeliefert wie im Dateimodul (kein Sniffing, inline in einer Sandbox). Hochgeladene, aber nie gesendete Dateien werden nach `Coworkee:Chat:UnsentAttachmentLifetime` gelöscht (Standard `1.00:00:00`, ein Job prüft stündlich).
- **Antworten**, **reagieren** (👍 ❤️ 😂 🎉 😮 😢, ein Klick auf eine Reaktion fügt die eigene hinzu oder nimmt sie zurück), **bearbeiten** und **löschen** stehen im Menü jeder Nachricht. Nur der Absender bearbeitet oder löscht; eine bearbeitete Nachricht zeigt *bearbeitet*, eine gelöschte *Diese Nachricht wurde gelöscht.* und verliert Dateien und Reaktionen.
- Die Häkchen unter einer eigenen Nachricht zeigen, wer sie gelesen hat (Tooltip mit Namen).
- Mit der Lupe suchst du in einem Chat: Nachrichten, die jedes Wort enthalten.

Der Server bereinigt jede Nachricht: Es bleiben nur Formatierung, Listen, Zitate, Code und Links (`http`, `https`, `mailto`, öffnen in einem neuen Tab); Skripte, Styles, Bilder und Event-Attribute fallen weg. Erwähnungen werden in einer festen Form gespeichert und für jeden Leser gerendert.

## Gruppenchats

Es gibt zwei Arten: freie Gruppenchats mit Namen und frei gewählten Personen, und die Chats der Gruppen, zu denen der Benutzer gehört. Einen Direkt-Chat gibt es pro Paar genau einmal, er behält seine zwei Personen.

### Freie Gruppenchats

*Neue Gruppe* (mit `Chat.Groups.Create`) fragt nach einem Namen und den Personen (die der Benutzer finden kann, höchstens 100 pro Chat). Der Ersteller ist der erste **Admin**. Admins benennen den Chat um, fügen Personen hinzu, entfernen sie und machen andere zu Admins (*Mitglieder* im Gruppenmenü oder `PUT …/members/{userId}/owner`); ein Chat behält immer einen Admin. Jeder kann austreten; tritt der letzte Admin aus, wird das längste Mitglied Admin. Mitglieder eines freien Gruppenchats sehen, wer eine Nachricht gelesen hat (Haken).

### Chats von Gruppen

*Chat einer Gruppe* listet die Gruppen des Benutzers und öffnet den Chat einer davon. Nichts wird vorab angelegt: Den Chat einer Gruppe gibt es, sobald ihr erstes Mitglied ihn öffnet; dann sehen ihn alle in der Gruppe in ihrer Liste (live).

- **Mitglieder** sind die Mitglieder der Gruppe, bei jeder Anfrage gelesen: Wer der Gruppe beitritt, ist im Chat, wer sie verlässt, ist sofort draußen (auch über Importe, Verschieben und Benutzeränderungen). Chatliste und Ungelesen-Zähler laden neu, wenn sich Gruppenmitgliedschaften ändern (Realtime-Topic `tenant:permissions`).
- **Untergruppen** folgen der Einstellung `Groups.MembershipIncludesSubgroups`, wie bei den Daten: Ist sie an, sind Mitglieder einer Gruppe auch in den Chats all ihrer Untergruppen (sie arbeiten dort ja mit); ist sie aus, sind nur direkte Mitglieder im Chat einer Gruppe. Die Standardgruppe hat keinen Chat.
- **Name** ist der Name der Gruppe und folgt ihren Umbenennungen; Umbenennen, Hinzufügen und Entfernen werden abgelehnt (`chat.follows_group`), austreten heißt die Gruppe verlassen.
- Tausende Mitglieder sind kein Problem: `ChatConversationDto.Members` ist beim Chat einer Gruppe leer und `MemberCount` zählt sie; *Mitglieder* blättert sie auf dem Server durch. Lesemarken gibt es pro Leser (wer den Chat nie geöffnet hat, hat alle Nachrichten ungelesen), sie werden anderen aber nicht gezeigt; Lesen schickt den anderen Mitgliedern also nichts.
- `Identity.Groups.ScopeAll` reicht für Daten, nicht für Chats: Ein Administrator sieht nur die Chats der Gruppen, in denen er Mitglied ist.

## Chats ausblenden und verlassen

Das Menü des geöffneten Chats (⋮) bietet, was zu seiner Art passt:

- **Chat ausblenden** (Direkt-Chats und Chats von Gruppen) nimmt den Chat aus der eigenen Liste des Benutzers und markiert ihn als gelesen; die anderen behalten ihn. Ein Direkt-Chat kommt mit der nächsten Nachricht zurück, denn dort ist jede Nachricht für ihn. Der Chat einer Gruppe kommt zurück, wenn ihn jemand erwähnt: Die Gruppe darf er nicht verlassen, und eine lebhafte Gruppe brächte ihn sonst mit jeder Nachricht zurück. Bis dahin zählen ihre Nachrichten für niemanden als ungelesen, zeigen keine Snackbar und erreichen ihn weder live noch im Ungelesen-Zähler. Beide kommen zurück, wenn er sie wieder öffnet (*Chatten mit…*, *Chat einer Gruppe*) oder darin schreibt; ein Link (`/chat?c={id}`, eine Benachrichtigung) öffnet einen ausgeblendeten Chat weiterhin, ohne ihn zurück in die Liste zu holen.
- **Gruppe verlassen** (freie Gruppenchats) nimmt den Benutzer heraus; er sieht ihre Nachrichten nicht mehr. Einen freien Gruppenchat kann man nicht ausblenden: Es gibt keine Auswahl, in der man ihn wiederfände.

Ausblenden und Verlassen erreichen die anderen Tabs des Benutzers sofort: Die Liste entfernt den Chat, ein geöffneter schließt sich, sein Mini-Chat ebenso (`chat.hidden`, siehe [Live-Ereignisse](#live-ereignisse)).

## Mini-Chats

![Mini-Chat-Dock](../assets/screenshots/chat-dock-light.webp){ .shot }

Chats öffnen sich auch als Mini-Chats in einem Dock unten rechts, links neben dem Assistenten-Button, bis zu drei gleichzeitig:

- die Kopfzeile minimiert ein Fenster auf seine Leiste (mit der Zahl neuer Nachrichten), *Im Chat öffnen* holt es auf die Chatseite, das Kreuz schließt es;
- *In eigenem Fenster öffnen* verschiebt ihn in ein eigenes Browserfenster (siehe [Panels, Fenster und die Chat-App](#panels-fenster-und-die-chat-app));
- die offenen Fenster merkt sich der Browser pro Benutzer, sie kommen nach einem Neuladen wieder;
- auf dem Handy füllt ein offener Mini-Chat den Bildschirm.

So öffnest du einen: *Als Mini-Chat öffnen* auf der Chatseite, die Befehlspalette (**Chatten mit…** wählt eine Person; `@name` listet passende Personen direkt), ein Klick auf den Avatar einer anderen Person (*Chat* oder *Profil*), der Button *Chat* auf der Personenseite, die Snackbar einer neuen Nachricht und eine Erwähnungs-Benachrichtigung. Ohne Dock auf dem Bildschirm (eigenes Layout) führen diese auf die Chatseite.

`ChatDock` (scoped) öffnet Chats aus eigenen Komponenten, als Mini-Chat oder in einem eigenen Fenster:

```csharp
@inject ChatDock Dock
<MudButton OnClick="() => Dock.OpenWithAsync(customer.ContactUserId)">Chat</MudButton>
<MudButton OnClick="() => Dock.PopOutAsync(chatId)">In eigenem Fenster öffnen</MudButton> @* false: der Browser hat das Fenster blockiert *@
```

## Erwähnungen und Benachrichtigungen

Eine Erwähnung benachrichtigt nur **Mitglieder** des Chats (Typ `chat.mention`, Link `/chat?c={id}`, der den Mini-Chat öffnet). Wer außerhalb des Chats erwähnt wird, bekommt einen Link auf seine Person, aber keine Benachrichtigung: Er könnte die Nachricht ohnehin nicht lesen. Neue Nachrichten ohne Erwähnung zeigen eine Snackbar in der App (keine dauerhafte Benachrichtigung), außer der Chat ist in einem der Fenster des Benutzers zu sehen (siehe [Panels, Fenster und die Chat-App](#panels-fenster-und-die-chat-app)).

## Der Assistent im Chat

![Der Assistent antwortet in einem Chat von Personen](../assets/screenshots/chat-ai-mention-light.webp){ .shot }

Ist der [Assistent](ai.md) aktiv, holt `@AI` ihn in jeden Chat: Die Erwähnungsliste bietet *AI* an erster Stelle an (im Quill-Editor mit Funkeln), allen, die ihn nutzen dürfen (`Ai.Chat`); andere sehen ihn nie. Auch ein getipptes und abgeschicktes `@AI`, das nicht aus der Liste gewählt wurde, zählt, wenn der Schreibende den Assistenten nutzen darf (als eigenes Wort, nicht in Code, Links oder Adressen); für andere bleibt es Text. Eine Nachricht, die ihn erwähnt, bekommt eine Antwort **im Chat**, vom Absender *Assistent* mit dem Chip *AI* und eigenem Avatar, als Antwort auf die Frage, für alle Mitglieder zugleich und live in jedem offenen Tab. Während er arbeitet, sehen alle Mitglieder *Denkt nach…* und dann die Antwort, während sie entsteht; kann er nicht antworten (keine Verbindung, das Modell scheitert, der Fragende hat den Chat verlassen), sagt eine Nachricht mit Warnzeichen stattdessen, warum.

Er liest die letzten 30 Nachrichten des Chats vor der Frage (höchstens etwa 20.000 Zeichen, Dateien früherer Nachrichten nur mit Namen) und die Frage selbst mit ihren Dateien (siehe [Dateien für die KI](ai.md#dateien-fur-die-ki)); die Antwort kommt als Markdown zurück, gerendert zum sicheren HTML des Chats (kein rohes HTML, keine Erwähnungen, Links geprüft wie in jeder Nachricht). Niemand bearbeitet sie; sie zählt als neue Nachricht wie jede andere. Löschen darf sie, wer gefragt hat, außerdem die Admins eines freien Gruppenchats und die Besitzer der Gruppe beim Chat einer Gruppe (eine eigene Moderationsberechtigung hat der Chat nicht); die anderen sehen bei ihr kein *Löschen*, und der Server lehnt ab (`403`, `chat.not_your_answer`). Ein Admin löscht so nur Antworten des Assistenten, nie die Worte der anderen.

!!! warning "Der Assistent antwortet mit den Rechten dessen, der ihn erwähnt hat"
    Die Antwort läuft als der Benutzer, der `@AI` geschrieben hat, mit seinen Berechtigungen, Gruppen und Datenfiltern, und jedes Mitglied des Chats liest sie. Wer mehr Rechte hat, kann so in einem Gruppenchat Daten zeigen, die andere darin selbst nicht öffnen könnten. Der Assistent ist angewiesen, nur zu teilen, was die Frage braucht, die Verantwortung liegt aber beim Erwähnenden: In Chats mit Personen mit weniger Rechten frag nach dem, was alle sehen dürfen. Im Chat **liest** er nur (Abfragen und Suchen; kein Werkzeug, das Daten ändert, denn dort könnte niemand bestätigen); für Änderungen verweist er auf einen eigenen KI-Chat. Seine Werkzeugaufrufe werden als der erwähnende Benutzer protokolliert (Kanal `chat`).

Eine neue Nachricht mit der Erwähnung löst ihn aus, ebenso eine Bearbeitung, die `@AI` zu einer Nachricht hinzufügt, die der Assistent noch nicht beantwortet hat: **eine Antwort je Nachricht**, das Bearbeiten einer beantworteten (oder gerade beantworteten) Frage oder einer, deren Antwort gelöscht wurde, fragt also nicht erneut. Der Text `@AI` ohne das Erwähnungselement löst ihn nie aus.

`@AI` zählt gegen das [Ratenlimit](../security/rate-limiting.md) des Assistenten (Policy `ai`, standardmäßig 30 pro Minute je Benutzer), im selben Zähler wie das Assistenten-Fenster: Darüber ist die Antwort eine Warnung *Zu viele Fragen an den Assistenten in kurzer Zeit. Bitte kurz warten und erneut fragen.*, und das Modell wird nicht gefragt. Die Regel ändert sich auf der Seite *Ratenlimits* wie jede Regel der Policy. Bilder an ein Modell, das keine Bilder liest, fallen bei einem zweiten Versuch weg, statt die Antwort scheitern zu lassen, und die Antwort endet mit *Das Bild konnte nicht gelesen werden: Das KI-Modell versteht keine Bilder.* (siehe [Dateien für die KI](ai.md#dateien-fur-die-ki)).

Die Antwort läuft im API-Prozess, nachdem die Nachricht gespeichert ist, unter dem verteilten Lock (`IDistributedLock`): Auch mit mehreren API-Instanzen bekommt eine Nachricht genau eine Antwort. Ein Neustart mittendrin verliert sie: Beim nächsten Start beantwortet die API jede Erwähnung der letzten 7 Tage ohne Antwort, die gerade keine andere Instanz beantwortet, mit *Antwort abgebrochen, bitte erneut fragen.*, und offene Chats laden neu, sobald ihre Verbindung zurück ist, so dass kein Chat dauerhaft *Denkt nach…* zeigt. Die Warnungen des Assistenten erscheinen in der Sprache des Lesers.

### KI-Chats

![Ein KI-Chat als Panel neben einem Chat von Personen](../assets/screenshots/chat-ai-panel-dark.webp){ .shot }

Die Unterhaltungen des [Assistenten-Fensters](ai.md#das-assistenten-fenster) erscheinen auch in der Chatliste, nach Datum einsortiert und mit dem Chip *AI* gekennzeichnet: dieselben Unterhaltungen (`AiChatSession`), keine Kopie, eine Frage im Fenster erscheint also hier und umgekehrt. *Neuer KI-Chat* über der Liste öffnet einen Entwurf: ein Panel des Docks wie jeder Chat (Titel mit Funkeln), mit den Werkzeugen des Assistenten, Bestätigungen für Änderungen und [Dateien](ai.md#dateien-fur-die-ki), aber gespeichert wird nichts und in die Liste kommt nichts, bis die erste Nachricht die Unterhaltung anlegt, mit der Id, mit der der Entwurf gezeigt wurde, so dass das Panel bleibt, wo es ist. Ein vorher geschlossener Entwurf hinterlässt nichts; *Neuer KI-Chat* erneut holt den offenen Entwurf nach vorn. Einmal angelegt hat er `?ai={id}` in der Adresse, ist Teil der gemerkten Anordnung und öffnet sich wie jeder Chat in einem eigenen Fenster (`/chat/app?ai={id}&solo=1`, ein Fenster je KI-Chat; das Panel verlässt das Dock). Sein Menü benennt ihn um und löscht ihn; ein gelöschter KI-Chat schließt sein eigenes Fenster; Umbenennen oder Löschen in einem anderen Tab oder im Fenster erreicht das Panel sofort. Auf dem Handy öffnet er sich als Vollbild mit Zurück-Pfeil. Ohne Assistent (abgeschaltet oder ohne `Ai.Chat`) gibt es weder den Button noch KI-Chats in der Liste. Der schwebende Button des Assistenten bleibt der Chatseite fern, wo er den Senden-Button verdecken würde; `Strg+I` öffnet das Fenster weiterhin.

## Anrufe

Jeder Chat kann einen Audio- oder Videoanruf mit Bildschirmfreigabe führen, über den Open-Source-Medienserver [LiveKit](https://github.com/livekit/livekit), den die App selbst betreibt (siehe [LiveKit betreiben](#livekit-betreiben)): ein Anruf je Chat zur selben Zeit, offen für seine Mitglieder. Der Kopf des Chats (Panel, Fenster, eigenes Fenster, installierte App) zeigt *Anruf starten* und *Videoanruf starten*; während ein Anruf läuft, steht dort ein grünes *Beitreten* mit der Zahl der Personen darin, und die Chatliste markiert den Chat mit einem Telefon. Mini-Chats zeigen dasselbe als Symbol.

![Ein Videoanruf auf der Chatseite: die Bühne neben dem Chat, das Telefon in der Chatliste](../assets/screenshots/chat-call-light.webp){ .shot }

![Ein eingehender Videoanruf klingelt auf jeder Seite: Ablehnen, Annehmen, Mit Video annehmen](../assets/screenshots/chat-call-ring-dark.webp){ .shot }

![Ein laufender Gruppenanruf: Telefon in der Liste, Beitreten im Kopf des Chats](../assets/screenshots/chat-call-join-light.webp){ .shot }

- **Klingeln.** Ein Anruf in einem Direkt-Chat oder einem freien Gruppenchat klingelt bei den anderen Mitgliedern in jedem offenen Tab: eine Karte mit dem Anrufer, *Ablehnen*, *Annehmen* und *Mit Video annehmen*, dazu ein leiser Ton (sobald auf der Seite geklickt wurde; vorher erlauben Browser keinen Ton). Es klingelt `RingTimeout` lang (45 Sekunden), hört in jedem Tab auf, sobald der Benutzer in einem davon angenommen oder abgelehnt hat, und für alle, wenn der Anruf endet. Bei Personen, deren [Status](user-status.md#nicht-storen) nicht gestört werden möchte (*Beschäftigt*), klingelt es nicht. Die Chats von Gruppen klingeln nicht (sie können Tausende Mitglieder haben): Sie zeigen, dass ein Anruf läuft.
- **Der Anruf.** Eine dunkle Bühne unten im Fenster mit einer Kachel je Person (die Kamera oder die Initialen, ein Ring um den, der spricht, ein stummes Mikrofon, eine schwache Verbindung), geteilte Bildschirme zuerst und größer. Mikrofon, Kamera, *Bildschirm teilen*, *Geräte* (Mikrofon, Kamera und Lautsprecher, wo der Browser die Wahl erlaubt), Vollbild, *Kleiner*/*Größer* und *Anruf verlassen*. Minimiert schrumpft sie zu einer Leiste mit der Zeit und den Personen; sie bleibt, während der Benutzer zwischen Seiten wechselt. Ein Anruf je Fenster: Wer einen anderen startet, verlässt den ersten. Die Bedienelemente warten, bis die Verbindung steht. Ein Anruf im Direkt-Chat endet, wenn einer der beiden nach dem Annehmen auflegt, wie ein Telefonat; jeder andere endet, wenn der Letzte geht.
- **Nachrichten.** Endet der Anruf, bekommt der Chat *Anruf beendet (3:05)*; ein Anruf, den niemand angenommen hat, endet als *Verpasster Anruf* (nach `RingTimeout` ohne Antwort, im Direkt-Chat auch, wenn der andere ablehnt oder beschäftigt ist) und benachrichtigt die, bei denen er geklingelt hat und die nicht abgelehnt haben (*Verpasster Anruf von Ada*). Der Server beendet ihn, auch wenn der Anrufer sein Fenster geschlossen hat: Der Start eines Anrufs plant einen [Hintergrundjob](background-jobs.md) zum Ende der Klingelzeit, der die Sperre des Chats nimmt und den Anruf beendet, wenn er noch klingelt, sodass ihn auch mehrere API-Instanzen genau einmal beenden; der Sweep beendet Anrufe, deren Job verloren ging. Beides sind Zeilen im Chat in der Sprache des Lesers und lassen sich weder bearbeiten noch löschen.
- **Der Anrufer erfährt es.** Nimmt niemand ab, zeigt das Fenster des Anrufers *Ada nimmt nicht ab* (in einer Gruppe: *Niemand hat abgenommen*), *Ada hat abgelehnt* in dem Moment, in dem sie ablehnt, oder *Ada ist beschäftigt*, wenn ihr Status nicht gestört werden möchte, dazu einen kurzen fallenden Ton, *Nachricht schreiben* (öffnet den Chat) und *Erneut anrufen*.
- **Ein anderes Fenster.** Wer demselben Anruf in einem zweiten Fenster beitritt, nimmt den Anruf dorthin mit (LiveKit lässt eine Verbindung je Person bestehen); das erste Fenster sagt *Der Anruf läuft in einem anderen Fenster weiter.* Jedes andere Fenster (auch ein neu geladenes) zeigt *Hierher holen* statt *Beitreten*, solange der Benutzer im Anruf ist.

![Ein Gruppenanruf zu dritt im Fenster der Chat-App, vergrößert](../assets/screenshots/chat-call-app-dark.webp){ .shot }

![Ein Gruppenanruf zu dritt auf der Chatseite](../assets/screenshots/chat-call-group-light.webp){ .shot }

![Ein Mini-Chat mit dem laufenden Anruf und seinem Beitreten-Knopf](../assets/screenshots/chat-call-mini-dark.webp){ .shot }

![Ein Gruppenanruf, den niemand angenommen hat: Der Anrufer erfährt es, mit Nachricht schreiben und Erneut anrufen](../assets/screenshots/chat-call-outcome-light.webp){ .shot }

Anrufe brauchen die Berechtigung `Chat.Calls` (*Anrufe in Chats starten und ihnen beitreten*, schließt `Chat.Use` ein) und die Einstellung `Chat.CallsEnabled` (*Anrufe in Chats*, standardmäßig an, Global und Mandant). Verlassen und Ablehnen brauchen nur `Chat.Use`. Ohne konfiguriertes LiveKit (oder mit ausgeschalteter Einstellung) erscheinen die Schaltflächen nicht und der Server antwortet `403` (`chat.calls_off`). Wird die Einstellung ausgeschaltet, startet und betritt niemand mehr einen Anruf; laufende Anrufe gehen weiter, bis ihre Personen gehen. Wer verlässt, ablehnt oder aus dem Chat (oder aus der Gruppe eines Gruppenchats) entfernt wird, wird sofort vom Raum in LiveKit getrennt, und der Raum schließt mit dem Ende des Anrufs: Ein Zugangstoken gilt 5 Minuten (`TokenLifetime`), und LiveKit erneuert es, solange sein Benutzer verbunden ist; einen Aufenthalt beendet daher nur der Server.

### LiveKit betreiben

Die Medien laufen über [LiveKit](https://github.com/livekit/livekit), den Open-Source-Medienserver (Apache-2.0), den die App selbst betreibt; nichts läuft über einen kostenpflichtigen Dienst. Browser verbinden sich dorthin mit einem kurzlebigen Zugriffstoken, das die API an Mitglieder ausgibt (signiert mit dem API-Secret, Raum `chat-{conversationId:N}`, Identität = Benutzer-ID, Name = Anzeigename, darf senden und empfangen). API-Key und -Secret verlassen den Server nie.

Mit Aspire erledigt `UseChatCalls()` alles (die Option `calls` der Vorlage, mit `chat` standardmäßig an):

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.UseChatCalls();
});
```

| Wo | LiveKit-Server | Key und Secret |
|---|---|---|
| `coworkee run` | Container `livekit` (`livekit/livekit-server --dev`), Signalisierung hinter Aspires Proxy, Medien auf den festen Ports **7881/tcp und 7882/udp** (müssen frei sein: eine App mit Anrufen je Rechner zur selben Zeit) | `devkey` / `secret` von `--dev`, nur lokal |
| `coworkee deploy azure` | Azure Container Instance `livekit` in der Ressourcengruppe der App: öffentliche IP mit dem DNS-Namen `livekit-<hash>.<region>.azurecontainer.io`, LiveKit mit **7882/udp** und **7881/tcp** für die Medien und TURN auf **3478/udp** und über TLS auf **443**, [Caddy](https://caddyserver.com/) auf 80/443 mit einem Let's-Encrypt-Zertifikat (ZeroSSL als Ausweichweg) für `wss://` und TURN | Parameter `<app>-livekit-key` und `<app>-livekit-secret`, vom Deployment erzeugt und mit seinen übrigen Secrets aufbewahrt; die API bekommt sie als Container-App-Secrets, der Container als sichere Werte |
| `coworkee deploy compose` | Container `livekit` mit der öffentlichen IP des Hosts (per STUN ermittelt): Signalisierung auf `127.0.0.1:8105` für deinen TLS-Proxy, **7881/tcp** und **7882/udp** am Host veröffentlicht | in die `.env` erzeugt (`<APP>_LIVEKIT_KEY`, `<APP>_LIVEKIT_SECRET`); `<APP>_LIVEKIT_URL` ist die öffentliche `wss://`-Adresse, die dein Proxy bedient |
| Kubernetes | keiner (UDP-Host-Ports je Knoten): einen eigenen Server über die Parameter unten nutzen | |

Jeder Dienst mit Coworkee.Chat bekommt `Coworkee:Chat:Calls:Url`, `ApiKey` und `ApiSecret`; in einem Deployment erlaubt die Content-Security-Policy des Web-Hosts dem Browser die Verbindung zu dieser Adresse (`wss://` und, für die Prüfung von livekit-client nach einer fehlgeschlagenen Verbindung, denselben Host über `https://`).

Warum eine Container Instance auf Azure: Azure Container Apps haben kein UDP, und Verkehr von außen auf anderen TCP-Ports als 80/443 nur mit einem virtuellen Netzwerk, das eine bestehende Umgebung nachträglich nicht bekommen kann. Die Container Instance hat eine öffentliche IP mit UDP; Anrufe bekommen so die volle Qualität von WebRTC über UDP und weichen in Netzen, die UDP sperren, auf TCP 7881 aus. Netze, die nichts außer 443 (oder dem TURN-Port 3478) hinauslassen, bekommen die Medien über den eingebauten TURN-Server von LiveKit: livekit-client erhält die TURN-Adressen mit dem Raum und nutzt sie von selbst, wenn die direkten Wege scheitern. Port 443 bedient beides: Caddy beendet TLS und unterscheidet TURN (seine Nachrichten beginnen mit dem Byte 0 oder 1) von HTTP (ein Großbuchstabe), reicht TURN mit dem PROXY-Protokoll an LiveKit weiter, damit LiveKit die Adresse des Clients sieht, und die Signalisierung wie bisher. Der TURN-Server leitet über die interne IP der Instanz an die SFU weiter (LiveKit gibt sie mit an und lässt TURN genau diese eine private Adresse erreichen); die Azure-Host-Adresse `168.63.129.16` wird als Gegenstelle abgewiesen. Kein zusätzlicher Container, keine zusätzlichen Kosten. LiveKit gibt die IP an, auf die sein DNS-Name zeigt, bei jedem Start neu nachgeschlagen: STUN würde die ausgehende IP der Instanz liefern, nicht die, auf der sie Anrufe annimmt. Sie kostet, was eine Container Instance mit 1,5 vCPU und 1,5 GB kostet, solange sie läuft (sie läuft dauernd). Ihr Zertifikat wird beim ersten Start ausgestellt (es dauert eine Minute, bis `wss://` antwortet) und von Caddy erneuert, der es auf einer Azure-Files-Freigabe hält (`caddy` in einem Speicherkonto `livekit<hash>` derselben Ressourcengruppe, wenige Cent im Monat): Ein Neustart nimmt es von dort. Die Freigabe wird mit dem Kontoschlüssel eingehängt; eine Richtlinie, die Shared-Key-Zugriff auf Speicherkonten verbietet, blockiert das Deployment daher.

#### Ein anderer LiveKit-Server

Jeder LiveKit-Server funktioniert, auch einer auf einem eigenen Rechner. Gib dem App-Host seine Adresse, Key und Secret als Parameter; die App startet dann kein eigenes LiveKit:

```bash
dotnet user-secrets set "Parameters:myapp-chat-calls-url" "wss://livekit.example.com" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:myapp-chat-calls-key" "APIxxxxxxxx" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:myapp-chat-calls-secret" "<mindestens 32 Zeichen>" --project src/MyApp.AppHost
```

Ohne Aspire setze die Optionen und erlaube die Adresse in der Content-Security-Policy des Web-Hosts:

```json
{
  "Coworkee": {
    "Chat": {
      "Calls": {
        "Url": "wss://livekit.example.com",
        "ApiKey": "APIxxxxxxxx",
        "ApiSecret": "<mindestens 32 Zeichen>",
        "TokenLifetime": "00:05:00",
        "JoinGrace": "00:00:45"
      }
    },
    "Bff": { "SecurityHeaders": { "Sources": { "connect-src": [ "wss://livekit.example.com" ] } } }
  }
}
```

Ein LiveKit-Server auf einer VM mit Docker Compose, mit Caddy für die Zertifikate und dem eingebauten TURN von LiveKit über TLS (Port 5349) für Netze, die UDP und andere Ports sperren. Richte zwei DNS-Namen auf die VM (`livekit.example.com`, `turn.example.com`) und öffne 80/tcp, 443/tcp, 5349/tcp, 7881/tcp, 7882/udp und 3478/udp:

```yaml
# docker-compose.yml
services:
  caddy:
    image: caddy:2
    network_mode: host
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy-data:/data
  livekit:
    image: livekit/livekit-server:v1.13
    command: --config /etc/livekit.yaml
    network_mode: host
    volumes:
      - ./livekit.yaml:/etc/livekit.yaml:ro
      - caddy-data:/certs:ro
volumes:
  caddy-data:
```

```text
# Caddyfile: wss://livekit.example.com zu LiveKit; der zweite Name nur für das Zertifikat des TURN-Servers
livekit.example.com {
    reverse_proxy 127.0.0.1:7880
}
turn.example.com {
    respond 404
}
```

```yaml
# livekit.yaml
port: 7880
bind_addresses: ["127.0.0.1"]
rtc:
  tcp_port: 7881
  udp_port: 7882
  use_external_ip: true
turn:
  enabled: true
  domain: turn.example.com
  tls_port: 5349
  udp_port: 3478
  cert_file: /certs/caddy/certificates/acme-v02.api.letsencrypt.org-directory/turn.example.com/turn.example.com.crt
  key_file: /certs/caddy/certificates/acme-v02.api.letsencrypt.org-directory/turn.example.com/turn.example.com.key
keys:
  APIxxxxxxxx: <mindestens 32 Zeichen>
```

Starte zuerst Caddy (`docker compose up -d caddy`), damit das Zertifikat existiert, dann LiveKit. LiveKit liest das TURN-Zertifikat beim Start: Starte es neu, nachdem Caddy es erneuert hat (alle 60 Tage, z. B. monatlich `docker compose restart livekit`). Ohne TURN entfallen die `turn`-Blöcke; Anrufe funktionieren dann überall, wo UDP 7882 oder TCP 7881 offen ist. Die [Self-Hosting-Anleitung](https://docs.livekit.io/home/self-hosting/deployment/) von LiveKit hat weitere Varianten.

### Wie der Zustand geführt wird

Die API führt jeden Anruf (`cw.ChatCalls`, `cw.ChatCallParticipants`): wer ihn gestartet hat, wer darin ist, wer abgelehnt hat, wann er begann, angenommen wurde und endete. Ein eindeutiger Index (ein laufender Anruf je Chat) und eine verteilte Sperre verhindern, dass zwei Starts zwei Anrufe öffnen. Die Browser melden, was sie tun (beitreten, verlassen, ablehnen), und ein Job (`coworkee-chat-call-sweep`, jede Minute) vergleicht jeden laufenden Anruf mit den Personen, die LiveKit in seinem Raum hat: Wer gegangen ist, ohne es zu sagen (ein geschlossener Tab, eine verlorene Verbindung), gilt nach `JoinGrace` als gegangen, wer kein Mitglied mehr ist, geht, wer im Raum ist, ohne nach der API im Anruf zu sein (verlassen, abgelehnt, entfernt, ein Token von anderswo), wird getrennt und nie wieder aufgenommen (eine neu geladene Seite tritt über die Beitrittsanfrage wieder bei), und ein Anruf ohne Personen endet mit seiner Nachricht. Bis zu 8 Räume werden gleichzeitig gelesen, jeder unter der Sperre seines Chats, 5 Sekunden je Anfrage. Die Webhooks von LiveKit werden nicht genutzt: Sie brauchen eine Adresse der API, die LiveKit erreicht, und einen Webhook-Eintrag in der Konfiguration des LiveKit-Servers je Umgebung, die ein lokaler Lauf und kurzlebige Deployments je Branch nicht haben; der Abgleich funktioniert überall gleich. Ist LiveKit nicht erreichbar, schreibt der Job eine Warnung ins Log und lässt den Anruf, wie er ist.

Jede Änderung eines Anrufs geht als `chat.call` (`ChatCallDto`) an alle Mitglieder des Chats, sodass Listen, Köpfe und Klingeln in jedem Tab sofort folgen.

### Eigene Layouts

`CoworkeeLayout` zeigt Klingeln und Bühne. Ein eigenes Layout fügt sie einmal hinzu:

```razor
<ChatCallHost />
```

`ChatCallButton` (`Chat`, `Compact`) ist die Schaltfläche im Kopf des Chats; `ChatCalls` (scoped) hält den Anruf des Fensters (`Active`, `Media`, `Ringing`, `Outcome` (warum der eigene Anruf unbeantwortet endete, angezeigt von `ChatCallHost`), `Changed`, `JoinAsync`, `LeaveAsync`, `DeclineAsync`, `DismissOutcome`). Der LiveKit-Client (`livekit-client` 2.x, Apache-2.0) liegt in `Coworkee.Client.Blazor` unter `_content/Coworkee.Client.Blazor/lib/livekit-client/` und wird erst geladen, wenn ein Anruf beginnt; kein CDN.

## Einstellungen und Erweiterungen

| Einstellung | |
|---|---|
| `Chat.MaxAttachmentMb` | größte Datei in MB, Standard 25 (Global, für den Client sichtbar, der vor dem Upload prüft) |
| `Chat.CallsEnabled` | *Anrufe in Chats*, standardmäßig an (Global und Mandant); Anrufe brauchen außerdem einen LiveKit-Server (siehe [Anrufe](#anrufe)) |
| `Chat.PeopleOfMyGroupsOnly` | *Nur mit Personen meiner Gruppen chatten*: wer gefunden und hinzugefügt werden kann (siehe [Personen finden](#personen-finden)), standardmäßig aus (Global und Mandant) |
| `Coworkee:Chat:Calls:RingTimeout` | Konfiguration: wie lange ein Anruf klingelt, bevor er als verpasst endet, Standard `00:00:45` |
| `Coworkee:Chat:UnsentAttachmentLifetime` | Konfiguration: wie lange eine hochgeladene Datei auf ihre Nachricht wartet, Standard `1.00:00:00` |

| Grenze | |
|---|---|
| Text einer Nachricht | 4.000 Zeichen (Klartext), 16.000 als HTML |
| Dateien pro Nachricht | 10 |
| Name einer Gruppe oder Datei | 200 Zeichen |
| Personen in einem freien Gruppenchat | 100 |
| Nachrichten pro Seite | 50 |
| Personen, Gruppen und Mitglieder pro Seite | 50 (höchstens 200 mit `take`) |

Jede Datei geht zuerst durch den [Virenscan](storage.md#virenscan) (`IVirusScanner`); ein Fund lehnt sie mit seinem Namen ab. Andere Prüfungen klinken sich als `IChatAttachmentScanner` ein; sagt ein Scanner nein, wird der Upload abgelehnt:

```csharp
services.AddScoped<IChatAttachmentScanner, NoExecutablesScanner>();
```

## API

| Endpunkt | |
|---|---|
| `GET /api/v1/chat/chats` | die Chats des Benutzers, neueste zuerst, mit Mitgliedern (nicht bei Chats von Gruppen), Mitgliederzahl, letzter Nachricht und Zahl ungelesener |
| `POST /api/v1/chat/chats` | legt einen freien Gruppenchat an `{ "name", "memberIds" }` (`Chat.Groups.Create`) |
| `POST /api/v1/chat/chats/direct/{userId}` | öffnet den Direkt-Chat mit einer Person (beim ersten Mal angelegt) |
| `GET /api/v1/chat/groups?search=&skip=&take=` | die Gruppen des Benutzers, deren Chat er öffnen darf, nach Namen, mit der Id des Chats, sobald es ihn gibt |
| `POST /api/v1/chat/chats/group/{groupId}` | öffnet den Chat einer Gruppe des Benutzers (beim ersten Mal angelegt) |
| `GET /api/v1/chat/chats/{id}` | ein Chat |
| `GET /api/v1/chat/chats/{id}/members?search=&skip=&take=` | die Personen eines Chats nach Namen, seitenweise |
| `PUT /api/v1/chat/chats/{id}/name` | benennt einen freien Gruppenchat um (Admins) |
| `POST /api/v1/chat/chats/{id}/members` · `DELETE …/members/{userId}` | Personen hinzufügen (Admins) · entfernen (Admins) oder austreten |
| `PUT /api/v1/chat/chats/{id}/members/{userId}/owner` | zum Admin machen oder zurücknehmen `{ "isOwner" }` (Admins) |
| `GET /api/v1/chat/chats/{id}/messages?before=&search=` | 50 Nachrichten, neueste zuletzt |
| `POST /api/v1/chat/chats/{id}/messages` | sendet `{ "html", "replyToId", "attachmentIds" }` |
| `POST /api/v1/chat/chats/{id}/attachments?name=` | lädt eine Datei hoch (Body = Datei, `Content-Type` = ihr Typ), danach ihre Id mitsenden |
| `POST /api/v1/chat/chats/{id}/read` · `…/typing` | als gelesen markieren · den anderen zeigen, dass du schreibst |
| `POST /api/v1/chat/chats/{id}/hide` | nimmt einen Direkt-Chat oder den Chat einer Gruppe aus der eigenen Liste (siehe [Chats ausblenden und verlassen](#chats-ausblenden-und-verlassen)); ein freier Gruppenchat antwortet `400` (`chat.leave_instead`) |
| `GET` · `PUT` · `DELETE /api/v1/chat/messages/{id}` | lesen (für den Leser gerendert) · bearbeiten · löschen |
| `POST /api/v1/chat/messages/{id}/reactions` | `{ "emoji" }` hinzufügen oder zurücknehmen |
| `GET /api/v1/chat/attachments/{id}?download=` | eine Datei, nur für Mitglieder |
| `GET /api/v1/chat/attachments/{id}/thumbnail` | das kleine WebP eines Bildes (`hasThumbnail` des Anhangs), nur für Mitglieder |
| `GET /api/v1/chat/calls/status` | `{ "available" }`: LiveKit konfiguriert, die Einstellung an und der Benutzer hat `Chat.Calls` |
| `POST /api/v1/chat/chats/{id}/call` | den Anruf des Chats starten oder ihm beitreten `{ "video" }` (`Chat.Calls`): `{ "url", "token", "room", "call" }`; `404` für Nichtmitglieder, `409` (`chat.call_busy`), solange ein anderer Start den Chat hält |
| `POST /api/v1/chat/chats/{id}/call/leave` · `…/call/decline` | den Anruf verlassen · sein Klingeln ablehnen (`Chat.Use`) |
| `GET /api/v1/chat/unread-count` | ungelesene Nachrichten aller Chats |
| `GET /api/v1/chat/contacts?search=&skip=&take=` | Personen zum Chatten, eine Seite (Standard 50): zuerst die mit Direkt-Chat, dann nach Namen |
| `GET /api/v1/chat/people?search=&take=` | Personen zum Erwähnen unter denselben Personen, beste Treffer zuerst (Standard 8, höchstens 50); ohne `search` wie `contacts` |
| `GET`/`POST /api/v1/chat/conversations/{userId}`, `POST …/{userId}/read` | die Klartext-API des Direkt-Chats pro Person (AirWorks-Chat-App, Assistent) |

`ChatMessageDto.Html` ist sicheres HTML zum Anzeigen; `Text` ist Klartext (Datensatz-Erwähnungen nur als `#`) für Vorschauen, Benachrichtigungen und die Suche. Der Assistent kann Chats auflisten, Nachrichten lesen und senden ([KI-Werkzeuge](ai.md)). `ChatConversationDto.OwnsGroup` sagt, ob der Leser die Gruppe beim Chat einer Gruppe besitzt (und dort Antworten des Assistenten löschen darf); gesetzt nur in dem, was er selbst lädt, `chat.conversation` an alle Mitglieder trägt `false`.

## Live-Ereignisse

| Typ auf `user:{id}` | Inhalt |
|---|---|
| `chat.message` | `ChatMessageDto`: neu, bearbeitet, gelöscht oder mit Reaktion. Datensätze sind darin nicht aufgelöst (`HasEntityMentions`): lade die Nachricht, um sie mit den Rechten des Lesers zu sehen. |
| `chat.read` | `ChatReadDto` mit `ConversationId`; im Chat einer Gruppe nur an die eigenen Tabs des Lesers |
| `chat.typing` | `ChatTypingDto` |
| `chat.conversation` | `ChatConversationDto` nach Änderungen an Name, Mitgliedern oder Admins, wenn der Chat einer Gruppe zum ersten Mal geöffnet wird, und nur an den Benutzer, wenn er einen ausgeblendeten Chat wieder öffnet |
| `chat.hidden` | `ChatHiddenDto` nur an den Benutzer, wenn er einen Chat ausgeblendet hat: seine anderen Tabs entfernen ihn. Nachrichten eines ausgeblendeten Chats gehen nicht an ihn, bis er zurück ist. |
| `chat.call` | `ChatCallDto`, wenn ein Anruf beginnt, jemand beitritt, geht oder ablehnt, und wenn er endet (`EndedAt`); `ChatConversationDto.Call` ist der laufende Anruf, `LastCall` der zuletzt beendete, `ChatMessageDto.Call` kennzeichnet die Nachricht eines Anrufs |
| `chat.ai` | `ChatAiStateDto`, während der Assistent eine `@AI`-Frage beantwortet (`ReplyToId` = die Frage, `Text` = die Antwort bis jetzt, `Done`); seine Antwort kommt dann als `chat.message` von `ChatAi.UserId` |

Jedes Ereignis geht an das Topic jedes Mitglieds, auch im Chat einer Gruppe mit tausenden Mitgliedern. Chatseite und Zähler zählen neue Nachrichten selbst hoch, statt für jede Nachricht den Server zu fragen.

```csharp
await realtime.SubscribeAsync(RealtimeTopics.User(me), envelope =>
{
    if (envelope.Type == ChatEvents.Message) { /* envelope.Payload ist ein ChatMessageDto */ }
});
```

## Personenbezogene Daten

Der Export personenbezogener Daten hat einen Abschnitt `chat`: `messages` (was der Benutzer irgendwo gesendet und in Direkt-Chats empfangen hat), `memberships`, `reactions` und die hochgeladenen `attachments` (aufgelistet, ohne Inhalt). Das Löschen des Benutzers entfernt diese Nachrichten samt Dateien, seine Reaktionen und Mitgliedschaften; Gruppen-Chats, die er angelegt hat, bleiben für die anderen. Der Abschnitt `calls` listet die Anrufe, in denen er war; das Löschen entfernt seinen Teil an Anrufen und die Anrufe seiner Direkt-Chats, Anrufe, die er anderswo gestartet hat, behalten einen Platzhalter als Starter.

## Aktualisieren

Seit dem Benutzerstatus (Klingelzeit): Apps mit Chat fügen zusammen mit `cw.UserStatuses` eine Migration für die Spalte `cw.ChatCallParticipants.Busy` hinzu (`coworkee migrations add UserStatus`, siehe [Benutzerstatus](user-status.md#aktualisieren)). `ChatCallDto` hat `Busy` und `Answered`, `ChatCallStatusDto` hat `RingTimeout`: OpenAPI-Snapshots und SDKs neu erzeugen.

Seit 0.1.37 (Anrufe): Apps mit Chat fügen eine Migration für `cw.ChatCalls`, `cw.ChatCallParticipants` und die Spalte `cw.ChatMessages.CallId` hinzu (`coworkee migrations add ChatCalls`). Anrufe brauchen `options.UseChatCalls()` im App-Host (der eigene LiveKit-Server der App; oder `Coworkee:Chat:Calls` für einen anderen) und `Chat.Calls` für die Rollen, die anrufen; ohne beides ändert sich nichts. `ChatConversationDto` und `ChatMessageDto` haben neue Member: OpenAPI-Snapshots und SDKs neu erzeugen.

Seit 0.1.31 (Chats ausblenden): Apps mit Chat fügen eine Migration für die Spalte `cw.ChatMembers.HiddenAt` hinzu (`coworkee migrations add ChatHidden`); ausgeblendet ist vorher nichts. Eigene Implementierungen von `IChatApi` ergänzen `FindPeopleAsync` und `HideAsync`.

Seit 0.1.25 (Gruppenchats): Apps mit Chat brauchen eine Migration für die Spalte `cw.ChatConversations.GroupId` (`coworkee migrations add ChatGroups`). Freie Gruppenchats anlegen braucht `Chat.Groups.Create`: Gib es den Rollen, die `Chat.Use` hatten und weiter Gruppen anlegen sollen (das `DemoSeed` der Vorlage tut es). Nur Admins eines freien Gruppenchats benennen ihn jetzt um und fügen Personen hinzu (vorher jedes Mitglied); bestehende Chats behalten ihren Ersteller als Admin. `GET /api/v1/chat/contacts` liefert eine Seite (50) statt aller; `IChatApi.GetContactsAsync` nimmt `search`, `skip` und `take`, und `IChatApi` hat neue Member (eigene Implementierungen ergänzen sie).

Seit den Vorschaubildern brauchen Apps eine Migration für die Spalte `cw.ChatAttachments.ThumbnailKey`; vorher gesendete Bilder zeigen in der Liste weiter die ganze Datei.

Apps brauchen eine Migration (`cw.ChatConversations`, `cw.ChatMembers`, `cw.ChatReactions`, `cw.ChatAttachments`, neue Spalten von `cw.ChatMessages`). Direktnachrichten von vorher wandern beim nächsten Start in Unterhaltungen (`ChatLegacyMessages`); was der Empfänger gelesen hatte, bleibt gelesen.
