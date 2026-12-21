# PDF-Werkzeuge (Stirling-PDF)

[Stirling-PDF](https://www.stirlingpdf.com/) ist eine selbst gehostete Web-App mit über 50 PDF-Werkzeugen: zusammenfügen, teilen, drehen, komprimieren, von und nach Office und Bildern umwandeln, OCR, signieren, schwärzen, Wasserzeichen und mehr. `options.UseStirlingPdf()` startet es neben der App für die Benutzer. Die Dateien werden auf deinen Servern verarbeitet und nicht aufbewahrt.

Es ist ein Werkzeug für Menschen, keine Render-Engine: Die PDF-Vorlagen der App rendert weiter Gotenberg ([PDF-Vorlagen](../modules/pdf.md)).

## Einschalten

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseStirlingPdf());
```

`coworkee new --stirling-pdf`, `coworkee add stirlingPdf` (und `coworkee remove stirlingPdf`), die Option `"stirlingPdf": true` einer Spec und die Karte *PDF-Werkzeuge (Stirling-PDF)* im Studio tun dasselbe. Standardmäßig ist es aus. `UseStirlingPdf(stirling => ...)` bekommt den Container zum Anpassen, etwa ein anderes Image-Tag oder weitere OCR-Sprachen:

```csharp
options.UseStirlingPdf(stirling => stirling
    .WithImageTag("3.6.1-fat")
    .WithBindMount("./tessdata", "/usr/share/tessdata"));
```

Was der App-Host startet:

| Ressource | |
|---|---|
| `stirlingpdf` | Stirling-PDF (Image `stirlingtools/stirling-pdf:3.6.1`, `CoworkeeApp.StirlingPdfImage`/`StirlingPdfTag`, die Standardvariante mit Tesseract und OCRmyPDF, ohne die KI-Engine von `-fat`). Kein Volume: Es hält nichts, was sich aufzubewahren lohnt |
| `stirlingpdf-signin` | oauth2-proxy davor, nur mit Auth-Server (siehe [Anmeldung](#anmeldung)) |

Der App-Host schaltet ab, was Stirling nach außen sendet oder selbst nachfragt: `SECURITY_ENABLELOGIN=false` (der Proxy entscheidet, wer hereinkommt), `SYSTEM_ENABLEANALYTICS`, `SYSTEM_ENABLEPOSTHOG` und `SYSTEM_ENABLESCARF` auf `false` (keine Nutzungsdaten), `SYSTEM_SHOWUPDATE=false` (keine Update-Prüfung; das Tag ist fest), `SYSTEM_ENABLEFEEDBACK=false` (kein Feedback an Stirling) und `SYSTEM_SHOWSETTINGSWHENNOLOGIN=false` (ohne seine Anmeldung sähe jeder Benutzer die Server-Einstellungen). Der Proxy reicht sein Sitzungs-Cookie an Stirling weiter, und es wächst mit den Berechtigungen eines Administrators (7 KB): `SERVER_MAX_HTTP_REQUEST_HEADER_SIZE=64KB` hebt Stirlings Grenze von 8 KB für den Request-Header an, die diesen Benutzer sonst mit 431 abweist.

![Die Karte PDF-Werkzeuge (Stirling-PDF) im Coworkee Studio, über den Filter gefunden](../assets/screenshots/studio-pdf-tools-light-de.webp)

## Anmeldung

Stirling-PDF bietet die Anmeldung über OAuth2/OIDC im kostenlosen Plan, der ist aber auf 5 Benutzer begrenzt, und jeder, der sich anmeldet, wird ein Benutzer von Stirling ([Pläne und Lizenzen](https://docs.stirlingpdf.com/Server/Licensing/Plans-and-Licences/)). Deshalb macht es die App wie bei den Tools ohne Single Sign-on: Stirling läuft mit abgeschalteter Anmeldung und ist nur über oauth2-proxy (`stirlingpdf-signin`) erreichbar, der den Browser am Auth-Server der App anmeldet ([Tools melden sich am Auth-Server an](aspire.md#tools-melden-sich-am-auth-server-an)). Es gibt keine Benutzergrenze und keine Lizenz.

Anders als bei den Administrator-Tools lässt der Client `{app}-stirlingpdf` nicht nur die Administratoren des System-Mandanten herein: Er trägt `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), und der Auth-Server lässt Benutzer jedes Mandanten herein, die diese Berechtigung haben, über eine Rolle, eine Gruppe oder eine eigene Zuweisung. Der Proxy erneuert seine Sitzung alle fünf Minuten, und bei jeder Anmeldung und Erneuerung liest der Auth-Server die Berechtigung aus der Datenbank, nicht aus seinem Cache: Wer die Berechtigung verliert, verliert die PDF-Werkzeuge bei der nächsten Erneuerung, binnen fünf Minuten, auch wenn die Änderung in einem anderen Prozess geschah und kein Redis dem Auth-Server davon erzählt hat. Ein Client mit `Permission` und `SystemAdministratorsOnly` braucht beides.

