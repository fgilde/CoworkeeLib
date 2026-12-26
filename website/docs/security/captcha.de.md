# Captcha

Die Passwort-Anmeldung und die Registrierung des Auth-Servers können ein Captcha verlangen, damit Bots weder Passwörter durchprobieren noch Konten anlegen. Systemadministratoren legen Anbieter-Konfigurationen mit den Schlüsseln ihres eigenen Kontos an. Sie wählen eine für die Anmeldung und eine für die Registrierung oder auch keine, zum Beispiel die Google-Checkbox für die Registrierung und nichts bei der Anmeldung. Der Server prüft jedes Token beim Anbieter, bevor das Passwort geprüft oder das Konto angelegt wird.

Willst du ein Captcha ohne Drittanbieter, nimm den selbst gehosteten [Proof of Work](#proof-of-work). Er läuft auf dem Auth-Server selbst und braucht kein Konto, keine Schlüssel und kein Skript einer fremden Website.

![Der Reiter Captcha der Seite Anmeldung mit den beiden Auswahlfeldern, Fail-Open, dem Hinweis zur Notabschaltung und vier Anbietern](../assets/screenshots/captcha-admin-light.webp){ .shot loading=lazy }

## Anbieter

| Typ | Widget | Schlüssel aus |
|---|---|---|
| `ReCaptchaV2` | Google reCAPTCHA v2, die Checkbox *Ich bin kein Roboter* | [Google-reCAPTCHA-Verwaltung](https://www.google.com/recaptcha/admin), Typ *Challenge (v2)* |
| `ReCaptchaV3` | Google reCAPTCHA v3: unsichtbar, Google bewertet den Besucher von 0 (ein Bot) bis 1 (ein Mensch); ein Wert unter dem *Mindestwert* (Standard 0,5) wird abgelehnt | dieselbe Verwaltung, Typ *Score based (v3)* |
| `Turnstile` | Cloudflare Turnstile | Cloudflare-Dashboard, *Turnstile* |
| `HCaptcha` | hCaptcha | [hCaptcha-Dashboard](https://dashboard.hcaptcha.com/), *Sites* |
| `FriendlyCaptcha` | Friendly Captcha (v2-API): der Websiteschlüssel und ein API-Schlüssel als geheimer Schlüssel | [Friendly Captcha](https://app.friendlycaptcha.com/), Anwendung und API-Schlüssel |
| `ProofOfWork` | *Proof of Work*, selbst gehostet: Der Browser löst ein kleines Rätsel, nichts kommt von einem Drittanbieter (siehe [unten](#proof-of-work)) | keine: Der Server erzeugt seinen Schlüssel selbst |

Jeder Anbieter außer dem Proof of Work liefert einen *Websiteschlüssel* (öffentlich: die Seite zeigt ihn jedem Besucher) und einen *geheimen Schlüssel* (nur für den Server, der damit prüft). Trag beim Anbieter die Domain des Auth-Servers ein (`localhost` für die Entwicklung). Bei reCAPTCHA v3 wird zusätzlich die Aktion geprüft: `login` bei der Anmeldung, `register` bei der Registrierung, `test` beim Test in der Verwaltung.

Für die Entwicklung veröffentlichen die Anbieter Testschlüssel, mit denen die Prüfung immer gelingt. So läuft das Widget ohne Konto: Turnstile `1x00000000000000000000AA` mit dem geheimen Schlüssel `1x0000000000000000000000000000000AA`, hCaptcha `10000000-ffff-ffff-ffff-000000000001` mit `0x0000000000000000000000000000000000000000` und reCAPTCHA v2 `6LeIxAcTAAAAAJcZVRqyHh71UMIEGNQ_MXjiZKhI` mit `6LeIxAcTAAAAAGG-vFI1TnRWxMZNFuojJ4WifJWe` (siehe die Testseiten der Anbieter). Für v3 hat Google keinen solchen Schlüssel.

## Proof of Work

Der selbst gehostete Anbieter braucht kein Konto und keine Schlüssel und lädt nichts von einer anderen Website. Der Auth-Server gibt der Seite ein Rätsel, und der Browser löst es, während der Besucher tippt. Die Lösung ist das Token:

1. Die Seite bekommt ein Rätsel. Es besteht aus einem zufälligen Salt mit Ablaufzeit (10 Minuten) und der Aktion des Formulars (`login`, `register`, `widget`, `test`), einer zufällig gewählten Zahl zwischen 0 und der *Schwierigkeit* und dem SHA-256 von Salt und Zahl. Der Server signiert das Rätsel mit HMAC-SHA256 und einem Schlüssel, den er beim Speichern der Konfiguration erzeugt. Der Schlüssel liegt verschlüsselt bei den anderen Geheimnissen der Anbieter und wird nie angezeigt, auch nicht maskiert.
2. Der Browser probiert die Zahlen ab 0 durch, bis der Hash passt. Das geschieht in einem Web Worker, die Seite bleibt also bedienbar. Das Widget zeigt *Wird geprüft…* mit einem Spinner und danach *Geprüft* mit einem Haken, in Sprache und Farbmodus der Seite; Screenreader sagen diesen Status an. Schlägt die Prüfung fehl (kein Worker, oder das neue Rätsel ließ sich nicht laden), meldet das Widget das sofort als Warnung und bittet den Besucher, die Seite neu zu laden.
3. Der Server prüft Signatur, Ablaufzeit, Aktion und Hash. Er nimmt jede Lösung nur einmal an; eine schon benutzte wird als `rejected` abgelehnt (der Cache-Eintrag lebt so lange wie das Rätsel). Mit [Redis](../modules/realtime.md) teilen sich alle Instanzen von Auth-Server und API diesen Eintrag. Eine Lösung wird also über alle Instanzen hinweg nur einmal angenommen, bis auf ein Fenster von Millisekunden, solange der Eintrag auf dem Weg zu Redis ist. Ohne Redis hat jede Instanz eigene Einträge, und eine Lösung wird einmal je Instanz angenommen.

Das Verfahren ist das von [ALTCHA](https://altcha.org/docs/proof-of-work/) (Felder `algorithm`, `challenge`, `number`, `salt`, `signature`; das Token ist ihr JSON in Base64), die Bibliothek bringt aber ihr eigenes kleines Skript mit, ohne npm-Paket und ohne CDN.

**Schwierigkeit** ist die höchste Zahl, die der Browser probieren muss: standardmäßig 200.000, möglich sind 1.000 bis 10.000.000. Im Mittel probiert der Browser die Hälfte. Der Standard dauert auf einem Mittelklasse-Smartphone etwa eine halbe bis eine Sekunde, auf einem Desktop einen Bruchteil davon.

Einen Bot kostet das wenig: Ein nativer SHA-256-Löser schafft das Standard-Rätsel in etwa 5 bis 10 ms je Kern. Ein Proof of Work hält also Skripte auf, die es gar nicht lösen, und macht jeden Versuch etwas teurer, begrenzt aber nicht, wie viele Versuche ein entschlossener Bot macht. Das tun die [Ratenlimits](rate-limiting.md), und sie begrenzen damit auch die Zahl benutzter Rätsel, die sich der Server merken muss. Eine höhere Schwierigkeit kostet Bots mehr, Besucher mit langsamen Smartphones aber auch. Ein Proof of Work unterscheidet Bots nicht von Menschen; wo das zählt, wähl einen Anbieter mit Risikobewertung.

Bleibt eine Seite länger offen, als das Rätsel gilt, holt sie vor dem Lösen ein neues (`?handler=Challenge` der Anmelde- und Registrierungsseite). Das Alter misst die Seite an der Zeit, die seit dem Eintreffen des Rätsels vergangen ist. Sie schaut dafür auf ihren eigenen Zeitgeber und darauf, wie weit die Geräteuhr seitdem gelaufen ist; es gilt, was das Rätsel zuerst als abgelaufen meldet. Mit der Ablaufzeit des Servers vergleicht sie die Geräteuhr nie. Eine falsch gehende Uhr führt deshalb weder zu neuen Rätseln, noch hält sie das Formular auf. Je Absenden holt die Seite höchstens einmal ein neues Rätsel und schickt das Formular dann ab; der Server entscheidet.

Wird das Formular abgeschickt, bevor das Rätsel gelöst ist, wartet es auf die Lösung und geht dann hinaus. Ohne JavaScript wird das Formular ohne Token gesendet, und der Server lehnt es wie bei einem fehlenden Captcha ab.

![Der Anbieter-Dialog für einen Proof of Work: keine Schlüssel, die Schwierigkeit mit ihrem Standard](../assets/screenshots/captcha-pow-dialog-light.webp){ .shot loading=lazy }

![Der Reiter Captcha mit dem Proof of Work für Anmeldung und Registrierung; statt eines Websiteschlüssels nennt die Liste ihn selbst gehostet](../assets/screenshots/captcha-pow-admin-light.webp){ .shot loading=lazy }

![Anmeldung im Layout Card mit dem gelösten Proof of Work, hell](../assets/screenshots/captcha-pow-signin-card-light.webp){ .shot loading=lazy }

![Anmeldung im Layout Split mit dem gelösten Proof of Work auf Deutsch, dunkel](../assets/screenshots/captcha-pow-signin-split-dark-de.webp){ .shot loading=lazy }

![Anmeldung im Layout Poster, während der Browser das Rätsel löst](../assets/screenshots/captcha-pow-verifying-poster-light-de.webp){ .shot loading=lazy }

**In Tests** löst `ProofOfWorkSolver` (`Coworkee.Testing`) ein Rätsel so wie der Browser. Gib der Konfiguration dort eine kleine Schwierigkeit (`Difficulty: 2_000`):

```csharp
// Anmeldeseite: das Rätsel steht in data-challenge, die Antwort kommt in pow-captcha-response
var html = await browser.GetStringAsync("/Account/Login");
var challenge = JsonSerializer.Deserialize<ProofOfWorkChallenge>(WebUtility.HtmlDecode(
    Regex.Match(html, "data-challenge=\"([^\"]+)\"").Groups[1].Value))!;
fields["pow-captcha-response"] = ProofOfWorkSolver.Solve(challenge);

// Web-Komponenten: GET /api/v1/widgets/captcha antwortet mit dem Rätsel in proofOfWork
var captcha = await anonymous.GetFromJsonAsync<WidgetCaptchaDto>("/api/v1/widgets/captcha");
request.Headers.Add(WidgetCaptchaDto.Header, ProofOfWorkSolver.Solve(captcha!.ProofOfWork!));
```

## Auf der Seite Anmeldung

*Administration > Identität > Anmeldung*, Reiter *Captcha* (Systemadministratoren mit `Settings.Manage`; andere Mandanten sehen ihn nicht):

- **Wo ein Captcha abgefragt wird**: *Captcha bei der Anmeldung* und *Captcha bei der Registrierung*, jeweils *Keine* oder einer der Anbieter, und *Captcha bei Web-Komponenten* für die Formulare [anonymer Web-Komponenten](#bei-web-komponenten). Bei einem ausgeschalteten Anbieter steht *(Aus)*. Gibt es den Anbieter einer gespeicherten Wahl nicht mehr, steht dort *Gelöschter Anbieter*. So siehst du, warum Anmeldungen abgelehnt werden. Die Auswahl und den Schalter *Formulare durchlassen, solange das Captcha nicht prüfbar ist* speicherst du wie jede andere Einstellung der Seite über die Speicherleiste.
- **Anbieter**: eine Liste mit Name, Anbieter, Websiteschlüssel und Status (*Aktiv* oder *Aus* und *Anmeldung*, *Registrierung* oder *Web-Komponenten*, wo er gewählt ist). *Anbieter hinzufügen* oder ein Klick auf eine Zeile öffnet den Dialog, die Schaltfläche zum Testen öffnet ihn mit laufendem Test. *Löschen* fragt nach. Es wird abgelehnt, solange die Anmeldung, die Registrierung (global oder in einem Mandanten) oder die Web-Komponenten den Anbieter nutzen: Wähl dort einen anderen, speichere und lösch ihn dann.

Der Dialog fragt nach einem eigenen Namen, dem Anbietertyp, dem Websiteschlüssel und dem geheimen Schlüssel, bei reCAPTCHA v3 auch nach dem Mindestwert, und ob der Anbieter aktiv ist (ist er aus, zeigen die Formulare, die ihn nutzen, kein Captcha). Beim Proof of Work fragt er nach keinem Schlüssel, nur nach der *Schwierigkeit* (leer: der Standard).

Der geheime Schlüssel funktioniert wie die anderen Geheimnisse der Verwaltung. Einmal gespeichert, wird er maskiert angezeigt und kommt nie vom Server zurück. Mit *Ersetzen* gibst du einen neuen ein; nach der Schaltfläche zum Entfernen musst du vor dem nächsten Speichern einen neuen eingeben. Wechselst du den Anbietertyp, musst du den geheimen Schlüssel für den neuen Typ eingeben.

**Testen** zeigt das Widget so, wie Besucher es sehen, in Sprache und Farbmodus des Administrators. Sobald es gelöst ist, prüft der Server das Token mit dem gespeicherten geheimen Schlüssel, und der Dialog zeigt das Urteil des Anbieters:

| Ergebnis | Bedeutung |
|---|---|
| *Bestanden* | der Anbieter hat das Token angenommen (bei reCAPTCHA v3 mit dem Wert) |
| *Abgelehnt* | das Token wurde abgelehnt: abgelaufen, schon benutzt, von einem anderen Websiteschlüssel, ein Wert unter dem Mindestwert, eine andere Aktion |
| *Falsch konfiguriert* | der Anbieter lehnt die Konfiguration ab: falscher geheimer Schlüssel oder ein Websiteschlüssel, der nicht dazu gehört |
| *Nicht verfügbar* | der Anbieter hat nicht innerhalb von 5 Sekunden oder nicht wie erwartet geantwortet |

Der Test prüft die gespeicherte Konfiguration; speichere Änderungen also zuerst. Er zeigt das echte Ergebnis: *Formulare durchlassen* macht hier aus einem Ausfall keinen bestandenen Test.

Beim Proof of Work zeigt der Frame ein Rätsel für die Aktion `test`, signiert mit dem Schlüssel der gespeicherten Konfiguration (`provider=<id>` statt eines Websiteschlüssels). Der Browser löst es, und der Server prüft es wie jedes Token.

![Der Test eines Proof of Work: im Frame gelöst, das Ergebnis Bestanden, dunkel](../assets/screenshots/captcha-pow-test-dark.webp){ .shot loading=lazy }

![Der Anbieter-Dialog mit gelöstem Turnstile-Widget und dem Ergebnis Bestanden, dunkel](../assets/screenshots/captcha-test-dark.webp){ .shot loading=lazy }

![Das Ergebnis Falsch konfiguriert bei einem falschen geheimen Schlüssel](../assets/screenshots/captcha-test-misconfigured-light.webp){ .shot loading=lazy }

Das Widget des Tests kommt vom Auth-Server, nicht von der App. Der Dialog bettet `/bff/captcha-test?type=&siteKey=&theme=&origin=` ein, und von dort wird der Frame an `/Account/CaptchaTest` des Auth-Servers weitergeleitet. Diese Seite rendert das Widget nur mit dem öffentlichen Websiteschlüssel und schickt jedes gelöste Token an die einbettende Seite (`postMessage` an `origin`), die es an `POST /api/v1/captcha/providers/{id}/test` übergibt. Die Content-Security-Policy der App braucht so nie die Origins eines Anbieters.

Wie die [Vorschau](sign-in-pages.md#auf-der-seite-anmeldung) antwortet die Seite nur, wenn sie in einem Frame geladen wird (`Sec-Fetch-Dest: iframe`), und nur die Origins registrierter Clients dürfen sie einbetten. Jeder andere Wert für `origin` bekommt 404, die Tokens gehen also nirgendwo sonst hin, und der Dialog hört nur auf seinen eigenen Frame. Ein Browser, der kein `Sec-Fetch-Dest` sendet (Safari vor 16.4), zeigt einen leeren Frame; teste dann in einem aktuellen Browser.

Änderungen anderer Administratoren erscheinen sofort: Wird ein Anbieter oder eine Wahl gespeichert, lädt der Reiter neu, außer er hat ungespeicherte Änderungen.

## Auf den Seiten Anmeldung und Registrierung

Das Widget steht im Passwortformular über *Anmelden* und im letzten Schritt der Registrierung über *Konto erstellen*. Es funktioniert in jedem der sieben Layouts, hell und dunkel (*System* folgt dem Gerät) und auf Smartphones (die festen 300-px-Widgets schrumpfen auf schmalen Bildschirmen). Es verwendet die Sprache der Seite: `hl` bei reCAPTCHA und hCaptcha, `data-language` bei Turnstile, `lang` bei Friendly Captcha.

reCAPTCHA v3 zeigt kein Widget: Die Seite holt das Token bei Google, wenn das Formular abgeschickt wird. Der Proof of Work zeigt statt eines Widgets einen Kasten mit seinem Zustand: *Wird geprüft…*, *Geprüft* oder *Die Sicherheitsprüfung ist fehlgeschlagen.*, wenn der Browser das Rätsel nicht lösen kann (für einen neuen Versuch die Seite neu laden).

![Anmeldung im Layout Card mit dem Turnstile-Widget, hell](../assets/screenshots/captcha-signin-card-light.webp){ .shot loading=lazy }

![Anmeldung im Layout Split mit der reCAPTCHA-Checkbox auf Deutsch, dunkel](../assets/screenshots/captcha-signin-split-dark-de.webp){ .shot loading=lazy }

![Anmeldung im Layout Slide mit dem gelösten Turnstile-Widget, dunkel](../assets/screenshots/captcha-signin-slide-dark.webp){ .shot loading=lazy }

![Der letzte Schritt der Registrierung mit hCaptcha, dunkel](../assets/screenshots/captcha-register-dark.webp){ .shot loading=lazy }

![Anmeldung auf dem Smartphone, Layout Split, dunkel](../assets/screenshots/captcha-phone-dark.webp){ .shot loading=lazy }

Solange ein Widget ungelöst ist, wird das Formular nicht abgeschickt; unter dem Widget steht dann *Lösen Sie zuerst die Sicherheitsprüfung.* So gehen die Dateien nicht verloren, die im Dokumentenschritt der Registrierung gewählt wurden (ein Widget leert sich, wenn sein Token nach zwei bis fünf Minuten abläuft). Bekommt reCAPTCHA v3 kein Token (blockiertes Skript, Netzwerk), wird das Formular ohne Token gesendet, und der Server antwortet mit seiner Meldung.

**Was der Server prüft.** Die Anmeldung prüft das Captcha zuerst, noch bevor der Benutzer gesucht wird. Bekannte und unbekannte Adressen bekommen deshalb dieselbe Antwort, und ohne gelöstes Captcha wird kein Passwort geprüft und kein Fehlversuch gezählt. Die Registrierung prüft es, bevor sie die Eingaben validiert, die Dokumente scannt oder das Konto anlegt.

Jede Ablehnung steht mit dem Grund `CaptchaFailed` und dem Fehler (`missing-token`, `rejected`, `low-score`, `wrong-action`, `unavailable`, `misconfigured`) im [Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll), das Token aber nie. Der Besucher liest *Schließen Sie die Sicherheitsprüfung ab und versuchen Sie es erneut.* oder, wenn der Anbieter nicht prüfen kann, *Die Sicherheitsprüfung ist gerade nicht verfügbar. Versuchen Sie es später erneut.*

**Eigene Views.** Das Widget ist das Partial `Pages/_Captcha.cshtml` (Model `CaptchaChallenge`, CSS-Klasse `.captcha`, beim Proof of Work `.pow-captcha` mit `data-state`). Ersetzt dein Auth-Host `Pages/Account/Login.cshtml` oder `Register.cshtml` durch eine eigene View, render das Partial im Formular, wie es die Views der Bibliothek tun, und zwar bevor ein Anbieter gewählt wird. Fehlt es, lehnt der Server dort jede Passwort-Anmeldung oder Registrierung wegen des fehlenden Tokens ab:

```cshtml
@if (Model.Captcha is { } captcha)
{
  <partial name="_Captcha" model="captcha" />
}
```

Beim Proof of Work braucht ein ersetztes Page Model auch den Handler `Challenge`, auf den `data-refresh` des Partials zeigt. `OnGetChallengeAsync` liefert ein neues Rätsel als JSON mit `Cache-Control: no-store` (siehe `LoginModel` und `RegisterModel` der Bibliothek; das Rätsel erzeugt `CaptchaVerifier.GetChallengeAsync`). Fehlt der Handler, bekommt eine Seite, die länger offen war, als das Rätsel gilt, beim Erneuern ein 404, und der Kasten zeigt den Fehlerzustand.

```csharp
public async Task<IActionResult> OnGetChallengeAsync()
{
    if ((await captcha.GetChallengeAsync(CaptchaUse.SignIn, HttpContext.RequestAborted))?.ProofOfWork is not { } challenge)
    {
        return NotFound();
    }

    Response.Headers.CacheControl = "no-store";
    return new JsonResult(challenge);
}
```

**Wo kein Captcha abgefragt wird.** Anmeldungen mit Passkeys und [Anmeldeanbietern](sign-in-providers.md) (Keycloak, Google, Microsoft, ...) kommen ohne Captcha aus, ebenso der Abschluss einer Registrierung über einen Anmeldeanbieter. Der Anbieter hat die Person schon geprüft, und dieser Weg lässt sich nicht fälschen.

## Bei Web-Komponenten

[Anonyme Web-Komponenten](../web/web-components.md#anonyme-nutzung) auf fremden Websites können vor dem Absenden eines Formulars ein Captcha verlangen. Die Wahl *Captcha bei Web-Komponenten* (Einstellung `Captcha.Widgets`, nur global, standardmäßig aus) bestimmt den Anbieter. Ein mit `AllowWidgetAnonymous(captcha: true)` geöffneter Endpunkt erwartet das Token dann im Header `X-Captcha-Token` und antwortet sonst mit `400`, dem Code `captcha_failed` und dem `failure`.

Die Komponente holt das Token mit `CaptchaTokenAsync()`: Das Widget des Anbieters öffnet sich in einem Dialog über der Seite, in Sprache und Farbmodus der Komponente (reCAPTCHA v3 zeigt keines). Ein Token gilt für eine Anfrage. Beim Proof of Work zeigt der Dialog den Fortschritt und den Haken und schließt sich selbst. `cw.js` löst das Rätsel in einem Worker, den es aus einem Blob erzeugt; verbietet das die Policy einer Website (`worker-src`), löst es das Rätsel in kleinen Schritten auf der Seite.

Die Website-Prüfung läuft zuerst, eine abgelehnte Website kostet also nie einen Aufruf beim Anbieter. Aufrufer mit Schlüssel oder Anmeldung überspringen die Website-Prüfung, nicht aber das Captcha.

Trag die Domains der Websites auch beim Anbieter ein, und denk daran, dass die Anbieter externe Dienste sind; das Captcha bleibt optional. Beim Proof of Work musst du weder eine Domain bei einem Anbieter noch einen Origin in der Policy der Website eintragen.

![Der Dialog einer Web-Komponente mit dem gelösten Proof of Work auf einer fremden Website](../assets/screenshots/captcha-pow-widget-light.webp){ .shot loading=lazy }

## Wenn der Anbieter nicht prüfen kann

Manchmal kann der Anbieter ein Captcha nicht prüfen:

- Er antwortet nicht innerhalb von 5 Sekunden.
- Er antwortet mit Ratenbegrenzung (429), einem Serverfehler oder etwas Unerwartetem.
- Er lehnt die Konfiguration ab (*Falsch konfiguriert*, als Fehler protokolliert: Seine Fehlercodes nennen den geheimen Schlüssel, den API-Schlüssel oder den Websiteschlüssel).
- Die gewählte Konfiguration lässt sich nicht finden oder nicht lesen.

In all diesen Fällen werden Anmeldungen, Registrierungen und die Formulare anonymer Web-Komponenten standardmäßig abgelehnt (fail closed). Der Schalter **Formulare durchlassen, solange das Captcha nicht prüfbar ist** (`Captcha.FailOpen`) lässt sie stattdessen durch. Das Sicherheitsprotokoll vermerkt das dann mit `Succeeded` true, dem Grund `CaptchaFailed` und `failOpen: true`. Solange der Schalter an ist, kommen auch Bots durch, wann immer der Anbieter ausfällt oder die Schlüssel falsch sind. Schalte ihn also nur ein, um einen Ausfall zu überbrücken.

Abgelehnte Tokens bleiben in jedem Fall abgelehnt, ebenso jeder andere Client-Fehler des Anbieters (ein 400 für ein fehlerhaftes oder überlanges Token). Ein Bot kann kein Token wählen, mit dem die Prüfung als Ausfall zählt.

Beim Proof of Work gibt es solche Ausfälle nicht, denn der Auth-Server prüft ihn selbst. Nur eine Konfiguration ohne ihren Schlüssel (eine beschädigte Einstellung) zählt als *Falsch konfiguriert*.

Eine gespeicherte Änderung (den Schalter, einen anderen Anbieter, *Keine*) übernimmt der Auth-Server mit Redis sofort, ohne Redis innerhalb einer Minute (siehe [Einstellungen](../modules/settings.md#einstellungen)).

**Notabschaltung.** Ein kaputtes Captcha kann dazu führen, dass sich niemand mehr anmelden und damit auch niemand die Einstellungen ändern kann. Setz dann den Konfigurationswert `Coworkee:Captcha:Disabled` auf dem Auth-Server auf `true` (Umgebungsvariable `Coworkee__Captcha__Disabled=true`) und starte ihn neu. Bis du den Wert wieder entfernst, ist jedes Captcha aus, die Seiten zeigen kein Widget, und die Policy nennt keinen Anbieter. Der Auth-Server protokolliert für jede so übersprungene Prüfung eine Warnung.

## Einstellungen

| Einstellung | Bereiche | Bedeutung |
|---|---|---|
| `Captcha.SignIn` | Global, Mandant | die Anbieter-Konfiguration (ihre Id) der Passwort-Anmeldung; leer: keine |
| `Captcha.Registration` | Global, Mandant | die Anbieter-Konfiguration der Registrierung; leer: keine |
| `Captcha.Widgets` | Global | die Anbieter-Konfiguration der Formulare anonymer Web-Komponenten; leer: keine |
| `Captcha.FailOpen` | Global | `false` (Standard) lehnt ab, solange der Anbieter nicht prüfen kann; `true` lässt durch |
| `Captcha.Providers` | Global | die Anbieter-Konfigurationen, mit dem Data Protector der Einstellungen als eine geheime Einstellung verschlüsselt; die allgemeine Einstellungs-API verrät nur, dass sie *gesetzt* ist, und nur die Captcha-API ändert sie |

Die Einstellungsgruppe *Captcha* gehört zur Seite *Anmeldung*, daher lassen die allgemeinen Einstellungsseiten sie weg.

**Mandanten.** Die eigene Wahl eines Mandanten gilt überall, wo die Seite den Mandanten kennt. Lässt ein Mandant den Wert leer, erbt er die globale Wahl (ein leerer Wert schaltet das Captcha nie ab). Die Anmeldeseite läuft, bevor jemand angemeldet ist, und kennt keinen Mandanten; sie verwendet daher immer die globale Wahl. Die Registrierung legt Konten im System-Mandanten an und verwendet dessen eigene Wahl, sonst die globale. Für verschiedene Captchas je Mandant auf derselben Anmeldeseite bräuchte die Seite einen Hinweis auf den Mandanten, den sie heute nicht hat (zum Beispiel einen Hostnamen je Mandant).

## Content-Security-Policy

Die Seiten des Auth-Servers erlauben nur ihre eigenen Skripte. Eine Seite, die ein Widget zeigt, ergänzt die Origins genau dieses Anbieters (Script-, Frame-, Connect- und Style-Quellen, wie seine Dokumentation sie nennt). Seiten ohne Captcha und alle Seiten, solange das Captcha aus ist, nennen gar keinen Anbieter. Der Proof of Work ergänzt keinen Origin, denn sein Worker `/auth-assets/pow-worker.js` kommt vom Auth-Server, und den deckt `script-src 'self'` ab. Die Policy der App bleibt, wie sie ist, da der Test in der Verwaltung auf dem Auth-Server läuft.

## API

Diese Endpunkte sind für Systemadministratoren des System-Mandanten mit `Settings.Manage`. Andere Mandanten bekommen `403`. Dem Assistenten und MCP werden sie nie angeboten, weil die Anfragen Schlüssel enthalten.

| Endpunkt | |
|---|---|
| `GET /api/v1/captcha/providers` | die Konfigurationen: Id, Name, Typ, Websiteschlüssel, `hasSecret`, Mindestwert, aktiv, Schwierigkeit; nie der geheime Schlüssel |
| `POST /api/v1/captcha/providers` | legt eine an (`CaptchaProviderRequest`: Name, Typ, Websiteschlüssel, geheimer Schlüssel, Mindestwert, aktiv, `difficulty` für den Proof of Work, der keine Schlüssel braucht); liefert ihre Id |
| `PUT /api/v1/captcha/providers/{id}` | ändert eine; ein leerer geheimer Schlüssel behält den gespeicherten (nicht bei einem Typwechsel); ein Proof of Work behält seinen erzeugten Schlüssel |
| `DELETE /api/v1/captcha/providers/{id}` | `409`, solange eine Wahl (global oder eines Mandanten, auch *Captcha bei Web-Komponenten*) sie verwendet |
| `POST /api/v1/captcha/providers/{id}/test` | prüft ein gelöstes Token (`{ "token": "..." }`) und liefert `succeeded`, `failure` und `score` |
