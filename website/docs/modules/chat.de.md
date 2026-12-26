# Chat

`Coworkee.Chat` ergänzt Direkt- und Gruppenchats zwischen den Personen eines Mandanten. Nachrichten lassen sich formatieren, beantworten, bearbeiten und löschen, sie können Personen und Datensätze erwähnen und Dateien und Bilder enthalten. Dazu gibt es Reaktionen und Lesebestätigungen, und die Mitglieder sehen, wer gerade schreibt. Alles erreicht die Mitglieder über den [Realtime-Hub](realtime.md) auf ihrem Topic `user:{id}`, jeder offene Tab aktualisiert sich also sofort.

![Chat-Seite](../assets/screenshots/chat-light.webp){ .shot }

```csharp
[DependsOn(typeof(CoworkeeChatModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Das Modul hängt von den Modulen Identity, Realtime, Storage und Hintergrundjobs ab. Dateien landen im [Blob-Speicher](storage.md), und ein Job löscht Dateien, die nie gesendet wurden. Hat die App das Benachrichtigungsmodul, lösen Erwähnungen Benachrichtigungen aus (siehe [Realtime und Benachrichtigungen](realtime.md#benachrichtigungen)). Das Template fügt den Chat mit der Option `chat` hinzu (standardmäßig an).

Zum Chatten brauchen Benutzer die Berechtigung `Chat.Use` (*Mit Personen des Mandanten chatten*). Mit ihr erscheint die Seite *Chat* in der Navigation (`/chat`; `?c={id}` öffnet einen Chat). Im Layout der Bibliothek füllt die Seite das Fenster unter ihrem Kopf, in einem eigenen Layout 75 % des Fensters; siehe [Panels, Fenster und die Chat-App](#panels-fenster-und-die-chat-app). Freie Gruppenchats anzulegen erfordert `Chat.Groups.Create` (*Gruppenchats erstellen*, schließt `Chat.Use` ein). Für die Chats der eigenen Gruppen genügt `Chat.Use`. Auch die [globale Suche](../web/global-search.md) findet Chats (Provider `chats`).

Einen Chat können nur seine Mitglieder lesen. Keine Berechtigung, auch nicht die eines Administrators, öffnet die Nachrichten anderer.

## Panels, Fenster und die Chat-App

![Chatseite mit zwei Chats nebeneinander](../assets/screenshots/chat-panels-light.webp){ .shot }

Auf breiten Bildschirmen (ab dem Breakpoint `md`, 960 px) ist die Chatseite ein [`MudExDockLayout`](https://www.mudex.org/) von MudBlazor.Extensions: Die Liste und jeder offene Chat sind Panels.

- Wählst du in der Liste einen Chat, öffnet er sich als Reiter neben dem im Vordergrund; ist er schon offen, kommt er nach vorn. Zieh einen Reiter an den Rand eines anderen Panels, um Chats nebeneinander zu zeigen, ändere die Größe der Panels an ihren Rändern und schließe einen Chat mit dem Kreuz an seinem Reiter. Die Liste lässt sich nicht schließen. Sie ist anfangs 340 px breit und überlässt den Rest den Chats. Schmale Panels blenden im Kopf die Avatare und die Anzahl der Mitglieder aus, behalten aber seine Schaltflächen.
- Ein Chat in einem Reiter im Hintergrund markiert nichts als gelesen. Seine Nachrichten bleiben ungelesen, bis er nach vorn kommt, und der Reiter zeigt ihre Zahl (*Bob (2)*).
- *In eigenem Fenster öffnen* im Kopf eines Chats verschiebt ihn aus dem Dock in ein eigenes Browserfenster. Dieses Fenster zeigt nur diesen Chat (`/chat/app?c={id}&solo=1`); öffnest du denselben Chat noch einmal, kommt sein Fenster nach vorn. *Den Chat in einem eigenen Fenster öffnen* über der Liste öffnet dort den ganzen Chat (`/chat/app`). Blendest du den Chat aus oder verlässt ihn, schließt sich sein Fenster.
- Die Anordnung übersteht ein Neuladen: die offenen Chats, ob sie nebeneinander oder als Reiter liegen, die Größen und der Reiter im Vordergrund. Sie wird pro Benutzer und Browser gespeichert (`localStorage`), getrennt für die Seite und für `/chat/app`. Ein Chat, den der Benutzer nicht mehr sehen kann (ausgeblendet, verlassen oder daraus entfernt), wird ohne Meldung weggelassen. Der Chat in der Adresse (`?c=`) kommt nach vorn. Wer den letzten Chat schließt, verwirft die Anordnung.
- Auf Smartphones zeigt die Seite entweder die Liste oder einen Chat mit Zurück-Pfeil.

Die Fenster sind eigene Seiten der App und keine abgelösten Teile der Chatseite. Jedes meldet sich mit demselben Cookie an, hat eine eigene Realtime-Verbindung und bekommt jede Nachricht, Lesebestätigung und Änderung live, auch wenn das Fenster, das es geöffnet hat, inzwischen woanders ist oder geschlossen wurde. Dialoge, Menüs und die Erwähnungsliste öffnen sich im Fenster selbst. Blockiert der Browser Pop-ups, erscheint *Das Fenster konnte nicht geöffnet werden. Erlaube Pop-ups für diese Seite.*

Eine neue Nachricht zeigt nur dann eine Snackbar, wenn der Benutzer den Chat nicht ohnehin vor sich hat. Dafür teilen sich die Fenster eines Benutzers im selben Browser über einen `BroadcastChannel` pro Benutzer mit, welche Chats sie zeigen. Es zählen die Panels im Vordergrund, die offenen Mini-Chats, ein Chat im eigenen Fenster und die Chat-App, und zwar nur, solange das Fenster sichtbar ist. Ein minimiertes Fenster oder ein Tab im Hintergrund zählt nicht, und ein Fenster, das geschlossen wird, meldet sich ab. Ist ein Chat in einem eigenen Fenster neben der App offen, zeigt die App also keine Snackbars für ihn.

![Der Chat für sich, als App installiert](../assets/screenshots/chat-app-dark.webp){ .shot }

### Der Chat als eigene App

`/chat/app` (Seitenschlüssel `chat-app` der Bibliothek) zeigt nur den Chat und füllt das Fenster: ohne App-Leiste, Navigation, Fußzeile, Mini-Chats und Assistent.

Seine Seiten verlinken ein eigenes Web-Manifest, `/bff/pwa/chat.webmanifest`. Es setzt Id, `start_url` und `scope` auf `/chat/app`, den Namen auf *{App} Chat* und den Kurznamen auf *Chat*; das Icon von `/bff/pwa/chat-icon` ist eine Sprechblase in der Farbe der App-Leiste. Deshalb können Chrome und Edge den Chat als zweite App neben der App selbst installieren. Nimm dafür das Installieren-Symbol in der Adressleiste auf `/chat/app` oder *Den Chat als App installieren* über der Liste, sobald der Browser es anbietet. Der installierte Chat hat ein eigenes Fenster, ein eigenes Taskleisten-Symbol und einen Startmenü-Eintrag und öffnet direkt den Chat.

Die Installation setzt die [installierbare App](../ui/phones-and-pwa.md#installierbare-app) voraus (`CoworkeePwa` in `App.razor`, Template-Option `pwa`). Ohne sie funktioniert `/chat/app` im Browser, lässt sich aber nicht installieren. Schaltest du die Seite ab (`Pages.Disable("chat-app")`), verschwinden auch die Fenster-Schaltflächen der Chatseite und der Mini-Chats.

## Personen finden

*Chatten mit…*, *Neue Gruppe*, *Personen hinzufügen* und `@name` in der Befehlspalette suchen alle auf dem Server, seitenweise. Zuerst kommen Personen mit Direkt-Chat (neueste zuerst), dann die übrigen nach Namen. Die Suche umfasst Vorname, Nachname und E-Mail und läuft beim Tippen, jeweils nach 300 ms Pause. Die Auswahl lädt nie den ganzen Mandanten und bleibt so auch bei zehntausenden Personen schnell. *Mehr anzeigen* lädt die nächste Seite, lange Listen werden virtualisiert.

In einem Chat schlägt `@` seine **Mitglieder** außer dem Schreibenden vor, gesucht nach Namen (`GET /api/v1/chat/chats/{id}/members`). Denn nur sie können die Nachricht lesen und werden über die Erwähnung benachrichtigt.

Ohne Chat (`ChatMentionSource` ohne einen) sucht `@` unter denselben Personen wie die Auswahl, acht auf einmal und beste Treffer zuerst (`GET /api/v1/chat/people`):

1. Vor- und Nachnamen, die mit dem ersten Wort beginnen,
2. Namen, die es enthalten,
3. Treffer nur über die E-Mail.

So drängt ein Chatpartner, dessen E-Mail das Wort nur enthält (etwa die Firmendomain), die gemeinte Person nie aus der Liste. Jedes Wort muss passen, `@anna sm` grenzt also über Vor- und Nachnamen ein.

Der Editor wartet zwischen den Tasten eine Pause von 150 ms ab, und die Ergebnisse einer neueren Suche ersetzen die älterer, die noch laufen. Bei TipTap beendet ein Leerzeichen die Erwähnung; such dort also entweder nach dem Vor- oder dem Nachnamen. Quill nimmt auch Leerzeichen an.

Wer gefunden wird:

- Standardmäßig alle, die im Mandanten aktiv sind.
- Mit der Einstellung *Nur mit Personen meiner Gruppen chatten* (`Chat.PeopleOfMyGroupsOnly`, global oder pro Mandant, standardmäßig aus) nur Personen, die mit dem Benutzer eine Gruppe teilen. Das sind die Mitglieder seiner Gruppen und, solange `Groups.MembershipIncludesSubgroups` an ist, der Gruppen darüber und darunter. Die Standardgruppe zählt nicht, weil ihr jeder neue Benutzer beitritt. Wer `Identity.Groups.ScopeAll` hat, findet weiterhin alle. Bestehende Chats bleiben.

## Schreiben

- Das Eingabefeld ist der `RichTextEditor` der Bibliothek mit kurzer Werkzeugleiste: fett, kursiv, durchgestrichen, Code, Zitat, Listen, Link. Er nutzt TipTap oder Quill, je nachdem, was der Admin in der Einstellung *Rich-Text-Editor* gewählt hat (siehe [Mailing](mailing.md#vorlage-bearbeiten)). TipTap versteht beim Tippen auch Markdown-Kürzel (`**fett**`, `*kursiv*`, `- ` Liste, `> ` Zitat, `` ` `` Code).
- **Enter** sendet die Nachricht, **Umschalt+Enter** beginnt eine neue Zeile. Ist eine Erwähnungsliste offen, wählt Enter den Eintrag.
- **`@`** schlägt die Mitglieder des Chats vor. Eine Erwähnung verlinkt auf die Seite der Person (`/people/{id}`, Seitenschlüssel `person`) und zeigt immer ihren aktuellen Namen.
- **`#`** schlägt Datensätze aus der [globalen Suche](../web/global-search.md) vor, aus jedem Provider, den der Schreibende nutzen darf, außer Chats. Die Erwähnung verlinkt auf die Seite des Datensatzes. Leser sehen sie nur, wenn ihre eigene Suche den Datensatz findet; sonst erscheint sie als *#eingeschränkt* mit Schloss, ohne Bezeichnung und Link. Erwähnt eine Nachricht einen Datensatz, den der Schreibende nicht sehen darf, wird sie abgelehnt.
- **Dateien** fügst du über die Büroklammer hinzu, per Drag-and-drop auf das Eingabefeld oder indem du ein Bild einfügst. Uploads zeigen ihren Fortschritt und lassen sich im Datei-Viewer öffnen, sobald sie fertig sind. Bilder erscheinen direkt in der Nachricht als kleines WebP, das der Server erzeugt (`/thumbnail`, höchstens 480 px, aufrecht gedreht), andere Dateien als Chip. Ein Klick öffnet die Datei in `MudExFileDisplay` (siehe [Dateien anzeigen](files.md#dateien-anzeigen)). Nur Mitglieder des Chats können die Dateien laden (`GET /api/v1/chat/attachments/{id}`). Ausgeliefert werden sie wie im Modul Dateien (kein Sniffing, inline in einer Sandbox). Hochgeladene, aber nie gesendete Dateien werden nach `Coworkee:Chat:UnsentAttachmentLifetime` gelöscht (Standard `1.00:00:00`; ein Job prüft stündlich).
- **Antworten**, **reagieren** (👍 ❤️ 😂 🎉 😮 😢; ein Klick auf eine Reaktion fügt die eigene hinzu oder nimmt sie zurück), **bearbeiten** und **löschen** stehen im Menü jeder Nachricht. Nur der Absender kann bearbeiten oder löschen. Eine bearbeitete Nachricht zeigt *bearbeitet*. Eine gelöschte zeigt *Diese Nachricht wurde gelöscht.* und verliert ihre Dateien und Reaktionen.
- Die Häkchen unter deinen eigenen Nachrichten zeigen, wer sie gelesen hat (Namen im Tooltip).
- Die Lupe sucht in einem Chat und findet die Nachrichten, die jedes Wort enthalten.

Der Server bereinigt jede Nachricht. Es bleiben nur Formatierung, Listen, Zitate, Code und Links (`http`, `https`, `mailto`, öffnen sich in einem neuen Tab); Skripte, Styles, Bilder und Event-Attribute werden entfernt. Erwähnungen werden in einer einheitlichen Form gespeichert und für jeden Leser gerendert.

## Gruppenchats

Es gibt zwei Arten von Gruppenchats: freie mit einem Namen und frei gewählten Personen und die Chats der Gruppen, zu denen ein Benutzer gehört. Einen Direkt-Chat gibt es pro Paar genau einmal, und seine zwei Personen ändern sich nie.

### Freie Gruppenchats

*Neue Gruppe* (mit `Chat.Groups.Create`) fragt nach einem Namen und den Personen. Hinzufügen kannst du alle, die du finden kannst, höchstens 100 pro Chat. Der Ersteller ist der erste **Admin**. Admins benennen den Chat um, fügen Personen hinzu, entfernen sie und machen andere zu Admins (*Mitglieder* im Gruppenmenü oder `PUT …/members/{userId}/owner`). Ein Chat hat immer mindestens einen Admin. Jeder kann austreten; tritt der letzte Admin aus, wird Admin, wer am längsten im Chat ist. An den Häkchen sehen die Mitglieder, wer eine Nachricht gelesen hat.

### Chats von Gruppen

*Chat einer Gruppe* führt die Gruppen des Benutzers auf und öffnet den Chat einer davon. Diese Chats werden nicht vorab angelegt: Den Chat einer Gruppe gibt es, sobald ihr erstes Mitglied ihn öffnet. Von da an sehen ihn alle in der Gruppe in ihrer Liste (live).

- **Mitglieder** sind die Mitglieder der Gruppe, bei jeder Anfrage neu gelesen. Wer der Gruppe beitritt, ist im Chat, und wer sie verlässt, ist sofort draußen; das gilt auch bei Importen, beim Verschieben und bei Änderungen an Benutzern. Chatliste und Ungelesen-Zähler laden neu, wenn sich Gruppenmitgliedschaften ändern (Realtime-Topic `tenant:permissions`).
- **Untergruppen** richten sich wie der Datenzugriff nach der Einstellung `Groups.MembershipIncludesSubgroups`. Ist sie an, sind Mitglieder einer Gruppe auch in den Chats all ihrer Untergruppen. Ist sie aus, sind nur direkte Mitglieder im Chat einer Gruppe. Die Standardgruppe hat keinen Chat.
- Der **Name** ist der der Gruppe und ändert sich mit ihm. Den Chat umzubenennen oder Personen hinzuzufügen und zu entfernen geht nicht (`chat.follows_group`); um ihn zu verlassen, verlässt man die Gruppe.
- Tausende Mitglieder sind kein Problem. Beim Chat einer Gruppe ist `ChatConversationDto.Members` leer, und `MemberCount` enthält ihre Zahl; *Mitglieder* lädt sie seitenweise vom Server. Lesebestätigungen werden pro Leser gespeichert, anderen aber nicht gezeigt; das Lesen schickt den anderen Mitgliedern also nichts. Wer den Chat nie geöffnet hat, für den sind alle Nachrichten ungelesen.
- `Identity.Groups.ScopeAll` gilt für Daten, nicht für Chats: Administratoren sehen nur die Chats der Gruppen, in denen sie Mitglied sind.

## Chats ausblenden und verlassen

Das Menü des geöffneten Chats (⋮) hängt von der Art des Chats ab:

- **Chat ausblenden** (Direkt-Chats und Chats von Gruppen) entfernt den Chat aus der eigenen Liste des Benutzers und markiert ihn als gelesen; die anderen behalten ihn.
    - Ein Direkt-Chat kommt mit der nächsten Nachricht zurück, denn dort ist jede Nachricht für den Benutzer bestimmt.
    - Der Chat einer Gruppe kommt zurück, wenn jemand den Benutzer erwähnt. Der Benutzer darf die Gruppe nicht verlassen, und eine lebhafte Gruppe brächte den Chat sonst mit jeder Nachricht zurück. Bis dahin zählen ihre Nachrichten nicht als ungelesen, zeigen keine Snackbar und werden dem Benutzer nicht live geschickt.
    - Beide kommen außerdem zurück, wenn der Benutzer sie wieder öffnet (*Chatten mit…*, *Chat einer Gruppe*) oder darin schreibt. Ein Link (`/chat?c={id}`, eine Benachrichtigung) öffnet einen ausgeblendeten Chat weiterhin, holt ihn aber nicht zurück in die Liste.
- **Gruppe verlassen** (freie Gruppenchats) entfernt den Benutzer aus dem Chat; er sieht dessen Nachrichten dann nicht mehr. Einen freien Gruppenchat kann man nicht ausblenden, weil es keine Auswahl gäbe, in der man ihn wiederfindet.

Ausblenden und Verlassen wirken sofort auch in den anderen Tabs des Benutzers: Der Chat verschwindet aus der Liste, und der geöffnete Chat und sein Mini-Chat schließen sich (`chat.hidden`, siehe [Live-Ereignisse](#live-ereignisse)).

## Mini-Chats

![Mini-Chat-Dock](../assets/screenshots/chat-dock-light.webp){ .shot }

Chats lassen sich auch als Mini-Chats öffnen, bis zu drei gleichzeitig. Sie liegen in einem Dock unten rechts, links neben der Schaltfläche des Assistenten:

- ein Klick auf die Kopfzeile minimiert ein Fenster auf seine Leiste (mit der Zahl neuer Nachrichten), *Im Chat öffnen* holt es auf die Chatseite, und das Kreuz schließt es;
- *In eigenem Fenster öffnen* verschiebt es in ein eigenes Browserfenster (siehe [Panels, Fenster und die Chat-App](#panels-fenster-und-die-chat-app));
- der Browser merkt sich die offenen Fenster pro Benutzer, nach einem Neuladen sind sie also wieder da;
- auf dem Smartphone füllt ein offener Mini-Chat den Bildschirm.

Du kannst einen auf mehreren Wegen öffnen:

- *Als Mini-Chat öffnen* auf der Chatseite
- die Befehlspalette (**Chatten mit…** wählt eine Person; `@name` zeigt passende Personen direkt an)
- ein Klick auf den Avatar einer anderen Person (*Chat* oder *Profil*)
- die Schaltfläche *Chat* auf der Personenseite
- die Snackbar einer neuen Nachricht oder die Benachrichtigung über eine Erwähnung

Gibt es auf dem Bildschirm kein Dock (in einem eigenen Layout), öffnen sie stattdessen die Chatseite.

Mit `ChatDock` (scoped) öffnest du Chats aus deinen eigenen Komponenten, als Mini-Chat oder in einem eigenen Fenster:

```csharp
@inject ChatDock Dock
<MudButton OnClick="() => Dock.OpenWithAsync(customer.ContactUserId)">Chat</MudButton>
<MudButton OnClick="() => Dock.PopOutAsync(chatId)">In eigenem Fenster öffnen</MudButton> @* false: der Browser hat das Fenster blockiert *@
```

## Erwähnungen und Benachrichtigungen

Über eine Erwähnung werden nur **Mitglieder** des Chats benachrichtigt (Typ `chat.mention`, Link `/chat?c={id}`, der den Mini-Chat öffnet). Erwähnst du jemanden außerhalb des Chats, verlinkt die Erwähnung auf die Person, schickt ihr aber nichts, denn sie könnte die Nachricht ohnehin nicht lesen. Neue Nachrichten ohne Erwähnung zeigen eine Snackbar in der App und erzeugen keine dauerhafte Benachrichtigung. Die Snackbar entfällt, wenn der Chat in einem der Fenster des Benutzers zu sehen ist (siehe [Panels, Fenster und die Chat-App](#panels-fenster-und-die-chat-app)).

## Der Assistent im Chat

![Der Assistent antwortet in einem Chat von Personen](../assets/screenshots/chat-ai-mention-light.webp){ .shot }

Ist der [Assistent](ai.md) aktiv, holt `@AI` ihn in jeden Chat. Die Erwähnungsliste zeigt *AI* an erster Stelle (im Quill-Editor mit Funkeln), aber nur denen, die den Assistenten nutzen dürfen (`Ai.Chat`). Bei ihnen zählt `@AI` auch dann, wenn sie es tippen und abschicken, ohne es aus der Liste zu wählen, solange es ein eigenes Wort ist und nicht in Code, Links oder Adressen steht. Bei allen anderen bleibt es Text.

Der Assistent antwortet **im Chat**, als Antwort auf die Frage. Der Absender ist *Assistent*, mit dem Chip *AI* und eigenem Avatar, und alle Mitglieder bekommen die Antwort live in jedem offenen Tab. Während er arbeitet, sehen sie *Denkt nach…* und dann die Antwort, während sie entsteht. Kann er nicht antworten (keine Verbindung, das Modell scheitert, der Fragende hat den Chat verlassen), sagt eine Nachricht mit Warnzeichen, warum.

Der Assistent liest die Frage mit ihren Dateien (siehe [Dateien für die KI](ai.md#dateien-fur-die-ki)) und die letzten 30 Nachrichten davor, höchstens etwa 20.000 Zeichen. Von Dateien in früheren Nachrichten sieht er nur die Namen. Die Antwort ist Markdown, gerendert zum sicheren HTML des Chats: kein rohes HTML, keine Erwähnungen, Links geprüft wie in jeder Nachricht.

Eine Antwort zählt als neue Nachricht wie jede andere, lässt sich aber von niemandem bearbeiten. Löschen darf sie, wer gefragt hat, außerdem die Admins eines freien Gruppenchats und beim Chat einer Gruppe die Besitzer dieser Gruppe; eine eigene Moderationsberechtigung hat der Chat nicht. Alle anderen sehen bei ihr kein *Löschen*, und der Server lehnt ihren Versuch ab (`403`, `chat.not_your_answer`). Admins können so nur Antworten des Assistenten löschen, nie die Nachrichten anderer.

!!! warning "Der Assistent antwortet mit den Berechtigungen der Person, die ihn erwähnt hat"
    Die Antwort läuft als der Benutzer, der `@AI` geschrieben hat, mit seinen Berechtigungen, Gruppen und Datenfiltern, und jedes Mitglied des Chats liest sie. Wer mehr Berechtigungen hat, kann so in einem Gruppenchat Daten zeigen, die andere dort selbst nicht öffnen könnten. Der Assistent ist angewiesen, nur zu teilen, was die Frage braucht; die Verantwortung liegt aber bei der Person, die ihn erwähnt. Frag in Chats mit Personen, die weniger Berechtigungen haben, nur nach dem, was alle sehen dürfen. Im Chat **liest** der Assistent nur (Abfragen und Suchen). Tools, die Daten ändern, hat er dort nicht, weil niemand die Änderung bestätigen könnte; für Änderungen verweist er auf einen eigenen KI-Chat. Seine Tool-Aufrufe stehen unter dem erwähnenden Benutzer im Audit-Log (Kanal `chat`).

Eine neue Nachricht mit der Erwähnung löst eine Antwort aus, ebenso eine Bearbeitung, die `@AI` zu einer Nachricht hinzufügt, die der Assistent noch nicht beantwortet hat. Es gibt **eine Antwort je Nachricht**. Bearbeitest du eine Frage, die schon beantwortet ist, gerade beantwortet wird oder deren Antwort gelöscht wurde, wird nicht erneut gefragt. Der Text `@AI` ohne das Erwähnungselement löst den Assistenten nie aus.

`@AI` zählt gegen das [Ratenlimit](../security/rate-limiting.md) des Assistenten (Richtlinie `ai`, standardmäßig 30 pro Minute je Benutzer), zusammen mit den Fragen im Assistenten-Fenster. Ist es überschritten, wird das Modell nicht gefragt, und die Antwort ist die Warnung *Zu viele Fragen an den Assistenten in kurzer Zeit. Bitte kurz warten und erneut fragen.* Das Limit änderst du auf der Seite *Ratenlimits*, wie jede Regel der Richtlinie.

Kann das Modell keine Bilder lesen, wird die Frage ohne sie noch einmal gestellt. Die Antwort endet dann mit *Das Bild konnte nicht gelesen werden: Das KI-Modell versteht keine Bilder.* (siehe [Dateien für die KI](ai.md#dateien-fur-die-ki)).

Die Antwort läuft im API-Prozess, nachdem die Nachricht gespeichert ist. Dabei hält sie den verteilten Lock (`IDistributedLock`), so bekommt eine Nachricht auch bei mehreren API-Instanzen genau eine Antwort. Bei einem Neustart mittendrin geht die Antwort verloren. Beim nächsten Start sucht die API deshalb nach Erwähnungen der letzten 7 Tage, die keine Antwort haben und die gerade keine andere Instanz beantwortet, und beantwortet sie mit *Antwort abgebrochen, bitte erneut fragen.* Offene Chats laden neu, sobald ihre Verbindung zurück ist, sodass kein Chat dauerhaft *Denkt nach…* zeigt. Warnungen des Assistenten erscheinen in der Sprache des Lesers.

### KI-Chats

![Ein KI-Chat als Panel neben einem Chat von Personen](../assets/screenshots/chat-ai-panel-dark.webp){ .shot }

Die Unterhaltungen des [Assistenten-Fensters](ai.md#das-assistenten-fenster) erscheinen auch in der Chatliste, nach Datum einsortiert und mit dem Chip *AI* gekennzeichnet. Es sind dieselben Unterhaltungen (`AiChatSession`) und keine Kopien: Eine Frage im Fenster erscheint auch hier und umgekehrt.

*Neuer KI-Chat* über der Liste öffnet einen Entwurf. Er ist ein Panel des Docks wie jeder Chat (sein Titel hat ein Funkeln), mit den Tools des Assistenten, Bestätigungen für Änderungen und [Dateien](ai.md#dateien-fur-die-ki). Erst die erste Nachricht legt die Unterhaltung an und bringt sie in die Liste. Sie behält die Id des Entwurfs, das Panel bleibt also, wo es ist. Schließt du den Entwurf vorher, bleibt nichts von ihm übrig; ist er noch offen, holt *Neuer KI-Chat* ihn nach vorn.

Einmal angelegt, verhält sich ein KI-Chat wie die anderen:

- Er hat `?ai={id}` in der Adresse und gehört zur gespeicherten Anordnung.
- Er öffnet sich in einem eigenen Fenster (`/chat/app?ai={id}&solo=1`, ein Fenster je KI-Chat) und verlässt dann das Dock.
- Über sein Menü benennst du ihn um und löschst ihn. Wird er gelöscht, schließt sich sein Fenster. Umbenennen oder Löschen in einem anderen Tab oder Fenster erreicht das Panel sofort.
- Auf dem Smartphone öffnet er sich als Vollbild mit Zurück-Pfeil.

Ohne Assistent (abgeschaltet oder ohne `Ai.Chat`) erscheinen weder die Schaltfläche noch KI-Chats. Die schwebende Schaltfläche des Assistenten wird auf der Chatseite nicht angezeigt, weil sie dort die Schaltfläche zum Senden verdecken würde; `Strg+I` öffnet das Assistenten-Fenster weiterhin.

## Anrufe

In jedem Chat ist ein Audio- oder Videoanruf mit Bildschirmfreigabe möglich. Anrufe laufen über den Open-Source-Medienserver [LiveKit](https://github.com/livekit/livekit), den die App selbst betreibt (siehe [LiveKit betreiben](#livekit-betreiben)). Ein Chat hat immer nur einen Anruf zur selben Zeit, offen für seine Mitglieder. Der Kopf des Chats (Panel, Fenster, eigenes Fenster, installierte App) zeigt *Anruf starten* und *Videoanruf starten*. Während ein Anruf läuft, steht dort stattdessen ein grünes *Beitreten* mit der Zahl der Teilnehmer, und die Chatliste markiert den Chat mit einem Telefon. Mini-Chats zeigen dasselbe als Symbol.

![Ein Videoanruf auf der Chatseite: die Bühne neben dem Chat, das Telefon in der Chatliste](../assets/screenshots/chat-call-light.webp){ .shot }

![Ein eingehender Videoanruf klingelt auf jeder Seite: Ablehnen, Annehmen, Mit Video annehmen](../assets/screenshots/chat-call-ring-dark.webp){ .shot }

![Ein laufender Gruppenanruf: Telefon in der Liste, Beitreten im Kopf des Chats](../assets/screenshots/chat-call-join-light.webp){ .shot }

- **Klingeln.** Ein Anruf in einem Direkt-Chat oder einem freien Gruppenchat klingelt bei den anderen Mitgliedern in jedem offenen Tab. Sie sehen eine Karte mit dem Anrufer, *Ablehnen*, *Annehmen* und *Mit Video annehmen* und hören einen leisen Ton; den erlauben Browser erst, wenn auf der Seite geklickt wurde. Es klingelt `RingTimeout` lang (45 Sekunden). In jedem Tab hört es auf, sobald der Benutzer in einem davon angenommen oder abgelehnt hat, und bei allen, wenn der Anruf endet. Bei Personen, deren [Status](user-status.md#nicht-storen) auf „nicht stören“ steht (*Beschäftigt*), klingelt es nicht. Die Chats von Gruppen klingeln nicht, weil sie Tausende Mitglieder haben können; sie zeigen nur, dass ein Anruf läuft.
- **Der Anruf.** Der Anruf erscheint auf einer dunklen Bühne unten im Fenster. Jede Person hat eine Kachel mit dem Kamerabild oder den Initialen. Die Kachel zeigt auch, wer spricht (ein Ring), ein stummes Mikrofon und eine schwache Verbindung. Geteilte Bildschirme stehen vorn und sind größer. Bedienelemente sind Mikrofon, Kamera, *Bildschirm teilen*, *Geräte* (Mikrofon, Kamera und Lautsprecher, wo der Browser die Wahl lässt), Vollbild, *Kleiner*/*Größer* und *Anruf verlassen*; sie werden aktiv, sobald die Verbindung steht. Minimiert schrumpft die Bühne zu einer Leiste mit der Zeit und den Personen. Sie bleibt, wenn der Benutzer die Seite wechselt. Es gibt einen Anruf je Fenster: Wer einen anderen startet, verlässt den ersten. Ein Anruf im Direkt-Chat endet, wenn einer der beiden nach dem Annehmen auflegt, wie am Telefon. Jeder andere Anruf endet, wenn die letzte Person geht.
- **Nachrichten.** Endet ein Anruf, zeigt der Chat *Anruf beendet (3:05)*. Ein Anruf, den niemand angenommen hat, endet als *Verpasster Anruf*, und zwar nach `RingTimeout` oder im Direkt-Chat, sobald die andere Person ablehnt oder beschäftigt ist. Benachrichtigt werden alle, bei denen er geklingelt hat (*Verpasster Anruf von Ada*), außer denen, die abgelehnt haben. Beide Zeilen erscheinen in der Sprache des Lesers und lassen sich weder bearbeiten noch löschen.
- **Wie ein verpasster Anruf endet.** Der Server beendet den Anruf, auch wenn der Anrufer sein Fenster geschlossen hat. Der Start eines Anrufs plant einen [Hintergrundjob](background-jobs.md) für das Ende der Klingelzeit. Der Job nimmt den Lock des Chats und beendet den Anruf, wenn er noch klingelt; so endet er auch bei mehreren API-Instanzen genau einmal. Anrufe, deren Job verloren ging, beendet der regelmäßige Abgleich.
- **Was der Anrufer sieht.** Nimmt niemand ab, zeigt das Fenster des Anrufers *Ada nimmt nicht ab* (in einer Gruppe: *Niemand hat abgenommen*). Lehnt Ada ab, steht dort sofort *Ada hat abgelehnt*, und bei einem Status „nicht stören“ *Ada ist beschäftigt*. Dazu kommen ein kurzer fallender Ton, *Nachricht schreiben* (öffnet den Chat) und *Erneut anrufen*.
- **Ein anderes Fenster.** Trittst du demselben Anruf in einem zweiten Fenster bei, wandert der Anruf dorthin, weil LiveKit nur eine Verbindung je Person hält. Das erste Fenster sagt dann *Der Anruf läuft in einem anderen Fenster weiter.* Solange du im Anruf bist, zeigt jedes andere Fenster (auch ein neu geladenes) *Hierher holen* statt *Beitreten*.

![Ein Gruppenanruf zu dritt im Fenster der Chat-App, vergrößert](../assets/screenshots/chat-call-app-dark.webp){ .shot }

![Ein Gruppenanruf zu dritt auf der Chatseite](../assets/screenshots/chat-call-group-light.webp){ .shot }

![Ein Mini-Chat mit dem laufenden Anruf und seiner Schaltfläche Beitreten](../assets/screenshots/chat-call-mini-dark.webp){ .shot }

![Ein Gruppenanruf, den niemand angenommen hat: Der Anrufer erfährt es, mit Nachricht schreiben und Erneut anrufen](../assets/screenshots/chat-call-outcome-light.webp){ .shot }

Anrufe brauchen die Berechtigung `Chat.Calls` (*Anrufe in Chats starten und ihnen beitreten*, schließt `Chat.Use` ein) und die Einstellung `Chat.CallsEnabled` (*Anrufe in Chats*, standardmäßig an, Global und Mandant). Zum Verlassen und Ablehnen genügt `Chat.Use`. Ist LiveKit nicht konfiguriert oder die Einstellung aus, sind die Schaltflächen ausgeblendet, und der Server antwortet mit `403` (`chat.calls_off`). Schaltest du die Einstellung aus, kann niemand mehr Anrufe starten oder ihnen beitreten; laufende Anrufe gehen weiter, bis ihre Teilnehmer gehen.

Wer den Anruf verlässt, ablehnt oder aus dem Chat (oder beim Chat einer Gruppe aus der Gruppe) entfernt wird, wird sofort vom Raum in LiveKit getrennt, und mit dem Ende des Anrufs schließt der Raum. Das muss der Server tun: Ein Zugriffstoken gilt zwar nur 5 Minuten (`TokenLifetime`), aber LiveKit erneuert es, solange sein Benutzer verbunden ist.

### LiveKit betreiben

Ton und Bild laufen über [LiveKit](https://github.com/livekit/livekit), den Open-Source-Medienserver (Apache-2.0), den die App selbst betreibt; ein kostenpflichtiger Dienst ist nicht beteiligt. Browser verbinden sich mit einem kurzlebigen Zugriffstoken, das die API an Mitglieder ausgibt. Das Token ist mit dem API-Secret signiert und enthält den Raum `chat-{conversationId:N}`, die Benutzer-ID als Identität, den Anzeigenamen und die Erlaubnis, zu senden und zu empfangen. API-Key und -Secret verlassen den Server nie.

Mit Aspire erledigt `UseChatCalls()` alles (die Option `calls` des Templates, mit `chat` standardmäßig an):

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
| `coworkee deploy compose` | Container `livekit` mit der öffentlichen IP des Hosts (per STUN ermittelt): Signalisierung auf `127.0.0.1:8105` für deinen TLS-Proxy, **7881/tcp** und **7882/udp** am Host veröffentlicht | werden in die `.env` geschrieben (`<APP>_LIVEKIT_KEY`, `<APP>_LIVEKIT_SECRET`); `<APP>_LIVEKIT_URL` ist die öffentliche `wss://`-Adresse, die dein Proxy bedient |
| Kubernetes | keiner (er bräuchte UDP-Host-Ports je Knoten): Nutze einen eigenen Server über die Parameter unten | |

Jeder Dienst mit Coworkee.Chat bekommt `Coworkee:Chat:Calls:Url`, `ApiKey` und `ApiSecret`. In einem Deployment erlaubt die Content-Security-Policy des Web-Hosts dem Browser die Verbindung zu dieser Adresse über `wss://` und zum selben Host über `https://`, was livekit-client für seine Prüfung nach einer fehlgeschlagenen Verbindung braucht.

**Warum eine Container Instance auf Azure.** Azure Container Apps haben kein UDP. Verkehr von außen auf anderen TCP-Ports als 80/443 nehmen sie nur mit einem virtuellen Netzwerk an, das sich zu einer bestehenden Umgebung nicht nachträglich hinzufügen lässt. Die Container Instance hat eine öffentliche IP mit UDP. Anrufe bekommen so die volle Qualität von WebRTC über UDP und weichen in Netzen, die UDP sperren, auf TCP 7881 aus.

**Strenge Netze.** Manche Netze lassen nur 443 (oder den TURN-Port 3478) hinaus. Dort laufen die Medien über den eingebauten TURN-Server von LiveKit. livekit-client bekommt die TURN-Adressen mit dem Raum und nutzt sie von selbst, wenn die direkten Wege scheitern. Port 443 bedient TURN und Signalisierung zugleich: Caddy beendet TLS und schaut sich das erste Byte an, das bei TURN 0 oder 1 ist und bei HTTP ein Großbuchstabe. TURN reicht es mit dem PROXY-Protokoll an LiveKit weiter, damit LiveKit die Adresse des Clients sieht. Der TURN-Server leitet über die interne IP der Instanz an die SFU weiter, die LiveKit ebenfalls angibt. Das ist die einzige private Adresse, die TURN erreichen darf; die Azure-Host-Adresse `168.63.129.16` wird als Gegenstelle abgewiesen. Dafür ist kein zusätzlicher Container nötig, und es entstehen keine zusätzlichen Kosten.

**Öffentliche IP.** LiveKit gibt die IP an, auf die sein DNS-Name zeigt, und schlägt sie bei jedem Start neu nach. STUN würde die ausgehende IP der Instanz liefern, und auf der nimmt sie keine Anrufe an.

**Kosten und Zertifikat.** Du bezahlst eine Container Instance mit 1,5 vCPU und 1,5 GB, die dauernd läuft. Das Zertifikat wird beim ersten Start ausgestellt; es dauert eine Minute, bis `wss://` antwortet. Caddy erneuert es und legt es auf einer Azure-Files-Freigabe ab (`caddy` in einem Speicherkonto `livekit<hash>` derselben Ressourcengruppe, wenige Cent im Monat), nach einem Neustart ist es also noch da. Die Freigabe wird mit dem Kontoschlüssel eingehängt. Eine Richtlinie, die Shared-Key-Zugriff auf Speicherkonten verbietet, blockiert das Deployment daher.

#### Ein anderer LiveKit-Server

Jeder LiveKit-Server funktioniert, auch einer auf einem eigenen Rechner. Gib dem AppHost seine Adresse, Key und Secret als Parameter; die App startet dann kein eigenes LiveKit:

```bash
dotnet user-secrets set "Parameters:myapp-chat-calls-url" "wss://livekit.example.com" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:myapp-chat-calls-key" "APIxxxxxxxx" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:myapp-chat-calls-secret" "<mindestens 32 Zeichen>" --project src/MyApp.AppHost
```

Ohne Aspire setzt du die Optionen und erlaubst die Adresse in der Content-Security-Policy des Web-Hosts:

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

So richtest du einen LiveKit-Server auf einer VM mit Docker Compose ein. Caddy holt die Zertifikate, und der eingebaute TURN-Server von LiveKit über TLS (Port 5349) hilft in Netzen, die UDP und andere Ports sperren. Richte zwei DNS-Namen auf die VM (`livekit.example.com`, `turn.example.com`) und öffne 80/tcp, 443/tcp, 5349/tcp, 7881/tcp, 7882/udp und 3478/udp:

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

Starte zuerst Caddy (`docker compose up -d caddy`), damit das Zertifikat existiert, dann LiveKit. LiveKit liest das TURN-Zertifikat nur beim Start. Starte es deshalb neu, nachdem Caddy das Zertifikat erneuert hat (alle 60 Tage), zum Beispiel mit einem monatlichen `docker compose restart livekit`. Brauchst du kein TURN, lass die `turn`-Blöcke weg; Anrufe funktionieren dann überall, wo UDP 7882 oder TCP 7881 offen ist. Weitere Varianten beschreibt die [Self-Hosting-Anleitung](https://docs.livekit.io/home/self-hosting/deployment/) von LiveKit.

### Wie der Zustand geführt wird

Die API führt über jeden Anruf Buch (`cw.ChatCalls`, `cw.ChatCallParticipants`): wer ihn gestartet hat, wer darin ist, wer abgelehnt hat und wann er begann, angenommen wurde und endete. Ein eindeutiger Index (ein laufender Anruf je Chat) und ein verteilter Lock verhindern, dass zwei gleichzeitige Starts zwei Anrufe öffnen.

Die Browser melden, was sie tun (beitreten, verlassen, ablehnen). Zusätzlich vergleicht ein Job (`coworkee-chat-call-sweep`, jede Minute) jeden laufenden Anruf mit den Personen, die LiveKit in seinem Raum hat:

- Wer gegangen ist, ohne es zu melden (ein geschlossener Tab, eine verlorene Verbindung), gilt nach `JoinGrace` als gegangen.
- Wer kein Mitglied mehr ist, wird aus dem Anruf entfernt.
- Wer im Raum ist, aber laut API nicht im Anruf (verlassen, abgelehnt, entfernt, ein Token von anderswo), wird getrennt und nicht wieder hereingelassen. Eine neu geladene Seite tritt über die Beitrittsanfrage wieder bei.
- Ein Anruf ohne Teilnehmer endet mit seiner Nachricht.

Der Job liest bis zu 8 Räume gleichzeitig, jeden unter dem Lock seines Chats und mit 5 Sekunden je Anfrage. Ist LiveKit nicht erreichbar, schreibt er eine Warnung ins Log und lässt den Anruf, wie er ist.

Die Webhooks von LiveKit werden nicht genutzt. Sie brauchen eine Adresse der API, die LiveKit erreichen kann, und in jeder Umgebung einen Webhook-Eintrag in der Konfiguration des LiveKit-Servers. Lokale Läufe und kurzlebige Deployments je Branch haben beides nicht; der Abgleich funktioniert dagegen überall gleich.

Jede Änderung eines Anrufs geht als `chat.call` (`ChatCallDto`) an alle Mitglieder des Chats. So aktualisieren sich Listen, Chat-Köpfe und die Karten beim Klingeln in jedem Tab sofort.

### Eigene Layouts

`CoworkeeLayout` enthält die Karte beim Klingeln und die Bühne. Hast du ein eigenes Layout, füge sie einmal hinzu:

```razor
<ChatCallHost />
```

`ChatCallButton` (`Chat`, `Compact`) ist die Schaltfläche im Kopf des Chats. `ChatCalls` (scoped) hält den Anruf des Fensters: `Active`, `Media`, `Ringing`, `Outcome` (warum der eigene Anruf unbeantwortet endete, angezeigt von `ChatCallHost`), `Changed`, `JoinAsync`, `LeaveAsync`, `DeclineAsync`, `DismissOutcome`. Der LiveKit-Client (`livekit-client` 2.x, Apache-2.0) liegt in `Coworkee.Client.Blazor` unter `_content/Coworkee.Client.Blazor/lib/livekit-client/`. Er wird erst geladen, wenn ein Anruf beginnt, und kommt nicht von einem CDN.

## Einstellungen und Erweiterungen

| Einstellung | |
|---|---|
| `Chat.MaxAttachmentMb` | größte Datei in MB, Standard 25 (Global, für den Client sichtbar, der vor dem Upload prüft) |
| `Chat.CallsEnabled` | *Anrufe in Chats*, standardmäßig an (Global und Mandant); für Anrufe muss außerdem LiveKit konfiguriert sein (siehe [Anrufe](#anrufe)) |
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

Jede Datei geht zuerst durch den [Virenscan](storage.md#virenscan) (`IVirusScanner`); findet er etwas, wird die Datei mit dem Namen des Fundes abgelehnt. Weitere Prüfungen ergänzt du als `IChatAttachmentScanner`. Sagt einer der Scanner nein, wird der Upload abgelehnt:

```csharp
services.AddScoped<IChatAttachmentScanner, NoExecutablesScanner>();
```

## API

| Endpunkt | |
|---|---|
| `GET /api/v1/chat/chats` | die Chats des Benutzers, neueste zuerst, mit Mitgliedern (nicht bei Chats von Gruppen), Mitgliederzahl, letzter Nachricht und Zahl der ungelesenen Nachrichten |
| `POST /api/v1/chat/chats` | legt einen freien Gruppenchat an `{ "name", "memberIds" }` (`Chat.Groups.Create`) |
| `POST /api/v1/chat/chats/direct/{userId}` | öffnet den Direkt-Chat mit einer Person (beim ersten Mal angelegt) |
| `GET /api/v1/chat/groups?search=&skip=&take=` | die Gruppen des Benutzers, deren Chat er öffnen darf, nach Namen, mit der Id des Chats, sobald es ihn gibt |
| `POST /api/v1/chat/chats/group/{groupId}` | öffnet den Chat einer Gruppe des Benutzers (beim ersten Mal angelegt) |
| `GET /api/v1/chat/chats/{id}` | ein Chat |
| `GET /api/v1/chat/chats/{id}/members?search=&skip=&take=` | die Personen eines Chats nach Namen, seitenweise |
| `PUT /api/v1/chat/chats/{id}/name` | benennt einen freien Gruppenchat um (Admins) |
| `POST /api/v1/chat/chats/{id}/members` · `DELETE …/members/{userId}` | Personen hinzufügen (Admins) · entfernen (Admins) oder austreten |
| `PUT /api/v1/chat/chats/{id}/members/{userId}/owner` | jemanden zum Admin machen oder das zurücknehmen `{ "isOwner" }` (Admins) |
| `GET /api/v1/chat/chats/{id}/messages?before=&search=` | 50 Nachrichten, neueste zuletzt |
| `POST /api/v1/chat/chats/{id}/messages` | sendet `{ "html", "replyToId", "attachmentIds" }` |
| `POST /api/v1/chat/chats/{id}/attachments?name=` | lädt eine Datei hoch (Body = Datei, `Content-Type` = ihr Typ); ihre Id sendest du danach mit der Nachricht |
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

`ChatMessageDto.Html` ist sicheres HTML zum Anzeigen. `Text` ist Klartext (Datensatz-Erwähnungen nur als `#`) für Vorschauen, Benachrichtigungen und die Suche. Der Assistent kann Chats auflisten und Nachrichten lesen und senden ([KI-Tools](ai.md)). `ChatConversationDto.OwnsGroup` sagt beim Chat einer Gruppe, ob der Leser die Gruppe besitzt und dort Antworten des Assistenten löschen darf. Gesetzt ist es nur in dem, was Leser selbst laden; das Ereignis `chat.conversation`, das an alle Mitglieder geht, enthält immer `false`.

## Live-Ereignisse

| Typ auf `user:{id}` | Inhalt |
|---|---|
| `chat.message` | `ChatMessageDto`: neu, bearbeitet, gelöscht oder mit geänderter Reaktion. Erwähnungen von Datensätzen sind darin nicht aufgelöst (`HasEntityMentions`); lade die Nachricht, um sie mit den Berechtigungen des Lesers zu sehen. |
| `chat.read` | `ChatReadDto` mit `ConversationId`; im Chat einer Gruppe nur an die eigenen Tabs des Lesers |
| `chat.typing` | `ChatTypingDto` |
| `chat.conversation` | `ChatConversationDto` nach Änderungen an Name, Mitgliedern oder Admins, wenn der Chat einer Gruppe zum ersten Mal geöffnet wird, und nur an den Benutzer, wenn er einen ausgeblendeten Chat wieder öffnet |
| `chat.hidden` | `ChatHiddenDto` nur an den Benutzer, wenn er einen Chat ausgeblendet hat, damit seine anderen Tabs ihn entfernen. Nachrichten eines ausgeblendeten Chats gehen nicht an ihn, bis der Chat zurück ist. |
| `chat.call` | `ChatCallDto`, wenn ein Anruf beginnt, jemand beitritt, geht oder ablehnt, und wenn er endet (`EndedAt`); `ChatConversationDto.Call` ist der laufende Anruf, `LastCall` der zuletzt beendete, `ChatMessageDto.Call` kennzeichnet die Nachricht eines Anrufs |
| `chat.ai` | `ChatAiStateDto`, während der Assistent eine `@AI`-Frage beantwortet (`ReplyToId` = die Frage, `Text` = die Antwort bis jetzt, `Done`); seine Antwort kommt dann als `chat.message` von `ChatAi.UserId` |

Jedes Ereignis geht an das Topic jedes Mitglieds, auch im Chat einer Gruppe mit tausenden Mitgliedern. Chatseite und Ungelesen-Zähler zählen neue Nachrichten selbst mit, statt für jede Nachricht den Server zu fragen.

```csharp
await realtime.SubscribeAsync(RealtimeTopics.User(me), envelope =>
{
    if (envelope.Type == ChatEvents.Message) { /* envelope.Payload ist ein ChatMessageDto */ }
});
```

## Personenbezogene Daten

Der Export personenbezogener Daten hat einen Abschnitt `chat` mit `messages` (alles, was der Benutzer gesendet und in Direkt-Chats empfangen hat), `memberships`, `reactions` und den hochgeladenen `attachments` (aufgeführt, ohne Inhalt). Wird der Benutzer gelöscht, verschwinden diese Nachrichten samt Dateien, seine Reaktionen und seine Mitgliedschaften. Gruppenchats, die er angelegt hat, bleiben für die anderen.

Der Abschnitt `calls` führt die Anrufe auf, in denen der Benutzer war. Beim Löschen wird er aus den Anrufen entfernt, und die Anrufe seiner Direkt-Chats werden gelöscht. Bei Anrufen, die er anderswo gestartet hat, steht danach ein Platzhalter als Anrufer.

## Aktualisieren

**Seit dem Benutzerstatus (Klingelzeit):** Apps mit Chat brauchen eine Migration für die Spalte `cw.ChatCallParticipants.Busy`, zusammen mit `cw.UserStatuses` (`coworkee migrations add UserStatus`, siehe [Benutzerstatus](user-status.md#aktualisieren)). `ChatCallDto` hat `Busy` und `Answered`, `ChatCallStatusDto` hat `RingTimeout`. Erzeuge deshalb OpenAPI-Snapshots und SDKs neu.

**Seit 0.1.37 (Anrufe):** Apps mit Chat brauchen eine Migration für `cw.ChatCalls`, `cw.ChatCallParticipants` und die Spalte `cw.ChatMessages.CallId` (`coworkee migrations add ChatCalls`). Für Anrufe brauchst du `options.UseChatCalls()` im AppHost für den eigenen LiveKit-Server der App oder `Coworkee:Chat:Calls` für einen anderen, dazu `Chat.Calls` für die Rollen, die anrufen dürfen. Ohne das ändert sich nichts. `ChatConversationDto` und `ChatMessageDto` haben neue Member. Erzeuge deshalb OpenAPI-Snapshots und SDKs neu.

**Seit 0.1.31 (Chats ausblenden):** Apps mit Chat brauchen eine Migration für die Spalte `cw.ChatMembers.HiddenAt` (`coworkee migrations add ChatHidden`). Bestehende Chats sind nicht ausgeblendet. Implementierst du `IChatApi` selbst, ergänze `FindPeopleAsync` und `HideAsync`.

**Seit 0.1.25 (Gruppenchats):** Apps mit Chat brauchen eine Migration für die Spalte `cw.ChatConversations.GroupId` (`coworkee migrations add ChatGroups`).

- Freie Gruppenchats anzulegen erfordert `Chat.Groups.Create`. Gib die Berechtigung den Rollen, die `Chat.Use` hatten und weiterhin Gruppen anlegen sollen; das `DemoSeed` des Templates tut es.
- Einen freien Gruppenchat umbenennen und Personen hinzufügen können jetzt nur noch seine Admins, vorher konnte es jedes Mitglied. Bestehende Chats behalten ihren Ersteller als Admin.
- `GET /api/v1/chat/contacts` liefert eine Seite (50) statt aller, und `IChatApi.GetContactsAsync` nimmt `search`, `skip` und `take` entgegen. `IChatApi` hat neue Member, die deine eigenen Implementierungen ergänzen müssen.

**Seit den Vorschaubildern:** Apps brauchen eine Migration für die Spalte `cw.ChatAttachments.ThumbnailKey`. Vorher gesendete Bilder zeigen in der Liste weiterhin die ganze Datei.

**Von den alten Direktnachrichten:** Apps brauchen eine Migration (`cw.ChatConversations`, `cw.ChatMembers`, `cw.ChatReactions`, `cw.ChatAttachments`, neue Spalten von `cw.ChatMessages`). Bestehende Direktnachrichten werden beim nächsten Start in Unterhaltungen übernommen (`ChatLegacyMessages`). Was der Empfänger gelesen hatte, bleibt gelesen.
