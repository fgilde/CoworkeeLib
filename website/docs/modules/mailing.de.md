# Mailversand

Mails sind Vorlagen mit einem Modell. Module definieren sie mit Standardtexten pro Sprache, und Administratoren können Betreff und Text in der Oberfläche überschreiben. Eine Mail kommt in eine Warteschlange und wird von einem Hintergrundjob versendet, der fehlgeschlagene Versuche wiederholt. Jede Mail steht im Mail-Log.

## Vorlagen und Versand

```csharp
internal sealed class OrderMailTemplates : IMailTemplateContributor
{
    public void Define(MailTemplateContext context) =>
        context.Add(new MailTemplateDefinition("Orders.Shipped", "Order shipped", new OrderShippedMail("Ada", "A-1001"),
            new Dictionary<string, MailTemplateContent>
            {
                ["en"] = new("Your order {{ number }} is on its way", "Hello {{ name }}, ..."),
                ["de"] = new("Ihre Bestellung {{ number }} ist unterwegs", "Hallo {{ name }}, ..."),
            }));
}

await mails.QueueAsync(customer.Email, "Orders.Shipped", new OrderShippedMail(customer.Name, order.Number), culture: "de", ct);
```

Vorlagen nutzen [Scriban](https://github.com/scriban/scriban). Das Beispielmodell füllt die Vorschau und die Schaltfläche *Testmail an mich senden* im Vorlageneditor. Ein `en`-Standardtext ist Pflicht. Den Contributor registrierst du mit `services.AddSingleton<IMailTemplateContributor, OrderMailTemplates>()`.

`QueueAsync` rendert die Mail und fügt sie der Unit of Work des Aufrufers hinzu. In einem Command speichert die Pipeline sie zusammen mit den Änderungen des Commands, ein abgelehnter Command versendet also nichts. Anderer Code ruft `IUnitOfWork.SaveChangesAsync` auf. Der Überladung mit sechs Parametern kannst du zusätzlich eine Kampagnen-ID übergeben.

Ein Modell ist ein Objekt, ein Dictionary (`Dictionary<string, object?>`) oder ein JSON-Objekt (`JsonElement`), etwa eines, das mit einer wartenden Mail gespeichert ist. Namen werden in jedem Fall in Kleinschreibung mit Unterstrichen umgewandelt (`OrderNumber` wird `order_number`), und Textwerte werden im Inhalt HTML-maskiert. Das Layout verlinkt eine `unsubscribe_url` des Modells nur, wenn sie eine absolute http(s)-Adresse ist. [Benachrichtigungstypen](realtime.md#mail-vorlagen-pro-typ-und-verzogerung-pro-mandant) rendern ihre Vorlage mit einem solchen Modell.

### Anhänge

```csharp
await mails.QueueWithAttachmentsAsync(customer.Email, "Orders.Invoice", model, culture: null,
    [new MailAttachment("invoice-A-1001.pdf", "application/pdf", pdfBytes)], ct);
```

Die Dateien liegen mit der Mail in `cw.OutgoingMailAttachments`, bis sie versendet ist. Zusammen dürfen sie höchstens 10 MB groß sein (`MailAttachment.MaxTotalBytes`), sonst gibt es eine `ArgumentException`. Alle vier eingebauten Anbieter versenden sie. Eigene `IMailSender`-Implementierungen, die die Methode nicht überschreiben, werfen `NotSupportedException`.

### Vorlagen der Bibliothek

| Vorlage | Versendet von |
|---|---|
| `Layout` | der Rahmen jeder Mail (Kopf, Fuß, `unsubscribe_url`) |
| `Identity.ConfirmEmail`, `Identity.ResetPassword`, `Identity.RegistrationPending`, `Identity.RegistrationApproved`, `Identity.Welcome`, `Identity.Invitation`, `Identity.ChangeEmail`, `Identity.EmailChangeNotice` | dem Konto und der Benutzerverwaltung |
| `Notifications.Notification`, `Notifications.Digest` | einer Benachrichtigung per Mail und der täglichen Zusammenfassung, siehe [Realtime und Benachrichtigungen](realtime.md) |
| `Data.Export` | einem per Mail verschickten oder geplanten Export (`IExportMailer`); die Datei hängt an, wenn sie in 10 MB passt, sonst bleibt sie in der Jobliste des Eigentümers, siehe [Import und Export](../web/import-export.md) |
| `Reports.Subscription` | Bericht-Abos, siehe [Berichte](reporting.md#abos-per-mail) |

Administratoren ändern sie unter *Mail-Vorlagen*, genau wie eigene Vorlagen.

## Zustellung und Mail-Log

Eine eingereihte Mail startet den Hintergrundjob `SendMailJob` in der Queue `mail`. Der Job ermittelt Anbieter und Werte für den Mandanten der Mail (siehe [Eigener Server je Mandant](#eigener-server-je-mandant)), prüft die Whitelist und übergibt die Mail dem Transport. Eine Mail durchläuft diese Zustände:

| Status | Bedeutung |
|---|---|
| `Queued` | wartet auf den Job, auch zwischen zwei Versuchen |
| `Sending` | eine Instanz hat sie übernommen (`SendingSince`) |
| `Sent` | der Anbieter hat sie angenommen (`SentAt`) |
| `Failed` | jeder Versuch ist fehlgeschlagen; der letzte Fehler (Geheimnisse maskiert) steht in `LastError` |
| `Skipped` | der Empfänger steht nicht auf der Whitelist (`Recipient is not on the whitelist.`); nichts wurde versendet |

Ein fehlgeschlagener Versuch wird wie jeder Hintergrundjob wiederholt: `Coworkee:Jobs:Attempts` (3) Versuche mit `Coworkee:Jobs:RetryDelaysInSeconds` (10, 60, 300) Wartezeit dazwischen.

Die Whitelist `Mail.Whitelist` enthält Adressen und `@domain`-Einträge, einen pro Zeile (Kommas und Semikolons trennen auch). Ist sie leer, ist jeder Empfänger erlaubt. Nutze sie auf Testsystemen mit Kopien echter Daten.

Stoppt ein Sender zwischen der Übergabe an den Anbieter und dem Speichern des Ergebnisses (Absturz, Neustart), bleibt die Mail in `Sending`. Niemand weiß dann, ob der Anbieter sie verschickt hat. Was passiert, entscheidet der wiederkehrende Job `coworkee-mail-stuck-sending` (alle fünf Minuten) nach `Coworkee:Mail`:

| Einstellung | Standard | |
|---|---|---|
| `SendingTimeout` | `00:30:00` | eine Mail, die länger als diese Zeit in `Sending` ist, hängt |
| `RetryStuckSending` | `false` | `false`: die Mail wird `Failed` mit *Delivery unknown: ... may have been sent* und nie wieder gesendet. `true`: sie wird neu eingereiht und noch einmal gesendet |

Mit dem Standard wird keine Mail doppelt gesendet, es kann aber eine verloren gehen: Suche im Mail-Log nach *Delivery unknown* und sende sie von Hand neu. Schalte `RetryStuckSending` ein, wo eine verlorene Mail schlimmer ist als eine doppelte (Anmeldecodes, Passwort-Resets). `SendingTimeout` sollte über der längsten Zeit liegen, die dein Anbieter für eine Mail braucht.

**Administration > Kommunikation > Mail-Log** (`/cw/admin/mail/log`, Berechtigung `Mail.Log.View`) listet die Mails deines eigenen Mandanten mit Status, Versuchen und Fehler auf. Du kannst nach Status oder Kampagne filtern (`?campaign=<id>`). API: `GET /api/v1/mail/outgoing?status=Failed&campaignId=...` (seitenweise) und das OData-Set `Mails` (ohne den Inhalt).

Mit dem Modul [Aufbewahrung](retention.md) löscht das Ziel `mail-log` alte Mails. Es hat keinen Standard: Mails werden aufbewahrt, bis du eine Anzahl Tage setzt. Wartende und gerade sendende Mails bleiben immer.

Der Export persönlicher Daten listet die Mails auf, die in seinem Mandanten an die Adresse des Benutzers gingen (Abschnitt `mails`). Das Löschen der Daten entfernt sie dort; Mails eines anderen Mandanten an dieselbe Adresse bleiben.

![Mail-Log mit zwei fehlgeschlagenen Mails, zum erneuten Senden ausgewählt](../assets/screenshots/mail-log-light.webp){ .shot }
![Eine protokollierte Mail im Vorschau-Panel](../assets/screenshots/mail-log-preview-light.webp){ .shot }

Mit `Mail.Log.Manage` hat jede Zeile des Logs eine Schaltfläche, die die Mail so zeigt, wie der Empfänger sie bekommen hat (oder bekommen hätte). Du siehst Betreff und HTML-Inhalt genau so, wie der Versand sie dem Anbieter übergeben hat; beides ist mit der Mail gespeichert. Sie öffnen sich im abgeschotteten Vorschau-Panel des Vorlageneditors, in dem kein Skript der Mail läuft. Die Berechtigung ist von `Mail.Log.View` getrennt, weil Inhalte gültige Links wie Passwort-Resets enthalten.

Fehlgeschlagene Mails lassen sich erneut senden:

- **Erneut senden** an einer fehlgeschlagenen Zeile
- **N ausgewählte erneut senden** für die angekreuzten Zeilen (nur deren fehlgeschlagene zählen)
- **Alle fehlgeschlagenen erneut senden** (fragt vorher; bei einem auf eine Kampagne gefilterten Log nur die Mails dieser Kampagne)

Eine erneut gesendete Mail geht mit allen Versuchen und ohne Fehler zurück auf *In Warteschlange*, und der Versand nimmt sie wie eine neue Mail auf. Das Log jedes Administrators wird sofort aktualisiert. Der Server sendet nur `Failed`-Mails deines eigenen Mandanten erneut und ignoriert andere IDs.

API: `GET /api/v1/mail/outgoing/{id}` (`RenderedMailDto`) und `POST /api/v1/mail/outgoing/retry` mit `{ "ids": [...] }` (höchstens 1000), `{ "campaignId": "..." }` oder `{}` für alle fehlgeschlagenen Mails. Die Antwort ist die Zahl der eingereihten Mails (`ICoworkeeApi.GetOutgoingMailAsync`, `RetryOutgoingMailsAsync`).

```csharp
// in einer eigenen Seite oder einem Job: die fehlgeschlagenen Mails einer Kampagne erneut senden
var queued = await api.RetryOutgoingMailsAsync(new RetryOutgoingMailsRequest(CampaignId: campaignId));
```

## Anbieter

Alle Mails werden über einen *Anbieter* versendet, den du mit `Mail.Provider` wählst. Die übrigen Einstellungen gehören zum Anbieter und stehen in derselben Gruppe. Jeder Anbieter braucht eine Absenderadresse (`Mail.From`). Die optionale Whitelist (`Mail.Whitelist`, eine Adresse oder `@domain` je Zeile, leer erlaubt alle) gilt für alle Anbieter.

| Anbieter | Wert | Einstellungen | Hinweise |
|---|---|---|---|
| SMTP | `smtp` (Standard) | `Mail.Smtp.Host` (Pflicht), `Mail.Smtp.Port` (25), `Mail.Smtp.UseSsl`, `Mail.Smtp.UserName`, `Mail.Smtp.Password` | die Schlüssel sind dieselben wie bisher, es gibt also nichts zu migrieren; ohne SSL wechselt die Verbindung per STARTTLS auf Verschlüsselung, wenn der Server es anbietet |
| SendGrid | `sendGrid` | `Mail.ApiKey` (Pflicht) | ein API-Schlüssel mit der Berechtigung *Mail Send* |
| Mailgun | `mailgun` | `Mail.ApiKey` und `Mail.Mailgun.Domain` (beide Pflicht), `Mail.Mailgun.Region` (`us` oder `eu`, Standard `us`) | die Region muss zu deinem Mailgun-Konto passen: EU-Konten nutzen `api.eu.mailgun.net` |
| Mailchimp Transactional | `mailchimp` | `Mail.ApiKey` (Pflicht) | der Schlüssel von **Mailchimp Transactional** (früher Mandrill, `mandrillapp.com`), nicht von Mailchimp Marketing: Es ist ein kostenpflichtiges Add-on eines Mailchimp-Kontos, das du unter *Transactional* anlegst und dessen Schlüssel *keine* Marketing-API-Schlüssel sind. Ein Marketing-Schlüssel wird abgelehnt |

Die HTTP-Anbieter rufen die REST-API des Dienstes direkt über `IHttpClientFactory` auf, du brauchst also kein zusätzliches Paket. `Mail.Smtp.Password` und `Mail.ApiKey` sind Geheimnisse: Sie werden verschlüsselt gespeichert und nie an den Client gesendet. Lehnt ein Anbieter eine Mail ab, schlägt der Versuch fehl und wird wiederholt, siehe [Zustellung und Mail-Log](#zustellung-und-mail-log); die Meldung (mit maskiertem Schlüssel) steht im Mail-Log.

## Die Seite Mail-Einstellungen

**Administration > Kommunikation > Mail-Einstellungen** (`/cw/admin/mail-settings`, Berechtigung `Settings.Manage`) ersetzt den Mail-Reiter der Einstellungsseite. Du wählst den Anbieter, füllst seine Felder aus, trägst Absender und Whitelist ein und speicherst. Änderungen gelten ab der nächsten Mail, ohne Neustart.

**Testmail senden** schickt eine Mail an deine eigene Adresse mit den Werten, die gerade im Formular stehen, gespeichert oder nicht, und zeigt das Ergebnis. Bei einem leeren Feld für ein Geheimnis gilt der gespeicherte Schlüssel weiter, du kannst also testen, ohne ihn neu einzutippen. Schlägt der Test fehl, siehst du die Antwort des Anbieters. Mandanten (siehe unten) sehen nur eine kurze Meldung: Ein Mandant wählt seinen Host selbst und darf die Netzwerkfehler des Servers nicht lesen.

## Eigener Server je Mandant

Mandanten versenden standardmäßig über den Server des Systems. Mit der Einstellung `Mail.UseOwnServer` (Geltungsbereich Mandant, standardmäßig aus) kann ein Mandant seinen eigenen Server nutzen. Administratoren des Mandanten sehen den Schalter auf der Seite Mail-Einstellungen. Ist er an, sehen sie dort auch dasselbe Formular für Anbieter und Zugangsdaten.

- Ist der Schalter **an**, kommen alle Werte aus dem Mandanten: Anbieter, Zugangsdaten, Absender und Whitelist. Ist er **aus**, kommen alle aus dem System. Beides wird nie gemischt, ein Mandant sendet also nie mit dem Passwort des Systems und einem eigenen Absender.
- Schaltet ein Mandant ihn aus, bleiben seine Werte erhalten. Beim erneuten Einschalten gelten sie wieder, ohne dass man sie neu eingeben muss.
- Die Werte, die der Anbieter braucht (SMTP-Host, API-Schlüssel, Mailgun-Domain), müssen im Mandanten selbst gespeichert sein. Ein Standardwert des Deployments wie `Coworkee:Settings:Defaults:Mail.Smtp.Host` zählt nicht. Sonst würde ein Mandant über den Server des Systems senden, während er glaubt, seinen eigenen zu nutzen. Die Mail schlägt stattdessen mit *... is not configured.* fehl.
- Der System-Mandant nutzt immer die Einstellungen des Systems.

## Versand und eigene Transporte

Ein Hintergrundjob nimmt die eingereihte Mail, ermittelt die Verbindung (Anbieter und Werte) für den Mandanten der Mail und übergibt sie dem `IMailTransport`, dessen `Provider` passt.

!!! warning "Breaking Change"
    `ISmtpTransport` entfällt. An seine Stelle tritt `IMailTransport` mit einer Implementierung je Anbieter; einen Obsolete-Shim gibt es nicht. Die Schlüssel `Mail.Smtp.*`, `Mail.From` und `Mail.Whitelist` bleiben unverändert, gespeicherte Werte gelten also weiter. Wenn dein Code `ISmtpTransport` implementiert oder ersetzt hat, implementiere stattdessen `IMailTransport`.

```csharp
public interface IMailTransport
{
    string Provider { get; }

    Task SendAsync(MailEnvelope mail, MailConnection connection, CancellationToken cancellationToken);
}
```

`MailEnvelope` enthält `From`, `To`, `Subject`, `HtmlBody` und die angehängten `Files` (`MailAttachment`: Dateiname, Inhaltstyp, Bytes). Anhänge werden mit `IMailSender.QueueWithAttachmentsAsync` eingereiht, höchstens 10 MB je Mail, und mit der Mail in `cw.OutgoingMailAttachments` gespeichert; die vier eingebauten Anbieter senden sie. `MailConnection` enthält den Namen des Anbieters und die ermittelten Werte nach Einstellungsname (`connection[MailSettings.ApiKey]`, null, wenn leer).

Wirf eine Exception, wenn die Mail fehlschlagen soll; der Job wiederholt sie. Ein Transport mit eigenem Namen ist ein neuer Anbieter. Dieser schreibt Mails ins Log, was in Tests praktisch ist:

```csharp
using Coworkee.Mailing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

public sealed class LogMailTransport(ILogger<LogMailTransport> logger) : IMailTransport
{
    public string Provider => "log";

    public Task SendAsync(MailEnvelope mail, MailConnection connection, CancellationToken cancellationToken)
    {
        logger.LogInformation("Mail from {From} to {To}: {Subject}", mail.From, mail.To, mail.Subject);
        return Task.CompletedTask;
    }
}

// in ConfigureServices
services.TryAddEnumerable(ServiceDescriptor.Singleton<IMailTransport, LogMailTransport>());
```

Die Einstellungsseite bietet nur die vier eingebauten Anbieter an. Den eigenen wählst du über seinen Namen als Standardwert: `Coworkee:Settings:Defaults:Mail.Provider` = `log`. Braucht er Zugangsdaten, kommen sie aus deinen eigenen Einstellungen oder der Konfiguration; für einen unbekannten Anbieter prüft das System keine Pflichtwerte. Genauso geht es mit einem Dienst mit HTTP-API wie Amazon SES: Implementiere `SendAsync` mit einem `HttpClient` aus `IHttpClientFactory` und signiere die Anfrage so, wie der Dienst es verlangt.

Lokal zeigen die SMTP-Einstellungen durch den AppHost auf Mailpit (`Coworkee:Settings:Defaults:Mail.Smtp.Host` und `Mail.Smtp.Port`). In einem Deployment gibst du den Mailserver über Parameter an.

## Eigene Vorlagen

Neben den Vorlagen der Module können Administratoren unter **Administration > Kommunikation > Mail-Vorlagen** (`/cw/admin/mail/templates`, Berechtigung `Mail.Templates.Manage`) eigene anlegen.

- **Neue Vorlage** fragt nach einem Namen, einem Anzeigenamen und einer Beschreibung; danach öffnet sich der Editor. Der Name darf Buchstaben, Ziffern, ., _ und - enthalten. Er lässt sich später nicht ändern und muss sich von allen Vorlagen des Systems und des Mandanten unterscheiden.
- Die Kopieren-Schaltfläche neben einer Vorlage legt aus ihrem Text in allen Sprachen eine eigene Vorlage an, unter einem freien Namen wie Identity.Welcome.copy.
- Eigene Vorlagen tragen die Markierung *eigene*. Nur sie lassen sich löschen, dabei werden auch ihre Texte entfernt.
- Benutzer des System-Mandanten können **Global** ankreuzen: Die Vorlage steht dann jedem Mandanten zur Verfügung.

### Vorlage bearbeiten

![Vorlageneditor mit Zurück-Link, Test an mich senden und Senden…](../assets/screenshots/mail-template-editor-light.png){ .shot }

Der Inhalt hat zwei Modi, zwischen denen du über dem Editor umschaltest. Beide nutzen neben der Platzhalterliste die ganze Höhe des Fensters. Gespeichert wird immer reiner Scriban-Text, ein Chip wird als `{{ user.first_name }}` abgelegt.

- **Visuell** ist ein Rich-Text-Editor mit den Formatierungen, die ein Mailprogramm zeigt (Überschriften, fett, kursiv, unterstrichen, durchgestrichen, Farben, Listen, Zitate, Links). Platzhalter sind Chips mit ihrem Namen. Um einen einzufügen, tippe `{` (oder `{{`, die zweite Klammer wird nicht geschrieben), drücke Strg+Leertaste oder nutze die Schaltfläche *Platzhalter einfügen* der Werkzeugleiste und wähle ihn dann aus der Liste. Die Liste filtert beim Tippen, auch für `user.first`.
- **Quelltext** ist ein Code-Editor für das HTML und den Scriban-Text. Mit `{{` oder Strg+Leertaste bekommst du an beliebiger Stelle die Platzhalter und die Anweisungen `if`, `else`, `end` und `for` vorgeschlagen. Die Auswahl ersetzt die getippten Klammern und die, die der Editor selbst geschlossen hat, es steht also nichts doppelt da. Jedes `{{ ... }}` ist hervorgehoben.

Der visuelle Editor ist standardmäßig TipTap. Mit der Einstellung **Rich-Text-Editor** (`Editors.RichTextEditor`, *Einstellungen → System*) stellen Administratoren jeden Rich-Text-Editor der Bibliothek auf Quill um. Platzhalter, die Erwähnungsliste, heller und dunkler Modus funktionieren in beiden gleich. Code (HTML-Quelltext, CSS) bleibt immer im Code-Editor.

Eigene Seiten bekommen dieselbe Wahl mit `<RichTextEditor @bind-Value="..." Modules="..." />`. Die Komponente zeigt den Editor der Einstellung (oder den aus `Engine`) und übergibt jedem Editor die Module, die er versteht; ein `MentionModule<T>` passt zu beiden. Beide Editoren behalten nur Markup, das sie kennen, eingefügte Skripte oder unbekannte Tags werden also entfernt. Platzhalter maskiert der Server beim Rendern.

**Vorschau** öffnet rechts ein Panel, das beim Tippen offen bleibt. Kurz nach jeder Änderung rendert es die Mail mit den Beispieldaten. Es zeigt die Zeile im Posteingang (Betreff und die ersten Worte) und wechselt zwischen Desktop- und Smartphone-Breite und zwischen hellem und dunklem Mailprogramm. Das dunkle kehrt die Farben grob so um, wie es Mail-Apps tun; das reicht, um unleserlichen Text zu finden.

**Testmail an mich senden** fragt einmal nach, zeigt dabei deine Adresse (die deiner Sitzung) und schickt dann die gespeicherte Version mit den Beispieldaten dorthin. **Auf Standard zurücksetzen** fragt, bevor es die Überschreibung entfernt. Die Zurück-Schaltfläche oben links führt zur Vorlagenliste.

Der Editor markiert ungespeicherte Änderungen und fragt nach, bevor du die Seite verlässt oder die Sprache wechselst. **Versionsverlauf** (die Schaltfläche mit der Uhr) listet jede gespeicherte Version dieser Sprache mit Autor und Zeitpunkt auf. Er wird aus dem Audit-Log gelesen und enthält deshalb auch Versionen von vor einem Zurücksetzen. Wähle eine aus, um Zeile für Zeile zu sehen, was sich zwischen ihr und dem Editor geändert hat. **In den Editor übernehmen** holt sie als ungespeicherten Text zurück, mit *Speichern* behältst du sie. API: `GET /api/v1/mail/templates/{name}/{culture}/history`.

Der visuelle Editor schreibt das Markup um. Alles, was er verändern würde, wird deshalb zu einem geschützten Chip (gestrichelter Rahmen), dessen Quelltext beim Speichern Byte für Byte erhalten bleibt:

- jede Scriban-Anweisung einzeln (`if x`, `else`, `end`, `for item in list`, auch `while`, `case`, `capture`, `with`, `func`, `tablerow` und Kommentare)
- eine gestaltete Schaltfläche oder jedes Element mit Tags, Attributen oder Styles, die der Editor nicht behält (*Schaltfläche: E-Mail bestätigen*, `<div>`, `<img>`, Kommentare)
- eine Tabelle (*Tabelle*)
- eine Liste mit Anweisungen zwischen ihren Einträgen (*Liste*)

Textformatierung, Absätze, Überschriften, Listen, Zitate, Links und die Styles `color`, `background-color` und `text-align` bleiben bearbeitbar, du kannst den Text um die Chips also ändern. Einen Chip kannst du löschen, aber nicht bearbeiten; wechsle dafür in den Quelltext.

Nur ein ganzes Dokument (`<html>`, `<head>`, `<body>`, das Layout) oder ein nie geschlossenes Element öffnet sich im Quelltext, die Schaltfläche Visuell ist dann deaktiviert. Von Visuell nach Quelltext kannst du immer wechseln. Platzhalter, die die Vorlage nicht kennt, bleiben im visuellen Editor einfacher Text.

Auch die HTML-Seiten des [CMS](cms.md#seiten-schreiben) werden in diesem Editor geschrieben: `MailBodyEditor` ist eine Komponente von `Coworkee.Client.Blazor`, die auch eigene Seiten nutzen können. Ihre Parameter:

- `Placeholders="false"` bearbeitet schlichtes HTML: Es gibt keine Platzhalterliste und keine `{`-Vorschläge, und der Editor nutzt die volle Breite. Der visuelle Modus behält dann Layout-Markup, statt es in Chips zu verwandeln (Container, Listen, Inline-Elemente und Bilder mit class, `role`, `aria-*` und ihren übrigen Attributen; `TiptapLayoutModule`, immer TipTap).
- `ContentClass` setzt CSS-Klassen auf den Textbereich, damit die Styles des Inhalts schon beim Schreiben greifen (das CMS übergibt `cw-cms-content`).
- `Label` benennt den Quelltext-Editor (Standard *Inhalt*), `Height` setzt seine Höhe.

`InsertHtmlAsync(html)` fügt Markup an der Cursorposition ein, im visuellen Modus als geschützten Chip:

```razor
<MailBodyEditor @ref="_editor" @bind-Value="_html" Placeholders="false" Label="@L["Content"]" Height="480px" />
<MudButton OnClick="InsertAsync">@L["Insert"]</MudButton>

@code {
    private MailBodyEditor _editor = null!;
    private string _html = "";

    private Task InsertAsync() => _editor.InsertHtmlAsync("<cw-sign-in></cw-sign-in>");
}
```

`EditChip` macht die geschützten Chips des visuellen Modus klickbar. Es bekommt den Quelltext des Chips und gibt den Ersatz zurück, oder null, um den Chip zu behalten. Das CMS öffnet damit den Attributdialog einer Web-Komponente:

```razor
<MailBodyEditor @bind-Value="_html" Placeholders="false" EditChip="EditAsync" />

@code {
    private Task<string?> EditAsync(string source) =>
        Task.FromResult(source.StartsWith("<cw-sign-in", StringComparison.Ordinal) ? "<cw-sign-in outlined></cw-sign-in>" : null);
}
```

Neben dem Editor zeigt die Liste **Platzhalter** alle Variablen der Vorlage mit Typ und Beispielwert. Ein Klick fügt sie an der Cursorposition ein: als Chip im Modus Visuell, als `{{ name }}` im Quelltext. Die Schaltfläche neben dem Betreff hängt einen Platzhalter an den Betreff an.

Eine Liste (etwa die Benachrichtigungen einer Zusammenfassung) fügt im Quelltext ein Schleifengerüst `{{ for item in liste }} ... {{ end }}` ein; ihre Mitglieder (aufgelistet als liste[].title) werden als {{ item.title }} eingefügt. Im Modus Visuell kommt beides ans Ende des Quelltexts, weil sich Schleifen nicht visuell bauen lassen.

Eigene Vorlagen verwenden das Empfängermodell (`user.first_name`, `user.display_name`, `app.name` und die weiteren Werte der Liste). Sie haben keinen Standard, *Auf Standard zurücksetzen* gibt es deshalb nur für Vorlagen der Module.

### Eine Vorlage wirklich senden

**Senden…** neben **Testmail an mich senden** sendet die Vorlage sofort an Benutzer. Das geht mit jeder Vorlage, der eines Moduls oder einer eigenen. Du brauchst dafür `Mail.Campaigns.Send` und `Identity.Users.View` neben `Mail.Templates.Manage`. Ein Assistent führt durch drei Schritte:

1. **Empfänger** ist die Benutzerauswahl der Bibliothek (`CoworkeeUserSelection`, siehe [Benutzerauswahl](../fundamentals/event-targets.md#benutzerauswahl)). Ausgewählt sind alle, auf die der Filter der Benutzertabelle passt (Facetten, Suche, Rollen, Gruppen mit ihren Untergruppen); einzelne Benutzer kannst du von Hand auslassen oder hinzufügen. Die Anzahl kommt vom Server.
2. **Werte** fragt nur nach dem, was die Vorlage liest. Der Server parst Betreffs und Inhalte der Vorlage in allen Sprachen (Scriban) und reduziert ihr Beispielmodell auf die Werte, die sie benutzen (`MailTemplateDto.SendModel`). Eine Vorlage, die `shipment.number` und `shipment.eta` zeigt, fragt nach diesen beiden, nicht nach der ganzen Sendung. In einer Schleife `{{ for c in shipment.containers }}{{ c.number }}{{ end }}` wird für jeden Container nach der Nummer gefragt. Das Formular ist der Objekt-Editor von MudBlazor.Extensions (`MudExStructuredDataEditor`) mit lesbarer Beschriftung je Feld, einer Gruppe je Objekt und dem Beispiel als Hinweis. Der Schalter **JSON** bearbeitet dieselben Werte im Code-Editor (Monaco). Nach den Feldern von `user` (`first_name`, `last_name`, `display_name`, `email`, `culture`) und `unsubscribe_url` wirst du nie gefragt: Sie werden für jeden Empfänger ausgefüllt.
3. **Vorschau und Senden** rendert die Mail des ersten Empfängers und zeigt, wie viele sie bekommen und wie viele ausgelassen werden. Du kannst durch die Empfänger blättern ("1 von 37") und siehst die Mail jedes Einzelnen mit seinen Werten. **An N Benutzer senden** reiht je Empfänger eine Mail in seiner Sprache über das Mail-Log ein (`OutgoingMail`, Zustellung wie bei jeder anderen Mail).

`POST /api/v1/mail/templates/{name}/send/preview?index=n` rendert die Mail des Empfängers an Stelle `n` in Versandreihenfolge (`MailTemplateSendPreviewDto.Recipient` nennt ihn). Um ein Beispielmodell für eigene Seiten genauso zu reduzieren, nutze `MailTemplateUsage.Read(texts)` und `MailTemplateUsage.SendModel(sampleJson, usage)` (Coworkee.Mailing).

Für die Empfänger gelten die Regeln der Kampagnen: Benutzer ohne Adresse, gesperrte und deaktivierte Benutzer und Benutzer, die **Newsletter erhalten** ausgeschaltet haben, werden ausgelassen. Ein Versand erreicht höchstens 1.000 Benutzer; für mehr nutzt du eine Kampagne. Das Layout lässt sich nicht senden.

Berechtigungen: `Mail.Templates.Manage` und `Mail.Campaigns.Send` (die Berechtigung, viele Benutzer anzuschreiben), dazu `Identity.Users.View`, weil die Empfänger aus den Benutzern gewählt werden. Ein echter Versand ist ein Mailing und keine Benachrichtigung, er braucht also nicht `Notifications.Send`.

API: `POST /api/v1/mail/templates/{name}/send/preview` und `POST /api/v1/mail/templates/{name}/send` mit `{ "recipients": { ...Benutzerauswahl... }, "model": "{ \"login_url\": \"https://...\" }" }`. `model` ist das JSON-Objekt als Text oder null für das Beispiel (`MailTemplateDto.SampleModel`). Der Versand gibt die Zahl der eingereihten Mails zurück (`ICoworkeeApi.PreviewMailTemplateSendAsync`, `SendMailTemplateAsync`). Kampagnen akzeptieren dieselbe Auswahl als Empfängerquelle `Selection` (`RecipientSourceDto.Selection`).

### Sprachen einer Vorlage

Eine Vorlage hat eine Variante pro Sprache. Die Spalte *Sprachen* listet sie mit ihren Flaggen auf (hervorgehoben: hier geändert). Im Editor stehen dieselben Sprachen als Chips neben dem Titel: Ein Klick öffnet die Variante, die Übersetzen-Schaltfläche daneben fügt eine hinzu. Wird später auf der Sprachen-Seite eine Sprache eingeschaltet, bekommt sie nicht von selbst eine Variante.

**Sprache hinzufügen** (die Übersetzen-Schaltfläche einer Vorlage) fragt nach der Sprache, nach der vorhandenen Variante, von der sie ausgeht, und ob maschinell übersetzt werden soll. Ist in den Übersetzungseinstellungen ein Übersetzungsdienst eingerichtet, werden nur die Texte zwischen den HTML-Tags übersetzt; Tags, Styles und `{{ ... }}`-Platzhalter bleiben, wie sie sind. Ohne Dienst beginnt die Variante als Kopie. Danach öffnet sich der Editor der neuen Variante; prüfe dort den Text. Die Schaltfläche ist deaktiviert, wenn jede aktive Sprache schon eine Variante hat.

Eine hinzugefügte Sprache kannst du über das Kreuz ihres Chips entfernen. Die mitgelieferten Sprachen einer Modulvorlage werden stattdessen im Editor zurückgesetzt, und die letzte Sprache einer eigenen Vorlage bleibt.

Gibt es für die Sprache einer Mail keine Variante, gilt der erste Treffer in dieser Reihenfolge:

1. die Sprache (de-AT)
2. ihre übergeordnete Sprache (de)
3. die Standardsprache (des Mandanten, sonst des Systems, sonst die der Sprachen-Seite) und deren übergeordnete Sprache
4. Englisch
5. bei eigenen Vorlagen die älteste Variante

API: `POST /api/v1/mail/templates/{name}/{culture}` mit `{ "from": "en", "translate": true }` fügt eine Variante hinzu, `DELETE` auf denselben Pfad entfernt sie.

## Kampagnen

**Administration > Kommunikation > Mail-Kampagnen** (`/cw/admin/mail/campaigns`, Berechtigung `Mail.Campaigns.Send`) versendet eine eigene Vorlage an viele Benutzer deines Mandanten. Eine Kampagne erreicht immer nur Benutzer aus dem Mandanten des Absenders; das gilt auch für den System-Mandanten. Eingebaute Vorlagen lassen sich nicht versenden, weil sie ein eigenes Modell brauchen; kopiere eine, um zuerst eine eigene Vorlage zu erhalten.

**Neue Kampagne** öffnet einen Assistenten mit drei Schritten:

1. **Vorlage**: eine eigene Vorlage wählen und die Kampagne benennen.
2. **Empfänger**: festlegen, wer sie erhält, siehe unten. Das Feld unter der Auswahl zeigt immer, wie viele Benutzer das sind und wie viele ausgeschlossen wurden, dazu die ersten Empfänger.
3. **Senden**: Zusammenfassung, **Testmail an mich senden** (schickt die Vorlage an deine eigene Adresse; ihre Fußzeile verlinkt deine echte Abmeldeseite), **Jetzt senden** oder **Planen** mit Datum und Uhrzeit. Beides fragt noch einmal mit der Anzahl der Empfänger nach. Die Zeit ist die Uhrzeit deines Browsers; eine Zeit, die mehr als eine Minute in der Vergangenheit liegt, wird abgelehnt.

Empfänger stammen aus einer dieser Quellen:

- **Intelligente Liste** bietet drei Wege, die Empfänger festzulegen:
    - eine Voreinstellung: alle aktiven Benutzer; seit mehr als N Tagen nicht angemeldet, Standard 30; noch nie angemeldet; in den letzten N Tagen registriert; E-Mail nicht bestätigt; Mitglieder von Rollen; deaktivierte Benutzer
    - eine **gespeicherte Liste**
    - eine **eigene Abfrage**, gebaut mit demselben Query-Builder wie der erweiterte Filter der Benutzertabelle. **Als Liste speichern** legt sie unter einem Namen für spätere Kampagnen ab.

    Eine gespeicherte Liste wird in die Kampagne kopiert. Änderst oder löschst du sie später, bleibt eine bereits geplante Kampagne also unverändert.
- **Manuelle Auswahl** ist die Benutzertabelle mit Kontrollkästchen. Suche, Facetten und der erweiterte Filter grenzen sie vorab ein. **Alle Treffer auswählen** wechselt von den angekreuzten Zeilen zu allen Benutzern, die dem aktuellen Filter entsprechen, auch auf anderen Seiten. Die Auswahl folgt danach dem Filter: Suchst oder filterst du weiter, sind andere Benutzer ausgewählt, bis du eine Zeile an- oder abwählst.

Eine eigene Abfrage und eine manuelle Auswahl brauchen zusätzlich die Berechtigung, Benutzer anzuzeigen (`Identity.Users.View`), weil du damit Personen nach Namen auswählen kannst. Mit `Mail.Campaigns.Send` allein funktionieren die Voreinstellungen, die Vorschau zeigt dann die Zahlen ohne die Namen.

Benutzer ohne E-Mail-Adresse, gesperrte Benutzer und Benutzer, die **Newsletter erhalten** ausgeschaltet haben, werden nie angeschrieben; deaktivierte Benutzer nur mit der Voreinstellung *Deaktivierte Benutzer*. Sie werden als ausgeschlossen gezählt. Die Empfänger werden beim Start der Kampagne ermittelt, nicht bei der Auswahl; eine geplante Kampagne erreicht also die Benutzer, die zu diesem Zeitpunkt passen. Jede Mail wird in der Sprache des Empfängers gerendert: der des Benutzers, sonst der des Mandanten, sonst der Standardsprache.

Jede Kampagnenmail endet mit einem Abmeldelink. Er öffnet ohne Anmeldung eine Bestätigungsseite; die Bestätigung schaltet die Einstellung **Newsletter erhalten** (`Mail.Newsletters`, standardmäßig an) für diesen Benutzer aus. Benutzer können sie in ihren eigenen Einstellungen wieder einschalten.

Der Link enthält ein signiertes Token und läuft nicht ab. Das Token ist mit dem gemeinsamen Data-Protection-Schlüsselring in der Datenbank geschützt, die Links funktionieren also auch nach einem neuen Deployment und auf anderen Hosts. Die Bestätigung ist ein einfacher Formular-POST. Die Web-App (BFF) lässt ihn ohne den sonst nötigen `X-CSRF`-Header durch, weil der Pfad in `Coworkee:Bff:CsrfExemptPaths` steht (Standard `/api/v1/mail/unsubscribe` und `/api/v1/reports/subscriptions/unsubscribe`); das Token allein autorisiert ihn.

Die Liste zeigt jede Kampagne mit Status, `Gesendet/Gesamt` und einer roten Zahl *fehlgeschlagen*, wenn Mails nicht zugestellt werden konnten. Sie aktualisiert sich alle fünf Sekunden, solange eine Kampagne sendet. Ist eine Kampagne zehn Minuten nach ihrem Termin noch *Geplant*, wurde sie nicht aufgegriffen: Die Liste zeigt eine Warnung und aktualisiert sie nicht mehr. Prüfe dann, ob der Hintergrunddienst läuft.

- Ein **Entwurf** (ein Assistent, der vor dem Senden verlassen wurde) hat eine Schaltfläche **Bearbeiten**, die den Assistenten mit Vorlage, Name und Empfängern wieder öffnet. Empfänger, die der Assistent nicht erneut anzeigen kann (angekreuzte Benutzer, ein Filter der Benutzertabelle), bleiben wie gespeichert, bis du die Auswahl änderst.
- Die Log-Schaltfläche öffnet das Mail-Log gefiltert auf diese Kampagne (`/cw/admin/mail/log?campaign=<id>`).
- **Kampagne abbrechen** gibt es für geplante und sendende Kampagnen. Es werden keine weiteren Empfänger eingereiht, und noch wartende Mails werden aus der Warteschlange entfernt; bereits gesendete bleiben gesendet.
- Andere Kampagnen lassen sich löschen.

!!! warning
    Links in Kampagnenmails brauchen eine absolute Adresse. Setze `Coworkee:Notifications:PublicAppUrl` (zum Beispiel `https://app.example.com`); ohne sie lässt sich keine Kampagne starten oder planen. Das Abmelde-Token ist mit ASP.NET Core Data Protection geschützt. Läuft der Kampagnen-Job in einem anderen Host als die Web-App, müssen beide denselben Data-Protection-Schlüsselring verwenden, sonst öffnen sich die Links nicht.

## Berechtigungen

| Berechtigung | Erlaubt |
|---|---|
| `Mail.Templates.Manage` | *Mail-Vorlagen*: eigene Vorlagen, Texte, Sprachen, Vorschau und Testmails |
| `Mail.Log.View` | *Mail-Log*, `GET /api/v1/mail/outgoing`, OData `Mails` |
| `Mail.Log.Manage` | (schließt `Mail.Log.View` ein) Inhalt geloggter Mails und erneutes Senden fehlgeschlagener, `GET /api/v1/mail/outgoing/{id}`, `POST /api/v1/mail/outgoing/retry` |
| `Mail.Campaigns.Send` | *Mail-Kampagnen*: anlegen, planen, abbrechen; eigene Abfragen und manuelle Auswahl brauchen zusätzlich `Identity.Users.View`; mit `Mail.Templates.Manage` und `Identity.Users.View` eine Vorlage wirklich senden |
| `Settings.Manage` | *Mail-Einstellungen*: Anbieter, Zugangsdaten, Absender, Whitelist, Testmail |
