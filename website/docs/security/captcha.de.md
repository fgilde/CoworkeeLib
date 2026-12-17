# Captcha

Die Passwort-Anmeldung und die Registrierung des Auth-Servers können ein Captcha verlangen, damit Bots weder Passwörter durchprobieren noch Konten anlegen. Systemadministratoren legen Anbieter-Konfigurationen mit den Schlüsseln ihres eigenen Kontos an und wählen eine für die Anmeldung und eine für die Registrierung (oder keine), zum Beispiel die Google-Checkbox für die Registrierung und nichts bei der Anmeldung. Der Server prüft jedes Token beim Anbieter, bevor das Passwort geprüft oder das Konto angelegt wird. Für ein Captcha ohne Drittanbieter läuft der selbst gehostete [Proof of Work](#proof-of-work) auf dem Auth-Server selbst: kein Konto, keine Schlüssel, kein Skript einer fremden Website.

![Der Tab Captcha der Seite Anmeldung mit den beiden Auswahlfeldern, Fail-Open, dem Hinweis zur Notabschaltung und vier Anbietern](../assets/screenshots/captcha-admin-light.webp){ .shot loading=lazy }

## Anbieter

| Typ | Widget | Schlüssel aus |
|---|---|---|
| `ReCaptchaV2` | Google reCAPTCHA v2, die Checkbox *Ich bin kein Roboter* | [Google-reCAPTCHA-Verwaltung](https://www.google.com/recaptcha/admin), Typ *Challenge (v2)* |
| `ReCaptchaV3` | Google reCAPTCHA v3: unsichtbar, Google bewertet den Besucher von 0 (ein Bot) bis 1 (ein Mensch); ein Wert unter dem *Mindestwert* (Standard 0,5) wird abgelehnt | dieselbe Verwaltung, Typ *Score based (v3)* |
| `Turnstile` | Cloudflare Turnstile | Cloudflare-Dashboard, *Turnstile* |
| `HCaptcha` | hCaptcha | [hCaptcha-Dashboard](https://dashboard.hcaptcha.com/), *Sites* |
| `FriendlyCaptcha` | Friendly Captcha (v2-API): der Websiteschlüssel und ein API-Schlüssel als geheimer Schlüssel | [Friendly Captcha](https://app.friendlycaptcha.com/), Anwendung und API-Schlüssel |
| `ProofOfWork` | *Proof of Work*, selbst gehostet: Der Browser löst ein kleines Rätsel, nichts kommt von einem Drittanbieter (siehe [unten](#proof-of-work)) | keine: Der Server erzeugt seinen Schlüssel selbst |

Jeder Anbieter außer dem Proof of Work liefert einen *Websiteschlüssel* (öffentlich: die Seite zeigt ihn jedem Besucher) und einen *geheimen Schlüssel* (den des Servers, für die Prüfung). Tragen Sie beim Anbieter die Domain des Auth-Servers ein (`localhost` für die Entwicklung). reCAPTCHA v3 prüft zusätzlich die Aktion: `login` bei der Anmeldung, `register` bei der Registrierung, `test` beim Test in der Verwaltung.

Für die Entwicklung veröffentlichen die Anbieter Schlüssel, die immer bestehen, sodass das Widget ohne Konto läuft: Turnstile `1x00000000000000000000AA` mit dem geheimen Schlüssel `1x0000000000000000000000000000000AA`, hCaptcha `10000000-ffff-ffff-ffff-000000000001` mit `0x0000000000000000000000000000000000000000` und reCAPTCHA v2 `6LeIxAcTAAAAAJcZVRqyHh71UMIEGNQ_MXjiZKhI` mit `6LeIxAcTAAAAAGG-vFI1TnRWxMZNFuojJ4WifJWe` (siehe die Testseiten der Anbieter). Für v3 hat Google keinen solchen Schlüssel.

## Proof of Work

Der selbst gehostete Anbieter braucht kein Konto und keine Schlüssel und lädt nichts von einer anderen Website. Der Auth-Server gibt der Seite ein Rätsel, der Browser löst es, während der Besucher tippt, und die Lösung ist das Token:

1. Die Seite bekommt ein Rätsel: ein zufälliges Salt mit Ablaufzeit (10 Minuten) und der Aktion des Formulars (`login`, `register`, `widget`, `test`), eine zufällig gewählte Zahl zwischen 0 und der *Schwierigkeit* und den SHA-256 von Salt und Zahl. Der Server signiert das Rätsel mit HMAC-SHA256 und einem Schlüssel, den er beim Speichern der Konfiguration erzeugt; der Schlüssel liegt verschlüsselt bei den anderen Geheimnissen der Anbieter und wird nie gezeigt, auch nicht maskiert.
2. Der Browser probiert die Zahlen ab 0 durch, bis der Hash passt, in einem Web Worker, die Seite bleibt also bedienbar. Das Widget zeigt *Wird geprüft…* mit einem Spinner und *Geprüft* mit einem Haken, als Status, den Screenreader ansagen, in Sprache und Farbmodus der Seite. Schlägt die Prüfung fehl (kein Worker, das neue Rätsel kam nicht), sagt es das sofort, als Warnung, und bittet den Besucher, die Seite neu zu laden.
3. Der Server prüft Signatur, Ablaufzeit, Aktion und Hash und nimmt jede Lösung nur einmal an: eine benutzte wird als `rejected` abgelehnt (der Cache-Eintrag lebt so lange wie das Rätsel). Mit [Redis](../modules/realtime.md) ist der Eintrag geteilt, eine Lösung geht also über alle Instanzen von Auth-Server und API hinweg einmal durch, bis auf ein Fenster von Millisekunden, solange der Eintrag auf dem Weg zu Redis ist; ohne Redis hat jede Instanz ihren eigenen, und eine Lösung geht einmal je Instanz durch.

Das Verfahren ist das von [ALTCHA](https://altcha.org/docs/proof-of-work/) (Felder `algorithm`, `challenge`, `number`, `salt`, `signature`; das Token ist ihr JSON in Base64), die Bibliothek bringt aber ihr eigenes kleines Skript mit: kein npm-Paket, kein CDN.

**Schwierigkeit** ist die höchste Zahl, die der Browser probieren muss: Standard 200.000, von 1.000 bis 10.000.000. Im Mittel probiert der Browser die Hälfte; der Standard dauert auf einem Mittelklasse-Telefon etwa eine halbe bis eine Sekunde, auf einem Desktop einen Bruchteil davon. Einen Bot kostet das wenig: Ein nativer SHA-256-Löser schafft das Standard-Rätsel in etwa 5 bis 10 ms je Kern. Ein Proof of Work hält also Skripte auf, die es gar nicht lösen, und macht jeden Versuch etwas teurer, begrenzt aber nicht, wie viele Versuche ein entschlossener Bot macht. Das begrenzen die [Ratenlimits](rate-limiting.md), und mit ihnen die Zahl benutzter Rätsel, die sich der Server merkt. Eine höhere Schwierigkeit kostet Bots mehr, Besucher mit langsamen Telefonen aber auch. Ein Proof of Work unterscheidet Bots nicht von Menschen; wo das zählt, wählen Sie einen Anbieter mit Risikobewertung.

Eine Seite, die länger offen bleibt, als das Rätsel lebt, holt vor dem Lösen ein neues (`?handler=Challenge` der Anmelde- und Registrierungsseite). Das Alter misst die Seite an der Zeit, die seit dem Eintreffen des Rätsels vergangen ist (der eigene Zeitgeber der Seite und der Unterschied der Geräteuhr seitdem, je nachdem, was zuerst abgelaufen meldet), nie am Vergleich der Geräteuhr mit der Ablaufzeit des Servers: Eine falsch gehende Uhr holt weder neue Rätsel noch hält sie das Formular auf. Je Absenden holt die Seite höchstens einmal ein neues und schickt das Formular dann ab; der Server entscheidet. Ein Formular, das abgeschickt wird, bevor das Rätsel gelöst ist, wartet darauf und geht dann. Ohne JavaScript geht das Formular ohne Token, und der Server lehnt es wie ein fehlendes Captcha ab.

![Der Anbieter-Dialog für einen Proof of Work: keine Schlüssel, die Schwierigkeit mit ihrem Standard](../assets/screenshots/captcha-pow-dialog-light.webp){ .shot loading=lazy }

![Der Tab Captcha mit dem Proof of Work für Anmeldung und Registrierung; statt eines Websiteschlüssels nennt die Liste ihn selbst gehostet](../assets/screenshots/captcha-pow-admin-light.webp){ .shot loading=lazy }

![Anmeldung im Layout Card mit dem gelösten Proof of Work, hell](../assets/screenshots/captcha-pow-signin-card-light.webp){ .shot loading=lazy }

![Anmeldung im Layout Split mit dem gelösten Proof of Work auf Deutsch, dunkel](../assets/screenshots/captcha-pow-signin-split-dark-de.webp){ .shot loading=lazy }

![Anmeldung im Layout Poster, während der Browser das Rätsel löst](../assets/screenshots/captcha-pow-verifying-poster-light-de.webp){ .shot loading=lazy }

**In Tests** löst `ProofOfWorkSolver` (`Coworkee.Testing`) ein Rätsel so wie der Browser. Geben Sie der Konfiguration dort eine kleine Schwierigkeit (`Difficulty: 2_000`):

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

*Administration > Identität > Anmeldung*, Tab *Captcha* (Systemadministratoren mit `Settings.Manage`; andere Mandanten sehen ihn nicht):

- **Wo ein Captcha abgefragt wird**: *Captcha bei der Anmeldung* und *Captcha bei der Registrierung*, jeweils *Keine* oder einer der Anbieter; *Captcha bei Web-Komponenten* für die Formulare [anonymer Web-Komponenten](#bei-web-komponenten). Ein ausgeschalteter Anbieter zeigt *(Aus)*; eine gespeicherte Wahl, deren Anbieter fehlt, zeigt *Gelöschter Anbieter*, damit Sie sehen, warum Anmeldungen abgelehnt werden. Die Auswahl und der Schalter *Formulare durchlassen, solange das Captcha nicht prüfbar ist* gehen wie jede andere Einstellung der Seite über die Speicherleiste.
- **Anbieter**: Name, Anbieter, Websiteschlüssel und Status (*Aktiv* oder *Aus* und *Anmeldung*, *Registrierung* oder *Web-Komponenten*, wo er gewählt ist). *Anbieter hinzufügen* oder ein Klick auf eine Zeile öffnet den Dialog; der Test-Knopf öffnet ihn mit laufendem Test; *Löschen* fragt nach und wird abgelehnt, solange die Anmeldung oder die Registrierung (global oder in einem Mandanten) den Anbieter nutzt: wählen Sie dort einen anderen, speichern Sie und löschen Sie ihn dann.

Der Dialog fragt nach einem eigenen Namen, dem Anbietertyp, dem Websiteschlüssel und dem geheimen Schlüssel, bei reCAPTCHA v3 auch nach dem Mindestwert, und ob der Anbieter aktiv ist (aus: die Formulare, die ihn nutzen, zeigen kein Captcha). Der geheime Schlüssel funktioniert wie die anderen Geheimnisse der Verwaltung: einmal gespeichert erscheint er maskiert, *Ersetzen* nimmt einen neuen an, der Entfernen-Knopf verlangt vor dem nächsten Speichern einen neuen; er kommt nie vom Server zurück. Ein anderer Anbietertyp braucht seinen eigenen geheimen Schlüssel. Beim Proof of Work fragt er nach keinem Schlüssel, nur nach der *Schwierigkeit* (leer: der Standard).

**Testen** zeigt das Widget so, wie Besucher es sehen, in Sprache und Farbmodus des Administrators. Sobald es gelöst ist, prüft der Server das Token mit dem gespeicherten geheimen Schlüssel, und der Dialog zeigt das Urteil des Anbieters:

| Ergebnis | Bedeutung |
|---|---|
| *Bestanden* | der Anbieter hat das Token angenommen (bei reCAPTCHA v3 mit dem Wert) |
| *Abgelehnt* | das Token wurde abgelehnt: abgelaufen, schon benutzt, von einem anderen Websiteschlüssel, ein Wert unter dem Mindestwert, eine andere Aktion |
| *Falsch konfiguriert* | der Anbieter lehnt die Konfiguration ab: falscher geheimer Schlüssel oder ein Websiteschlüssel, der nicht dazu gehört |
| *Nicht verfügbar* | der Anbieter hat nicht innerhalb von 5 Sekunden oder nicht wie erwartet geantwortet |

Der Test prüft die gespeicherte Konfiguration; speichern Sie Änderungen also zuerst. Er zeigt die echte Antwort: *Formulare durchlassen* macht hier aus einem Ausfall kein Bestehen.

Beim Proof of Work zeigt der Frame ein Rätsel, das mit dem Schlüssel der gespeicherten Konfiguration signiert ist (`provider=<id>` statt eines Websiteschlüssels), für die Aktion `test`; der Browser löst es, und der Server prüft es wie jedes Token.

![Der Test eines Proof of Work: im Frame gelöst, das Ergebnis Bestanden, dunkel](../assets/screenshots/captcha-pow-test-dark.webp){ .shot loading=lazy }

![Der Anbieter-Dialog mit gelöstem Turnstile-Widget und dem Ergebnis Bestanden, dunkel](../assets/screenshots/captcha-test-dark.webp){ .shot loading=lazy }

![Das Ergebnis Falsch konfiguriert bei einem falschen geheimen Schlüssel](../assets/screenshots/captcha-test-misconfigured-light.webp){ .shot loading=lazy }

Das Widget des Tests kommt vom Auth-Server, nicht von der App: Der Dialog bettet `/bff/captcha-test?type=&siteKey=&theme=&origin=` ein, das den Frame an `/Account/CaptchaTest` des Auth-Servers weiterleitet. Diese Seite rendert das Widget nur mit dem öffentlichen Websiteschlüssel und schickt jedes gelöste Token an die einbettende Seite (`postMessage` an `origin`), die es an `POST /api/v1/captcha/providers/{id}/test` übergibt. Wie die [Vorschau](sign-in-pages.md#auf-der-seite-anmeldung) antwortet sie nur auf ein Laden im Frame (`Sec-Fetch-Dest: iframe`), und nur die Origins registrierter Clients dürfen sie einbetten; ein `origin`, das kein solches ist, bekommt 404, die Tokens gehen also nirgendwo sonst hin, und der Dialog hört nur auf seinen eigenen Frame. Die Content Security Policy der App braucht so nie die Origins eines Anbieters. Ein Browser, der kein `Sec-Fetch-Dest` sendet (Safari vor 16.4), zeigt einen leeren Frame: Testen Sie dann in einem aktuellen Browser.

Die Seite folgt Änderungen anderer Administratoren sofort: ein gespeicherter Anbieter oder eine gespeicherte Wahl lädt den Tab neu, außer er hat ungespeicherte Änderungen.

## Auf den Seiten Anmeldung und Registrierung

Das Widget steht im Passwortformular über *Anmelden* und im letzten Schritt der Registrierung über *Konto erstellen*, in jedem der sieben Layouts, hell und dunkel (*System* folgt dem Gerät) und auf Telefonen (die festen 300-px-Widgets schrumpfen auf schmalen Bildschirmen). Es spricht die Sprache der Seite: `hl` bei reCAPTCHA und hCaptcha, `data-language` bei Turnstile, `lang` bei Friendly Captcha. reCAPTCHA v3 zeigt kein Widget: Die Seite holt das Token bei Google, wenn das Formular abgeschickt wird. Der Proof of Work zeigt statt eines Widgets einen Kasten mit seinem Zustand: *Wird geprüft…*, *Geprüft* oder *Die Sicherheitsprüfung ist fehlgeschlagen.*, wenn der Browser das Rätsel nicht lösen kann (Neuladen der Seite versucht es erneut).

![Anmeldung im Layout Card mit dem Turnstile-Widget, hell](../assets/screenshots/captcha-signin-card-light.webp){ .shot loading=lazy }

![Anmeldung im Layout Split mit der reCAPTCHA-Checkbox auf Deutsch, dunkel](../assets/screenshots/captcha-signin-split-dark-de.webp){ .shot loading=lazy }

![Anmeldung im Layout Slide mit dem gelösten Turnstile-Widget, dunkel](../assets/screenshots/captcha-signin-slide-dark.webp){ .shot loading=lazy }

![Der letzte Schritt der Registrierung mit hCaptcha, dunkel](../assets/screenshots/captcha-register-dark.webp){ .shot loading=lazy }

![Anmeldung auf dem Telefon, Layout Split, dunkel](../assets/screenshots/captcha-phone-dark.webp){ .shot loading=lazy }

Solange ein Widget ungelöst ist, wird das Formular nicht abgeschickt: *Lösen Sie zuerst die Sicherheitsprüfung.* steht unter dem Widget, bis es gelöst ist. So bleiben die im Dokumentenschritt der Registrierung gewählten Dateien erhalten (ein Widget leert sich, wenn sein Token nach zwei bis fünf Minuten abläuft). Bekommt reCAPTCHA v3 kein Token (blockiertes Skript, Netzwerk), geht das Formular ohne Token, und der Server antwortet mit seiner Meldung.

**Was der Server prüft.** Die Anmeldung prüft das Captcha zuerst, bevor der Benutzer gesucht wird: bekannte und unbekannte Adressen bekommen dieselbe Antwort, ohne gelöstes Captcha wird kein Passwort geprüft und kein Fehlversuch gezählt. Die Registrierung prüft es, bevor sie validiert, die Dokumente scannt oder das Konto anlegt. Jede Ablehnung geht mit dem Grund `CaptchaFailed` und dem Fehler (`missing-token`, `rejected`, `low-score`, `wrong-action`, `unavailable`, `misconfigured`) ins [Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll), nie das Token; der Besucher liest *Schließen Sie die Sicherheitsprüfung ab und versuchen Sie es erneut.* oder, wenn der Anbieter nicht prüfen kann, *Die Sicherheitsprüfung ist gerade nicht verfügbar. Versuchen Sie es später erneut.*

**Eigene Views.** Das Widget ist das Partial `Pages/_Captcha.cshtml` (Model `CaptchaChallenge`, CSS-Klasse `.captcha`, beim Proof of Work `.pow-captcha` mit `data-state`). Ein Auth-Host, der `Pages/Account/Login.cshtml` oder `Register.cshtml` durch eine eigene View ersetzt, rendert es im Formular, wie die Views der Bibliothek, bevor ein Anbieter gewählt wird; ohne lehnt der Server dort jede Passwort-Anmeldung oder Registrierung wegen des fehlenden Tokens ab:

```cshtml
@if (Model.Captcha is { } captcha)
{
  <partial name="_Captcha" model="captcha" />
}
```

Beim Proof of Work braucht das ersetzte Page Model auch den Handler `Challenge`, auf den `data-refresh` des Partials zeigt: `OnGetChallengeAsync` antwortet mit einem neuen Rätsel als JSON und `Cache-Control: no-store` (so wie `LoginModel` und `RegisterModel` der Bibliothek, das Rätsel macht `CaptchaVerifier.GetChallengeAsync`). Ohne ihn bekommt eine Seite, die länger offen war, als das Rätsel lebt, beim Erneuern ein 404, und das Feld zeigt den Fehlerzustand.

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

**Was das Captcha überspringt.** Passkeys und [Anmeldeanbieter](sign-in-providers.md) (Keycloak, Google, Microsoft, ...) melden ohne Captcha an, ebenso der Abschluss einer Registrierung über einen Anmeldeanbieter: Der Anbieter hat die Person schon geprüft, und dieser Weg lässt sich nicht fälschen.

## Bei Web-Komponenten

[Anonyme Web-Komponenten](../web/web-components.md#anonyme-nutzung) auf fremden Websites können vor dem Absenden eines Formulars ein Captcha verlangen. Die Wahl *Captcha bei Web-Komponenten* (Einstellung `Captcha.Widgets`, nur global, Standard aus) bestimmt den Anbieter; ein mit `AllowWidgetAnonymous(captcha: true)` geöffneter Endpunkt will dann sein Token im Header `X-Captcha-Token` und antwortet sonst `400` mit dem Code `captcha_failed` und dem `failure`. Die Komponente holt das Token mit `CaptchaTokenAsync()`: Das Widget des Anbieters öffnet sich in einem Dialog über der Seite, in Sprache und Farbmodus der Komponente (reCAPTCHA v3 zeigt keines), und ein Token gilt für eine Anfrage. Beim Proof of Work zeigt der Dialog den Fortschritt und den Haken und schließt sich selbst; `cw.js` löst in einem Worker, den es aus einem Blob erzeugt, und auf einer Website, deren Policy das verbietet (`worker-src`), auf der Seite in kleinen Häppchen. Die Website-Prüfung läuft zuerst, eine abgelehnte Website kostet also nie einen Aufruf beim Anbieter. Aufrufer mit Schlüssel oder Anmeldung überspringen die Website-Prüfung, nicht aber das Captcha. Tragen Sie die Domains der Websites auch beim Anbieter ein, und denken Sie daran, dass die Anbieter externe Dienste sind: Das Captcha bleibt optional. Der Proof of Work braucht beides nicht: keine Domain zum Eintragen, keine Origin in der Policy der Website.

![Der Dialog einer Web-Komponente mit dem gelösten Proof of Work auf einer fremden Website](../assets/screenshots/captcha-pow-widget-light.webp){ .shot loading=lazy }

## Wenn der Anbieter nicht prüfen kann

Ein Anbieter, der nicht innerhalb von 5 Sekunden antwortet, mit Ratenbegrenzung (429), einem Serverfehler oder etwas Unerwartetem antwortet oder die Konfiguration ablehnt (*Falsch konfiguriert*, als Fehler protokolliert: seine Fehlercodes nennen den geheimen Schlüssel, den API-Schlüssel oder den Websiteschlüssel), und eine gewählte Konfiguration, die nicht gefunden oder gelesen werden kann: Alle lehnen Anmeldungen, Registrierungen und die Formulare anonymer Web-Komponenten standardmäßig ab (fail closed). Der Schalter **Formulare durchlassen, solange das Captcha nicht prüfbar ist** (`Captcha.FailOpen`) lässt sie stattdessen durch; das Sicherheitsprotokoll vermerkt den Durchlass mit `Succeeded` true, dem Grund `CaptchaFailed` und `failOpen: true`. Solange er an ist, kommen Bots mit allen anderen durch, wann immer der Anbieter ausfällt oder die Schlüssel falsch sind; schalten Sie ihn also nur ein, um einen Ausfall zu überbrücken. Abgelehnte Tokens bleiben in jedem Fall abgelehnt, ebenso jeder andere Client-Fehler des Anbieters (ein 400 für ein kaputtes oder überlanges Token): Ein Bot kann kein Token wählen, das die Prüfung als Ausfall zählen lässt.

Der Proof of Work fällt nicht aus: Der Auth-Server prüft ihn selbst. Nur eine Konfiguration ohne ihren Schlüssel (eine beschädigte Einstellung) zählt als *Falsch konfiguriert*.

Mit Redis übernimmt der Auth-Server eine gespeicherte Änderung (den Schalter, einen anderen Anbieter, *Keine*) sofort, ohne Redis innerhalb einer Minute (siehe [Einstellungen](../modules/settings.md#einstellungen)).

**Notabschaltung.** Kann sich wegen eines kaputten Captchas niemand mehr anmelden (und damit auch niemand die Einstellungen ändern), setzen Sie den Konfigurationswert `Coworkee:Captcha:Disabled` auf dem Auth-Server auf `true` (Umgebungsvariable `Coworkee__Captcha__Disabled=true`) und starten ihn neu: Jedes Captcha ist aus, die Seiten zeigen kein Widget und die Policy nennt keinen Anbieter, bis der Wert entfernt ist. Der Auth-Server protokolliert für jede so übersprungene Prüfung eine Warnung.

## Einstellungen

| Einstellung | Bereiche | Bedeutung |
|---|---|---|
| `Captcha.SignIn` | Global, Mandant | die Anbieter-Konfiguration (ihre Id) der Passwort-Anmeldung; leer: keine |
| `Captcha.Registration` | Global, Mandant | die Anbieter-Konfiguration der Registrierung; leer: keine |
| `Captcha.Widgets` | Global | die Anbieter-Konfiguration der Formulare anonymer Web-Komponenten; leer: keine |
| `Captcha.FailOpen` | Global | `false` (Standard) lehnt ab, solange der Anbieter nicht prüfen kann; `true` lässt durch |
| `Captcha.Providers` | Global | die Anbieter-Konfigurationen, mit dem Data Protector der Einstellungen als eine geheime Einstellung verschlüsselt; die allgemeine Einstellungs-API antwortet nur mit *gesetzt*, nur die Captcha-API ändert sie |

Die Einstellungsgruppe *Captcha* gehört zur Seite *Anmeldung*, daher lassen die allgemeinen Einstellungsseiten sie weg.

**Mandanten.** Die eigene Wahl eines Mandanten gilt, wo die Seite den Mandanten kennt, und ein leerer Wert eines Mandanten erbt die globale Wahl (er schaltet das Captcha nie ab). Die Anmeldeseite läuft, bevor jemand angemeldet ist, und kennt keinen Mandanten; sie nimmt daher immer die globale Wahl. Die Registrierung legt Konten im System-Mandanten an und nimmt dessen eigene Wahl, sonst die globale. Verschiedene Captchas je Mandant auf derselben Anmeldeseite brauchen einen Hinweis auf den Mandanten, den die Seite heute nicht hat (zum Beispiel einen Hostnamen je Mandant).

## Content Security Policy

Die Seiten des Auth-Servers erlauben nur ihre eigenen Skripte. Eine Seite, die ein Widget zeigt, ergänzt die Origins genau dieses Anbieters (Script-, Frame-, Connect- und Style-Quellen, wie seine Dokumentation sie nennt); Seiten ohne Captcha und alle Seiten, solange das Captcha aus ist, nennen gar keinen Anbieter. Der Proof of Work ergänzt keine Origin: Sein Worker `/auth-assets/pow-worker.js` kommt vom Auth-Server, den `script-src 'self'` abdeckt. Die Policy der App bleibt, wie sie ist, da der Test in der Verwaltung auf dem Auth-Server läuft.

## API

Systemadministratoren des System-Mandanten mit `Settings.Manage` (andere Mandanten bekommen `403`; nie dem Assistenten oder MCP angeboten, da die Anfragen Schlüssel tragen):

| Endpunkt | |
|---|---|
| `GET /api/v1/captcha/providers` | die Konfigurationen: Id, Name, Typ, Websiteschlüssel, `hasSecret`, Mindestwert, aktiv, Schwierigkeit; nie der geheime Schlüssel |
| `POST /api/v1/captcha/providers` | legt eine an (`CaptchaProviderRequest`: Name, Typ, Websiteschlüssel, geheimer Schlüssel, Mindestwert, aktiv, `difficulty` für den Proof of Work, der keine Schlüssel nimmt); antwortet mit ihrer Id |
| `PUT /api/v1/captcha/providers/{id}` | ändert eine; ein leerer geheimer Schlüssel behält den gespeicherten (nicht bei einem Typwechsel); ein Proof of Work behält seinen erzeugten Schlüssel |
| `DELETE /api/v1/captcha/providers/{id}` | `409`, solange eine Wahl (global oder eines Mandanten, auch *Captcha bei Web-Komponenten*) sie nennt |
| `POST /api/v1/captcha/providers/{id}/test` | prüft ein gelöstes Token (`{ "token": "..." }`) und antwortet mit `succeeded`, `failure` und `score` |
