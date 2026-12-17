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

Der App-Host schaltet ab, was Stirling nach außen sendet oder selbst nachfragt: `SECURITY_ENABLELOGIN=false` (der Proxy entscheidet, wer hereinkommt), `SYSTEM_ENABLEANALYTICS`, `SYSTEM_ENABLEPOSTHOG` und `SYSTEM_ENABLESCARF` auf `false` (keine Nutzungsdaten), `SYSTEM_SHOWUPDATE=false` (keine Update-Prüfung; das Tag ist fest), `SYSTEM_ENABLEFEEDBACK=false` (kein Feedback an Stirling) und `SYSTEM_SHOWSETTINGSWHENNOLOGIN=false` (ohne seine Anmeldung sähe jeder Benutzer die Server-Einstellungen).

## Anmeldung

Stirling-PDF bietet die Anmeldung über OAuth2/OIDC im kostenlosen Plan, der ist aber auf 5 Benutzer begrenzt, und jeder, der sich anmeldet, wird ein Benutzer von Stirling ([Pläne und Lizenzen](https://docs.stirlingpdf.com/Server/Licensing/Plans-and-Licences/)). Deshalb macht es die App wie bei den Tools ohne Single Sign-on: Stirling läuft mit abgeschalteter Anmeldung und ist nur über oauth2-proxy (`stirlingpdf-signin`) erreichbar, der den Browser am Auth-Server der App anmeldet ([Tools melden sich am Auth-Server an](aspire.md#tools-melden-sich-am-auth-server-an)). Es gibt keine Benutzergrenze und keine Lizenz.

Anders als bei den Administrator-Tools lässt der Client `{app}-stirlingpdf` nicht nur die Administratoren des System-Mandanten herein: Er trägt `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), und der Auth-Server lässt Benutzer jedes Mandanten herein, die diese Berechtigung haben, über eine Rolle, eine Gruppe oder eine eigene Zuweisung. Der Proxy erneuert seine Sitzung alle fünf Minuten; wer die Berechtigung verliert, verliert die PDF-Werkzeuge binnen Minuten.

| | |
|---|---|
| Berechtigung | `PdfTools.Use` (`Coworkee.Contracts.Pdf.PdfToolsPermissions.Use`), Gruppe *PDF-Werkzeuge*. API und Auth-Server definieren sie nur, solange der App-Host Stirling aufführt (`Coworkee:Services:stirlingpdf-signin:Url`), Apps ohne es sehen also keine neue Berechtigung. Die Administratorrolle hat sie wie jede Berechtigung; anderen Rollen gibst du sie unter *Administration > Rollen* |
| Navigation | der Eintrag *PDF-Werkzeuge* für alle mit der Berechtigung; er öffnet `/api/v1/pdf-tools`, das den Browser zu Stirlings Adresse schickt, in einem neuen Tab |
| Seite Dienste | Administratoren finden es unter *Administration > System > Dienste* als *PDF tools*, mit seinem Zustand |

Alle, die hereinkommen, arbeiten als der eine (anonyme) Benutzer von Stirling: Stirlings eigene Pipelines und Einstellungen sind gemeinsam. Ohne Auth-Server (etwa ein lokaler Lauf nur mit Keycloak) ist Stirling unter seiner lokalen Adresse offen; ein Deployment lässt es dann weg.

## Deployment

Stirling-PDF kommt mit Auth-Server zu jedem Ziel mit (`--without stirlingpdf` lässt es weg). Nur der Proxy bekommt eine öffentliche Adresse.

| Ziel | |
|---|---|
| Docker Compose | `stirlingpdf-signin` lauscht auf `127.0.0.1:8108` für den Reverse Proxy davor (`<app>-stirlingpdf-signin-url`); Stirling bleibt im Compose-Netz |
| Azure Container Apps | der Proxy ist der externe Ingress (`https://stirlingpdf-signin.<Domain der Umgebung>`), Stirling intern, ein Replikat mit 1 CPU und 2 GiB (Java mit LibreOffice und OCRmyPDF; seine Doku empfiehlt 4 GB für starke Nutzung: in `UseStirlingPdf(...)` erhöhen) |
| Kubernetes | der Container und der Proxy wie die anderen Tools |

Der Proxy wartet bis zu fünf Minuten auf eine Antwort (`OAUTH2_PROXY_UPSTREAM_TIMEOUT=300s`), genug für OCR großer Scans.

## Grenzen

- Keine Anmeldung pro Benutzer in Stirling: keine eigenen Pipelines oder Einstellungen je Benutzer.
- Eine Instanz für alle Mandanten; die Dateien werden nicht gespeichert, aber alle mit der Berechtigung nutzen dasselbe Stirling.
- Das Image-Tag ist fest (`3.6.1`); teste ein neues Tag, bevor du es setzt.