| | |
|---|---|
| Berechtigung | `PdfTools.Use` (`Coworkee.Contracts.Pdf.PdfToolsPermissions.Use`), Gruppe *PDF-Werkzeuge*. API und Auth-Server definieren sie nur, solange der App-Host Stirling aufführt (`Coworkee:Services:stirlingpdf-signin:Url`), Apps ohne es sehen also keine neue Berechtigung. Die Administratorrolle hat sie wie jede Berechtigung; anderen Rollen gibst du sie unter *Administration > Rollen* |
| Navigation | kein eigener Eintrag: Benutzer öffnen ein PDF der App aus der Dateiansicht in den PDF-Werkzeugen ([Ein PDF öffnen](#ein-pdf-offnen)). Wer als Administrator einen Eintrag möchte, legt im [Navigationseditor](../ui/client.md#navigationseditor) einen Link auf `/api/v1/pdf-tools` an; die Adresse schickt Benutzer mit der Berechtigung zu Stirling |
| Seite Dienste | Administratoren finden es unter *Administration > System > Dienste* als *PDF tools*, mit seinem Zustand |

Alle, die hereinkommen, arbeiten als der eine (anonyme) Benutzer von Stirling: Stirlings eigene Einstellungen sind gemeinsam. Ohne Auth-Server (etwa ein lokaler Lauf nur mit Keycloak) ist Stirling unter seiner lokalen Adresse offen; ein Deployment lässt es dann weg.

![Stirling-PDF nach der Anmeldung: seine Startseite, ohne eigene Anmeldung](../assets/screenshots/stirling-home-light.webp){ .shot loading=lazy }

Administratoren sehen den Zustand auf der Seite Dienste:

![Die Seite Dienste mit dem Eintrag PDF tools](../assets/screenshots/stirling-services.webp){ .shot loading=lazy }

## Ein PDF öffnen

Jede Dateiansicht der App (`MudExFileDisplay`: die Dateivorschau, Anhänge, Dokumente) bietet Benutzern mit `PdfTools.Use` für ein PDF *In PDF-Werkzeugen öffnen* an. Die Aktion öffnet einen neuen Tab, in dem das Dokument schon in Stirling liegt, bereit für seine Werkzeuge; sie ist kein Betrachter der App. Ohne Stirling im App-Host gibt es die Berechtigung nicht, also sieht niemand die Aktion.

Stirling hat keine Adresse, die ein Dokument öffnet, also bringt die App eine mit:

1. Der Klick öffnet sofort einen neuen Tab (kein Popup-Blocker hält ihn auf) und fragt `GET /api/v1/pdf-tools/open` nach der Adresse von Stirlings Seite `coworkee-open.html` (Benutzer ohne die Berechtigung bekommen 403).
2. Der Tab geht dorthin, durch den Anmelde-Proxy (beim ersten Mal mit seiner Anmeldung am Auth-Server), und die Seite meldet der App, dass sie bereit ist.
3. Die App liest die Datei mit der Sitzung des Benutzers und schickt sie mit `postMessage` nur an den Ursprung dieser Seite; die Seite nimmt sie nur von dem Fenster, das sie geöffnet hat, und gibt sie Stirlings eigenem Dateifeld in einem Frame desselben Ursprungs. Die Adressleiste zeigt danach Stirling, das Dokument bleibt in Stirlings Dateiliste dieses Browsers.

Der App-Host schreibt die Seite in den Container, bevor Stirling startet (`CoworkeeApp.StirlingPdfOpenPage`, aus der Umgebungsvariable `COWORKEE_PDF_OPEN`, ausgeliefert aus `/customFiles/static`): kein Volume, lokal und in jedem Deployment gleich. Danach startet er das Startskript des Images (`tini -- /scripts/init.sh`); ein eigenes Image oder Tag in `UseStirlingPdf(...)` braucht dasselbe Startskript.

Die Aktion ist eine `MudExFileAction` von MudBlazor.Extensions in den Diensten des Clients, die jede `MudExFileDisplay` in ihrem Menü zeigt (auch in Dialogen, Zip-Archiven und der Dateiverwaltung); für eine Datei, die aus einem Stream angezeigt wird, gibt sie Stirling die Blob-Adresse der Seite. Eigene Dateiaktionen registriert eine App genauso:

```csharp
builder.Services.AddScoped(sp => new MudExFileAction
{
    Label = "An das Archiv senden",
    Icon = Icons.Material.Outlined.Archive,
    Condition = MudExFileAction.ForContentTypes("application/pdf"),
    OnClick = file => sp.GetRequiredService<ArchiveApi>().SendAsync(file.Url, file.FileName),
});
```

Aus eigenem Code: `PdfToolsFileAction` (Client, scoped) hat `AppliesTo(contentType, fileName)`, `FileAction` und `OpenAsync(url, fileName)` für eine Adresse, die der Browser lesen darf.

![Das Menü eines PDFs in der Dateianzeige mit In PDF-Werkzeugen öffnen, dunkel (Mint)](../assets/screenshots/pdf-tools-file-action-dark.webp){ .shot loading=lazy }

![Ein PDF der App in den PDF-Werkzeugen geöffnet: Stirling mit dem Dokument in seinem Betrachter und seinen Werkzeugen daneben](../assets/screenshots/stirling-opened-pdf-light.webp){ .shot loading=lazy }

## Sicherheit

Stirling läuft ohne seine Anmeldung, also schließt der App-Host, was Benutzer verschiedener Mandanten nicht erreichen sollen (geprüft mit 3.6.1):

- **Kein serverseitiges Laden von Adressen.** URL zu PDF ist aus und entfernt (`SYSTEM_ENABLEURLTOPDF=false`, `ENDPOINTS_TOREMOVE=url-to-pdf`; Stirling nennt es nur für interne Nutzung), HTML- und Markdown-Umwandlungen laden keine entfernten Ressourcen (`SYSTEM_HTML_URLSECURITY_LEVEL=MAX` mit leerer Erlaubnisliste), die Signaturprüfung holt keine Zertifikate aus dem Netz (`SECURITY_VALIDATION_ALLOWAIA=false`).
- **Keine gemeinsamen Automatisierungen.** Stirling hält gespeicherte Richtlinien (Automatisierungen), ihre Quellen und Verarbeitungsordner auf dem Server in einem Speicher für alle und lässt jeden ohne seine Anmeldung hineinschreiben: Die Gruppe Automation ist entfernt (`ENDPOINTS_GROUPSTOREMOVE=Automation`), und der Anmelde-Proxy beantwortet `/api/v1/policies`, `/api/v1/sources` und `/api/v1/processing-folders` mit 404 (`CoworkeeApp.StirlingPdfBlockedPaths`). Die Dokumentaufnahme ist aus (`DOCPARSE_ENABLED=false`).
- **Verwaltung und Einstellungen bleiben zu.** Ohne seine Anmeldung verweigert Stirling seine Verwaltungs- und Einstellungsendpunkte (`/api/v1/admin/...`, Benutzer, Teams, Lizenz, Datenbank: 403), und der Analyse-Schalter ist durch die Umgebung festgelegt; niemand ändert den Server darüber.

Ändere diese Einstellungen in `UseStirlingPdf(stirling => ...)` nur für eine Installation, deren Benutzer alle dasselbe Stirling und sein Netz erreichen dürfen.

## Deployment

Stirling-PDF kommt mit Auth-Server zu jedem Ziel mit (`--without stirlingpdf` lässt es weg). Nur der Proxy bekommt eine öffentliche Adresse.

| Ziel | |
|---|---|
| Docker Compose | `stirlingpdf-signin` lauscht auf `127.0.0.1:8108` für den Reverse Proxy davor (`<app>-stirlingpdf-signin-url`); Stirling bleibt im Compose-Netz |
| Azure Container Apps | der Proxy ist der externe Ingress (`https://stirlingpdf-signin.<Domain der Umgebung>`), Stirling intern, ein Replikat mit 1 CPU und 2 GiB (Java mit LibreOffice und OCRmyPDF; seine Doku empfiehlt 4 GB für starke Nutzung: in `UseStirlingPdf(...)` erhöhen) |
| Kubernetes | der Container und der Proxy wie die anderen Tools |

Der Proxy wartet bis zu fünf Minuten auf eine Antwort (`OAUTH2_PROXY_UPSTREAM_TIMEOUT=300s`), genug für OCR großer Scans.

## Grenzen

- Keine Anmeldung pro Benutzer in Stirling: keine eigenen Einstellungen je Benutzer, keine gespeicherten Automatisierungen (siehe [Sicherheit](#sicherheit)), kein URL zu PDF.
- Eine Instanz für alle Mandanten; die Dateien werden nicht gespeichert, aber alle mit der Berechtigung nutzen dasselbe Stirling.
- Das Image-Tag ist fest (`3.6.1`); teste ein neues Tag, bevor du es setzt.
