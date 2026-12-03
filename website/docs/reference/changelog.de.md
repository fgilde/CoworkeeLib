# Änderungsprotokoll

Änderungen, die in Apps auf Basis von Coworkee Handlungsbedarf auslösen. Neueste zuerst.

## Unveröffentlicht

### Geändert

- Navigation: *Administration > Identität* nennt *Rollen* vor *Gruppen* (Benutzer, Rollen, Gruppen, ...). Eine unter *Administration > Navigation* angeordnete Navigation behält ihre eigene Reihenfolge.

### Behoben

- Backup-Seite: *Backup hochladen* und *Backup erstellen* stehen in einer ausgerichteten Reihe; die Upload-Schaltfläche hatte eine eigene Ablagezone über sich. Eine Backup-Datei, die irgendwo auf der Aktionsreihe oder der Liste abgelegt wird, wird hochgeladen; ein gestrichelter Rahmen und ein Hinweis zeigen, wohin. Die Seite streamt die Datei an die API, statt sie erst in den Speicher zu lesen.
- Lokale Kopien: Der Dialog eines Sets nutzt für *Lokale Kopie* und *Standardmodus* die Auswahl von MudBlazor. `MudExSelect` von MudEx (9.14) validiert 30 ms nach einer Auswahl im Thread-Pool; wo nicht in einem einzigen Thread gerendert wird (bUnit, Blazor Server), lief das gegen das Rendern des Formulars, das dann mit einer `NullReferenceException` in `EditContext.GetValidationMessages` abbrach (ein instabiler Test in der CI).
- Virenscan: Eine App, die `Coworkee.Storage` selbst verdrahtet (das Template mit Azure-Blob-Speicher ersetzt das Storage-Modul), behält ClamAV. Der Scanner gehörte zum Storage-Modul und fiel mit ihm weg: Kein Container startete, die Dienste bekamen kein `ConnectionStrings:antivirus`, Uploads blieben ungescannt. Er wird jetzt für jeden Dienst mit Coworkee.Storage eigenständig verdrahtet.
- Services-Seite: Die OpenTelemetry-Collectoren (von Grafana und SigNoz) stehen nicht mehr auf *Unreachable*. Die Seite nahm ihren ersten Endpunkt, OTLP über gRPC, der keine einfache Anfrage beantwortet; jetzt nimmt sie ihren OTLP-über-HTTP-Endpunkt (gRPC-Endpunkte zuletzt).
- Services-Seite: Während die Tools der App starten, meldet sie für die App oder AspireUI nicht mehr *did not answer, its services are missing*. Die Proben liefen durch die Resilience-Handler, die die Service-Defaults jedem Client geben; fehlgeschlagene Proben öffneten den Circuit Breaker, jede weitere Probe warf `BrokenCircuitException`, und die ganze Quelle galt als nicht erreichbar. Der Probe-Client läuft jetzt ohne sie und zeigt jeden Dienst mit seinem eigenen Zustand.
- SigNoz startet lokal wieder (Nextended.Aspire.Hosting.SigNoz 10.1.72): Ohne Daten-Volume brach es mit *unable to open database file* ab, das Image hat keinen Ordner für seine SQLite-Datei.
- RabbitMQ-Verwaltungsoberfläche: Die Anmeldung am Auth-Server endet auf Azure nicht mehr mit *Not authorized*. RabbitMQ lehnte beim Laden der Schlüssel des Auth-Servers das Wildcard-Zertifikat der Container-Apps-Umgebung ab (`hostname_check_failed`); jetzt akzeptiert es Wildcard-Namen (`auth_oauth2.https.hostname_verification = wildcard`). Zum Übernehmen neu deployen.
- Studio: Die Vorlage *Alles* schaltet jeden Schalter des Optionskatalogs ein, auch später hinzugekommene (SigNoz war aus), und jede API-Referenz-Oberfläche (Swagger, Scalar und Redoc; keine war gewählt). Nur *git init* und der Teardown-Workflow bleiben aus.
- Datenfilter-Editor: eine über die API gespeicherte Regel auf einem Pfad über mehrere Navigationen (`Parent.Widget.Quantity`, `Parent.Brand.Id`) bekommt die Werteingabe ihres Typs (eine Zahl, die Zeilenauswahl eines Schlüssels, ...) statt eines Textfelds, dessen Zeichenkette das Speichern ablehnte. `GET /api/v1/data-filters/fields/{set}` nimmt solche Pfade (`?path=Parent.Brand.Id`) und listet sie mit aufgelöstem Typ, Referenz und Schutz. `ICoworkeeApi.GetDataFilterFieldsAsync` hat den Parameter `paths` vor dem Cancellation-Token: ein Aufruf, der ein Token per Position übergibt, benennt es (`cancellationToken:`).
- SDK-Downloads: README und Codebeispiele übernehmen eine weitergereichte Adresse nur, wenn sie eine ist: `X-Forwarded-Proto` `http` oder `https`, `X-Forwarded-Host` ein einfacher Host mit optionalem Port, `X-Forwarded-Prefix` ein einfacher Pfad nach der Regel der API-Dokumentation; alles andere (`shop.example.com@evil.example`, `//evil.example`) weicht dem eigenen Wert der Anfrage.

## 0.1.22 (2026-12-03)

### Geändert

- CMS-Seiten: ein Symbol aus der Auswahl wird gespeichert; die Spalte fasste 200 Zeichen und das SVG der meisten Material-Symbole ist länger, das Speichern antwortete mit `400`. `SaveCmsPageRequest.IconLength` ist jetzt 4.000: Apps mit `Coworkee.Cms` fügen eine Migration hinzu (`coworkee migrations add CmsIconLength`). Von Administratoren getippte Symbole (Navigation, App-Leiste, Seitensymbole, `NavIcons.Safe`) zeichnen den Namen eines Material-Symbols (`HelpOutline`, `Filled.Help`, `Icons.Material.Rounded.Help`) als sein SVG statt einer Lücke; ein einzelnes Wort, das kein Material-Symbol benennt, bekommt jetzt das Ersatzsymbol, Klassen eines Schriftsymbols mit Bindestrich oder Leerzeichen (`fas fa-home`) bleiben. Suchtreffer nehmen dieselben Namen (`NavIcons.Material`).
- Vorlage: die eigene Navigationsgruppe *Communication* der App, die nur *Chat* enthielt und Name und Symbol von *Administration > Kommunikation* wiederholte, ist entfernt; *Chat* ist wieder der Eintrag der Bibliothek auf oberster Ebene mit eigenem Symbol. Bestehende Apps können `.Place("/chat", Communication)`, `OrderGroup(Communication, …)` und `IconForGroup(Communication, …)` aus ihrer `{App}Navigation.cs` entfernen.
- Ratenlimits: Vor der Migration von `cw.RateLimits` antwortet jede Änderung einer Regel wie die Liste mit `409` (`rate_limits.table_missing`) statt mit einem 500; die Routen, die Limits im Request-Log und die Vorschau zeigen weiter die eingebauten Regeln, die gelten. Die erste Änderung einer eingebauten Regel speichert die Pipeline wie jede andere (zwei gleichzeitig gelingen weiterhin beide). Ein IPv6-Aufrufer zählt unter einem Limit je IP-Adresse je /64-Subnetz, eine abgebildete IPv4-Adresse als die IPv4-Adresse. Die Seite *Ratenlimits* weist auf volle Zähler im Speicher hin (`RateLimitingStatusDto.CountersFull`, `IRateLimitCounters.IsFull`).
- Data Protection: Zwei gleichzeitige Migrationsläufe legen unter einer Datenbanksperre einen Schlüssel des gemeinsamen Rings an (`DataProtectionKeyRing.EnsureCurrentKey` heißt jetzt `EnsureCurrentKeyAsync`). Eine geheime Einstellung, deren Schlüssel dieser Prozess nicht kennt, wird an der Schlüssel-ID der Nutzlast erkannt statt an einer englischen Fehlermeldung: Das Fehlerprotokoll sagt, ob der Schlüsselspeicher den Schlüssel hat (Dienst neu starten) oder nicht (die Dienste teilen den Schlüsselspeicher nicht).

### Behoben

- Code-Editor (CMS-Seiten, Mailvorlagen, Themes und jeder andere `CodeEditor`): die Vollbildansicht öffnete sich mit dem Text `_value` statt mit dem Inhalt, und ihre erste Änderung ersetzte den Inhalt durch diesen Text. Sie bearbeitet jetzt den Inhalt.
- Redoc: der Dunkelmodus-Schalter lädt die Seite im anderen Modus neu, statt ein zweites Redoc über dem ersten zu starten, das unsichtbar weiterlief (Redoc lässt sich nicht abbauen); im Rahmen des Entwicklerportals folgt die Adresse (`?theme=`). Der Pfeil von *Authorizations* ist im Dunkelmodus hell.
- API-Dokumentation: hinter einem Web-Host unter einer Path Base (`/app`) ruft *Try it out* von Swagger UI `/app/api/...` auf; das OpenAPI-Dokument nennt den weitergereichten Präfix (`X-Forwarded-Prefix`, nur ein einfacher Pfad) als Server statt der Path Base der API.
- CMS-Seiten: die Rollenliste nennt eine gewählte Rolle, die der Administrator nicht lesen kann, *Unbekannte Rolle* statt ihre ID zu zeigen; jede Meldung eines abgelehnten Speicherns ist ein Text der Bibliothek in allen Sprachen (die eigenen Meldungen von FluentValidation nannten das Feld englisch); zwei Speichervorgänge einer Seite im selben Augenblick antworten mit `409` wie eine veraltete `ExpectedVersion` statt mit `500` (`CmsPage.Version` ist ein Concurrency-Token, ohne Schemaänderung).
- App-Leiste: die Schaltfläche *Anmelden* für abgemeldete Besucher bleibt auf dem Telefon einzeilig; stattdessen wird der App-Name gekürzt (sie schrumpfte auf ihr längstes Wort und brach bei 390 px um).
- SDK-Downloads: Die Minute, die eine fehlgeschlagene Erzeugung festgehalten wird, überdauert eine stoppende App nicht mehr (ihr Timer endet mit der App). Eine beendete Erzeugung antwortet erst, wenn ihr temporärer Ordner entfernt ist (eine mit Zeitüberschreitung weiterhin sofort).
- Datenfilter-Editor: Ein Schlüsselfeld (`BrandId`, `Brand.Id`, der Schlüssel des Sets, eine verknüpfte Eigenschaft) wählt Zeilen des Sets, auf das es zeigt, nach ihrem Namen aus, statt getippte Guids als Chips zu nehmen, und früher gespeicherte Schlüssel erscheinen mit Namen; `DataFilterFieldDto.Reference` (`DataFilterReferenceDto`) nennt dieses Set. Filter dürfen Navigationspfade mit Schrägstrichen (`Brand/Name`) und über mehrere Navigationen nennen, wie ein OData-`$filter` sie liest; gespeichert werden sie mit Punkten in der Schreibweise des Modells. Siehe [Datenfilter](../features/data-filters.md#admin-oberflache).

## 0.1.20 (2026-12-02)

### Hinzugefügt

- Ratenlimits zur Laufzeit: Administratoren des System-Mandanten legen auf der neuen Seite *Ratenlimits* (*Administration > System*, Seitenschlüssel `rate-limits`, Berechtigung `RateLimits.Manage`) Regeln für eine Route, eine Policy oder alle API-Routen an: Limit, Zeitfenster von 1 s bis 1 Tag, festes oder gleitendes Zeitfenster, je Aufrufer oder je IP-Adresse, mehr für ausgewählte Rollen und Gruppen (die großzügigste Regel gewinnt, Zielgruppen-Regeln heben nur ein Limit für alle an), Schalter und Notiz. Die Seite listet jede Route der API mit ihren wirksamen Limits, zeigt vorab, was ein Benutzer bekommt, und aktualisiert sich live; Regeln gelten innerhalb von Sekunden auf jeder Instanz und teilen ihre Zähler über Redis (ohne Redis pro Instanz; solange Redis nicht antwortet, zählt jede Instanz selbst, nie ein 500). Begrenzte Routen senden die Header `RateLimit-Policy` und `RateLimit` (IETF-Entwurf). Das Request-Log zeigt die Limits jeder Route (Berechtigung `Audit.Requests`, System-Mandant), hebt `429`-Zeilen hervor und bietet *Limit für diese Route anlegen*. API `/api/v1/rate-limits`. Siehe [Rate Limiting](../security/rate-limiting.md).
- `CoworkeeDataTable.RowClassFunc`: zusätzliche CSS-Klassen pro Zeile; die Klasse `cw-row-error` der Bibliothek tönt eine Zeile in der Fehlerfarbe. Siehe [Datentabellen](../ui/data-table.md#zeilenklassen).
- Captcha bei der Passwort-Anmeldung und der Registrierung: Google reCAPTCHA v2 und v3, Cloudflare Turnstile, hCaptcha und Friendly Captcha. Systemadministratoren legen auf dem neuen Tab *Captcha* von *Administration > System > Anmeldung* Anbieter-Konfigurationen mit eigenen Schlüsseln an (der geheime Schlüssel verschlüsselt gespeichert, nie zurückgegeben) und wählen eine für die Anmeldung und eine für die Registrierung (Einstellungen `Captcha.SignIn`, `Captcha.Registration`, Global und Mandant); *Testen* zeigt das Widget vom Auth-Server (`/bff/captcha-test`, `/Account/CaptchaTest`) und das Urteil des Anbieters (*Bestanden*, *Abgelehnt*, *Falsch konfiguriert*, *Nicht verfügbar*). Der Auth-Server prüft das Token vor dem Passwort oder dem neuen Konto (5 s, fail closed, außer `Captcha.FailOpen`), protokolliert Ablehnungen als `CaptchaFailed` und ergänzt in seiner Content Security Policy nur die Origins des aktiven Anbieters; das Widget folgt in allen sieben Layouts Sprache und Farbmodus der Seite, und ein Formular mit ungelöstem Widget wird nicht abgeschickt. Passkeys, externe Anmeldungen und externe Registrierungen überspringen es. `Coworkee:Captcha:Disabled = true` schaltet jedes Captcha ab, wenn sich niemand anmelden kann. API `api/v1/captcha/providers` (System-Mandant, `Settings.Manage`). Nichts ändert sich, bis ein Anbieter gewählt ist. Siehe [Captcha](../security/captcha.md).
- API-Doku: Scalar (`/scalar`) und Redoc (`/redoc`, selbst gehostet, mit dunklem Theme) neben Swagger UI, als Satz mit Standard: `Coworkee:OpenApi:Uis` (Standard `swagger`) und `Coworkee:OpenApi:DefaultUi`. `/api-docs` führt zur Standardreferenz (`?reference` immer zur Referenz, für Clients ohne Portal), jede Oberfläche listet alle API-Versionen und bietet neben dem Bearer-Token ein Schema für API-Schlüssel (`X-Api-Key`). Template- und CLI-Optionen `--api-docs` und `--api-docs-default`, Studio-Karten, `coworkee add apiDocs scalar`. Siehe [API-Dokumentation](../web/http-api.md#api-dokumentation).
- Einstellung `Developer.PortalAccess` (global, *Angemeldet* oder *Öffentlich*): öffentliche Doku (Referenzen, Portal, OpenAPI-Dokumente, SDKs) für nicht angemeldete Besucher; sie probieren Anfragen mit einem API-Schlüssel aus, nie mit einer Sitzung. `SettingGroupBuilder.Add(..., choiceLabels:)` und `SettingDefinitionDto.ChoiceLabels` geben Auswahlwerten, die kein Text sind, ein englisches Label, das wie jeder Text übersetzt wird.
- Entwicklerportal (`/developer`, `Coworkee:OpenApi:Portal`): Basisadresse, Authentifizierung, die Referenzen mit eingebetteter Standardreferenz, SDK-Karten und die OpenAPI-Dokumente; Fehler der API erscheinen mit *Try again*. Das neue optionale Paket `Coworkee.Developer` erzeugt SDKs für TypeScript, C#, Python und Go mit Kiota im Prozess (`GET /api/v1/developer/sdks`, `GET /api/v1/developer/sdks/{language}?version=n`), zwischengespeichert pro Dokument-Hash, Sprache und Version, begrenzt in Zeit und Größe. Template- und CLI-Option `--developer-portal`, `coworkee add developerPortal`. Siehe [Entwicklerportal](../web/developer-portal.md).
- Redis Commander und RedisInsight neben dem Redis-Container: `options.UseRedisCommander()` und `options.UseRedisInsight()` (Aspires `WithRedisCommander`/`WithRedisInsight`, Images fest). Mit Auth-Server steht jedes hinter oauth2-proxy (`rediscommander-signin`, `redisinsight-signin`) für Administratoren des System-Mandanten; ohne lässt ein Deployment sie weg. Template-Optionen `--redis-commander` und `--redis-insight` (aus, mit `--redis`), Studio-Karten, `coworkee add redisCommander`. Siehe [Redis Commander und RedisInsight](../hosting/redis.md#redis-commander-und-redisinsight).
- `options.UseRabbitMq()`: der Broker von `Coworkee.EventBus.RabbitMq` mit Management-Plugin und Daten-Volume (auf Azure keinem, dort hält Azure Files Erlang vom Start ab: ein Neustart verliert die Queues), verdrahtet mit jedem Dienst, der das Paket hat. Mit Auth-Server meldet sich die Management-Oberfläche dort mit RabbitMQs eigenem OAuth 2.0 an (öffentlicher Client `{app}-rabbitmq`, Scope `rabbitmq-admin`, Audience `rabbitmq`, nur Administratoren des System-Mandanten) und wird wie ein Tool ausgerollt (`coworkee deploy --without rabbitmq` lässt sie weg, der Broker bleibt). Ihre OAuth-Konfiguration erreicht den Container als eine Zeile, und RabbitMQ prüft das Zertifikat des Auth-Servers gegen das CA-Bundle des Images. Die Management-Oberfläche auf Azure Container Apps ist erst nach dem ersten echten Deployment geprüft. Siehe [RabbitMQ](../hosting/aspire.md#rabbitmq).
- Die Weboberfläche von Prometheus hinter einem Anmelde-Proxy (`prometheus-signin`), wenn der AppHost Grafana und einen Auth-Server hat. WebDataStudio öffnet auch den Redis-Container (Verbindung `REDIS`).
- Systemstatus: Karten verlinken die Tools dahinter (`SystemStatusSection.Links`, `StatusLink`; ein Link als Button, mehrere als Menü mit Icon und Titel), nur Tools, die die App hat (`CoworkeeServicesOptions.ToolLinks`). Die Karte Datenbank verlinkt WebDataStudio, die Karte Cache WebDataStudio, Redis Commander und RedisInsight. Neue Karten *Nachrichtenbus* (RabbitMQ-Verbindung, Queue der App, Consumer, Dead Letters, Link zur Management-Oberfläche) und *Virenschutz* (clamd erreichbar, ClamAV-Version, Signaturen und ihr Datum; ClamAV hat keine Weboberfläche, daher kein Link). Siehe [Systemstatus](../features/blazor-ui.md#systemstatus).
- Seite Dienste: Icons für RabbitMQ, Prometheus, Grafana, WebDataStudio, Redis Commander, RedisInsight, SigNoz und Kibana; der AppHost gibt die Namen der Tools mit (`Coworkee:Services:{name}:Title`), sodass die Kacheln *Redis Commander* statt `rediscommander-signin` zeigen.
- `coworkee deploy --without` kennt `rediscommander`, `redisinsight`, `rabbitmq` und `prometheus`; Docker Compose bindet sie an `127.0.0.1:8099` bis `8102`.

### Geändert

- Rate Limiting: Die Policies (`auth`, `ai`, `apiKeys`, `upload`, `tokens`, `global`) sind jetzt eingebaute Regeln mit denselben Limits auf denselben Endpunkten, änderbar und zurücksetzbar; `Coworkee:RateLimiting` und `RequireCoworkeeRateLimit(policy)` bleiben, wie sie sind, die `429`-Problem-Details auch. Die neue Tabelle `cw.RateLimits` (Coworkee.Settings) hält die Regeln der Administratoren: eine Migration anlegen. Aufrufe mit API-Schlüssel zählen jetzt pro Schlüssel und Aufrufe eines Service-Clients pro Client, nicht mehr gegen den Benutzer oder die IP-Adresse. `/health`, `/alive` und `/metrics` und die Pfade darunter werden nie begrenzt, und ein eingerichtetes `Global` zählt keine Anfragen an SignalR-Hubs mehr (Long Polling sendet eine Anfrage pro Nachricht). Ohne Redis halten die Zähler im Speicher höchstens `MaxMemoryCounters` Aufrufer (100.000); darüber hinaus passieren neue Aufrufer ungezählt. Die Enums der Regeln gehen mit Namen über die Leitung und ins Audit-Log. Der Abschnitt Rate Limiting von *HTTP-APIs* ist auf eine eigene Seite umgezogen.
- Der Navigationseintrag *API* führt zu `/api-docs` statt `/swagger` und erscheint nur, solange die API den Besucher die Doku lesen lässt (`GET /api/v1/api-docs`); ein Host mit abgeschalteter Doku zeigt keinen toten Link mehr, der AirWorks-Client fragt genauso. Gespeicherte Navigations-Layouts und `Hide("/swagger")` funktionieren weiter (`CoworkeeNavItem.FormerHrefs`). Das Aspire-Dashboard verlinkt *API docs* (`/api-docs`).
- Die `servers` des OpenAPI-Dokuments nennen nur einen Pfad (`/` oder die Path Base), nicht mehr die absolute URL der API: Generierte Clients und Postman-Importe nehmen die Basisadresse aus ihrer eigenen Konfiguration, und ein Snapshot des Dokuments ändert sich einmal. Ein eigener Dokument-Transformer kann wieder eine absolute setzen, siehe [OpenAPI](../web/http-api.md#openapi).
- Der Web-Host verlangt `X-CSRF: 1` bei Schreibzugriffen mit der Sitzung über jede Weiterleitung der API, jetzt auch `/odata`, `/openapi` und die API-Doku, nicht nur `/api`; eine Anfrage mit eigenem API-Schlüssel geht ohne das Token der Sitzung durch und braucht keinen Header. Eigene Clients, die mit dem Sitzungs-Cookie über `/odata` schreiben, senden den Header.
- `ICoworkeeApi` hat die neuen Member `GetApiDocsAsync`, `GetDeveloperSdksAsync` und `GetSdkAsync`: eigene Implementierungen ergänzen sie.
- Apps, die `Coworkee.Developer` aufnehmen, unterdrücken zwei Advisories des Kiota-Builders in der `Directory.Build.props` (`GHSA-rm89-rhwj-9j92`, `GHSA-6gw6-rv2g-25mg`, Java- und PHP-Generatoren, die die Downloads nicht nutzen); `coworkee add developerPortal` schreibt sie.
- Seite Dienste: Der Status-Chip steht unter dem Titel der Kachel, lange Titel brechen um, statt in ihn zu laufen. Das Tool-Menü einer Statuskarte öffnet sich zur eigenen Karte hin.
- Der AppHost des Templates nimmt den Broker aus `options.UseRabbitMq()` statt `builder.AddRabbitMQ("rabbitmq")` und seinem Eintrag in `app.Modules` und referenziert `Aspire.Hosting.RabbitMQ` nicht mehr (Coworkee.Aspire bringt es mit). Bestehende AppHosts mit eigener Verdrahtung funktionieren weiter; `coworkee update` zeigt die Zeilen, die zu ersetzen sind.
- Ein Tool hinter einem Anmelde-Proxy wird nicht mehr an ihm vorbei verlinkt: Die Links *Manage (Commander)* und *Manage (Insights)* des Redis-Containers im Aspire-Dashboard entfallen, solange ein Proxy das Tool schützt.
- Einstellungen werden je Prozess eine statt fünf Minuten gecacht: Ein Prozess ohne Redis-Weitergabe (der Auth-Server ohne Redis) übernimmt eine gespeicherte Einstellung innerhalb einer Minute.
- Die Migrationen legen den ersten Data-Protection-Schlüssel an, bevor die Dienste starten: Auf einer neuen Datenbank legen API und Auth-Server nicht mehr je einen Schlüssel an und scheitern an den geheimen Einstellungen des anderen. Ein Schlüssel, der im Ring eines Dienstes fehlt, wird als Fehler mit der Ursache protokolliert. Siehe [Deployment](../hosting/deployment.md).
- `SystemStatusSection` hat den neuen letzten Parameter `Links`; Code, der den Record positionell zerlegt, bekommt einen Wert mehr.

## 0.1.19 (2026-12-01)

### Hinzugefügt

- CMS-Seiten: die optionalen Pakete `Coworkee.Cms` (Server, `CoworkeeCmsModule`) und `Coworkee.Client.Blazor.Cms` (Client, `AddCoworkeeCms(baseAddress, configure)`). Administratoren mit der neuen Berechtigung `Cms.Manage` schreiben Seiten in Markdown oder HTML unter *Administration → Benutzeroberfläche → Seiten*; jedes Speichern ist eine Version, jede Version lässt sich in der Vorschau ansehen und (als neue Version) wiederherstellen, und ein Speichern über eine neuere Version antwortet mit `409 Conflict`. Der Zugriff ist `Anonymous` (auch abgemeldet), `SignedIn`, `Roles` oder `Groups`; eine Seite öffnet unter `/pages/{slug}` (`CmsOptions.BasePath`), mit oder ohne Layout, und wird zu einem Eintrag in Navigation und Kopfzeile (Art `page`) und zu einem Link in der Fußzeile. Der Server rendert und bereinigt das HTML beim Speichern (Markdig, HtmlSanitizer); Lesezugriffe für Besucher antworten bei fehlenden und verborgenen Seiten gleichermaßen mit `404`. Neue Tabellen `cw.CmsPages` und `cw.CmsPageVersions`: Apps, die das Modul ergänzen, führen `coworkee add cms` aus, das die Migration `AddCms` anlegt. Template-Option `--cms` (standardmäßig aus). Siehe [CMS-Seiten](../modules/cms.md).
- Fußzeile von `CoworkeeLayout`: Module tragen Links mit `IFooterContributor` (`FooterLink`) bei; ohne Links wird nichts gerendert. Siehe [Client und Layout](../ui/client.md#fuzeile).
- `LayoutState` (scoped, `Coworkee.Client.Blazor.Components`): Mit `SetBare(true)` blendet eine Seite App-Leiste, Navigation, Fußzeile und Assistent aus wie mit `?embed=1`, bis der Benutzer zu einer anderen Seite wechselt.
- Bibliotheksseiten (`CoworkeePage`) dürfen eine Route mit einem Catch-all-Parameter beenden (`{*Slug}`); solche Routen werden nach allen anderen geprüft.

### Geändert

- Das Zielmenü der Kopfzeilen- und der Navigations-Seite heißt jetzt *Eintrag hinzufügen* (es bietet Berichte, CMS-Seiten und jeden anderen `INavigationTargetProvider` an) und zeigt unter dem Titel jedes Ziels dessen `NavigationTarget.Access`. Der Textschlüssel `Add report` ist jetzt `Add entry`; die Test-Ids `header-add-report` und `nav-add-report` sind jetzt `header-add-entry` und `nav-add-entry`, der Zugriffstext hat `{prefix}-pick-{kind}:{id}-access`.
- `CoworkeeLayout` injiziert `LayoutState` und `CoworkeeAppShell` injiziert `CoworkeePages`: bUnit-Tests, die das Layout oder die Shell ohne `AddCoworkeeClient` rendern, registrieren `Services.AddScoped<LayoutState>()` und `Services.AddSingleton<CoworkeePages>()`.
- Mit `CoworkeeClientOptions.AllowAnonymous = false` lässt die Shell abgemeldete Besucher Bibliotheksseiten mit `[AllowAnonymous]` öffnen (z. B. eine CMS-Seite, die für alle offen ist), statt sie zur Anmeldung zu schicken, auch wenn sie in der App navigieren; eigene `[AllowAnonymous]`-Seiten der App schicken weiterhin zur Anmeldung. Als Einrichtung ausgenommen sind nur `/setup` und seine eigenen Adressen (`/setup/...`, `/setup?...`); eine Adresse, die bloß mit `setup` beginnt (`/setupguide`), verlangt die Anmeldung wie jede andere.
- Die Regel für Symbole, die ein Administrator eingibt (ein Symbolschriftname oder einfache SVG-Formen), liegt jetzt in `Coworkee.Contracts.Navigation.IconMarkup.IsPlain`, damit der Server mit ihr prüft; `NavIcons.Safe` nutzt sie unverändert.
- `CoworkeeLayout` hält die Fußzeile auf kurzen Seiten am unteren Fensterrand (`.cw-main`, `.cw-page`); Seiten ohne Layout und eingebettete Seiten bleiben unverändert.

## 0.1.17 (2026-12-01)

### Hinzugefügt

- Navigationseditor unter *Administration → Benutzeroberfläche → Navigation* (`/admin/navigation`, `Settings.Manage`): Links wandern zwischen und innerhalb von Bereichen, werden umbenannt, mit Symbol versehen, ausgeblendet und mit *Sichtbar für…* beschränkt; Bereiche lassen sich anlegen, umbenennen, schachteln, verschieben und löschen. Gespeichert als globale Einstellung `Navigation.Items` (`NavigationSettings.Items`, `NavItemSetting`), live für alle angemeldeten Benutzer. Die `NavigationMenuOptions` im Code bleiben die Standards; eine leere Einstellung ist die bisherige Navigation. Siehe [Client und Layout](../ui/client.md#navigationseditor).
- *Sichtbar für…* nimmt Identitätsgruppen (Mitglieder der Gruppe oder einer Untergruppe) in Kopfzeile und Navigation. Es schränkt nur ein. Neu: die Regel `VisibleFor`, `GroupLineage` (scoped Client-Dienst, lädt bei den Identitäts-Signalen neu) und der Endpunkt `GET /api/v1/identity/groups/mine/lineage`.
- Berichte und eigene Links als Einträge der App-Leiste (*Bericht hinzufügen*, *Link hinzufügen* auf der Kopfzeilen-Seite) und der Navigation. Ein Berichtseintrag zeigt sich nur Benutzern, die den Bericht öffnen dürfen.
- `INavigationTargetProvider` und `NavigationTarget`: Ein Modul registriert eigene Arten von Einträgen (`art:id`); `Coworkee.Client.Blazor.Reporting` registriert `report`.

### Geändert

- `HeaderAccessDialog` ist durch `VisibleForDialog` in `Coworkee.Client.Blazor.Components` ersetzt (Berechtigungen und Gruppen). Nur die Test-Ids des Dialogs ändern sich: `header-access-dialog`, `header-access-apply` und `header-access-cancel` heißen jetzt `visible-for-dialog`, `visible-for-apply` und `visible-for-cancel`; `header-access`, `header-access-badge` und `header-access-summary` bleiben.
- `CoworkeeAppBar` und `CoworkeeNavMenu` injizieren `GroupLineage`: bUnit-Tests, die sie (oder ein Layout mit ihnen) ohne `AddCoworkeeClient` rendern, registrieren `GroupLineage` und seine Abhängigkeiten (`ICoworkeeApi`, `RealtimeClient`).
- Die Tooltips der Navigation sagen *Bereich*: Die Texte `Expand many groups` und `Expand one group at a time` heißen jetzt `Expand many sections` und `Expand one section at a time`.
- `HeaderItemSetting` hat die neuen optionalen Parameter `Groups` und `Link` (`HeaderLink`); ohne sie gespeicherte Werte gelten weiter.
- `NavigationEntry.Build(IEnumerable<CoworkeeNavItem>, NavigationMenuOptions, string?)` entfällt; `NavigationEntry.Build(IReadOnlyList<NavSection>, IEnumerable<NavEntry>, string?)` baut die angeordnete Navigation (siehe `NavigationItems`). `NavigationEntry` hat `NewTab`.

## 0.1.16 (2026-11-30)

0.1.15 kam nie vollständig auf NuGet an (der Push von `Coworkee.Cli` lief dreimal in das Standard-Timeout von 300 s, 13 Pakete fehlen); 0.1.16 ist dasselbe Release, veröffentlicht mit 20 Minuten Push-Timeout. Auf 0.1.16 aktualisieren.

### Hinzugefügt

- Einstellung `Groups.MembershipIncludesSubgroups` (*Mitgliedschaft umfasst die Untergruppen*, Bereiche `Global` und `Tenant`, Account-Modul), standardmäßig an wie bisher. Ist sie aus, ist `IGroupScope.AccessibleAsync` nur die Mitgliedschaften des Benutzers: Ein Mitglied einer Obergruppe P und ihres Kindes C arbeitet in genau P und C (Picker, *Alle meine Gruppen*, Datenfilter, Berichte und deren Freigabe, Exporte, lokale Kopien), nie in den anderen Kindern von P. Die Verwaltung bleibt, wie sie ist: Gruppenverwalter und Besitzer erreichen weiter die Untergruppen von P und deren Mitglieder, ebenso *Anmelden als*, Event-Ziele `Group(P)` und die Datenfilter von P auf C. Eine Änderung lädt Gruppen, Tabellen, Berichte und lokale Kopien aller angemeldeten Benutzer live neu. Eine App setzt ihren Standard mit `Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups` = `false`; ohne Account-Modul ein `ISubgroupMembershipSwitch` registrieren. Siehe [Identität](../features/identity.md#reicht-eine-mitgliedschaft-in-die-untergruppen).
- `GroupScopeState` folgt auch `global:permissions` (`RealtimeTopics.GlobalPermissions`).

### Behoben

- `GroupPickerField` und `UserPickerField` zeigen ein Gruppen- und ein Personensymbol statt des Kalenders der Datumsauswahl.

## 0.1.14 (2026-11-30)

### Geändert

- *Neuer Benutzer* wählt Gruppen im durchsuchbaren Gruppenbaum (der Baum lädt nach, eine Organisation mit Tausenden Gruppen funktioniert also) statt aus einer Liste von höchstens 200 vorgeladenen Gruppen. `NewUserMeta.Apply` nimmt `bool groupPicker` statt der Gruppen. Der Dialog zum Teilen von Berichten nutzt dieselbe neue Komponente `GroupPickerField`; `GroupTree` hat den Callback `NodeToggled` (die Gruppe, die ein Klick an- oder abgehakt hat).
- Der Gruppen-Reiter der Benutzerseite zeigt Mitgliedschaften als Chips und wählt Gruppen im gemeinsamen durchsuchbaren `GroupTree` (ersetzt die eigene Liste; das Filterfeld entfällt, der Baum hat seine Suche).
- `PermissionStore.Changed` wird nur noch gemeldet, wenn sich die Berechtigungsmenge oder `Unavailable` unterscheidet (oder bei `Reset()`), nicht mehr bei jedem Signal auf `tenant:permissions`. Eine Komponente, die darauf Rollen oder Gruppen neu geladen hat, abonniert `RealtimeTopics.TenantPermissions` selbst (`RealtimeSubscription`, entprellt).
- *Mitglied hinzufügen* im Reiter Mitglieder einer Gruppe hakt mehrere Benutzer auf einmal in der Benutzerauswahl an (nur Benutzer, die noch keine Mitglieder sind) und fügt sie mit einem Aufruf von `AddGroupMembersAsync` hinzu, statt eines Benutzers je Dialog.

### Behoben

- Seiten springen nicht mehr auf ihren ersten Tab zurück, wenn jemand Mitgliedschaften oder Rollen in der Organisation ändert.
- Rollen- und Gruppenfilter erreichen angemeldete Benutzer live: Rollen zuweisen, Gruppenmitglieder, Gruppenrollen, eine Gruppe verschieben und die aktive Rolle wechseln signalisieren auch `tenant:data-filters`, offene Tabellen, Berichte und lokale Kopien folgen also ohne Neuladen. Eine lokale Kopie, die für eine neue Partition verworfen wird, lässt die Tabellen, die sie zeigen, neu laden (sie behalten nicht mehr die Zeilen der alten Kopie). Lokale Kopien laden das Manifest einmal je Schwall dieser Signale (z. B. ein Gruppenimport, der jede Zeile speichert), und ein späteres Signal verwirft nicht mehr die Kopien, die eine Tabelle gerade für die neue Partition gestartet hat.
- Der Rollenwechsel in der App-Leiste folgt hinzugefügten und entfernten Rollen live, auch wenn die Berechtigungen des Benutzers gleich bleiben (z. B. eine Rolle, die nur einen Datenfilter trägt).
- `PermissionStore`: Ein HTTP-Timeout zählt als Server, der nicht antwortet (die zuletzt bekannten Berechtigungen bleiben, das Laden wird wiederholt), statt jede Berechtigungsprüfung bis zum Neuladen scheitern zu lassen.

### Hinzugefügt

- `IRealtimeTopicMapper.SignalsFor(entity)` (Standard: keine): Signale ohne Nutzdaten wie `IHasRealtimeSignals` für Entities, die einem nicht gehören.
- Optionen für `CoworkeeUserSelection`: `AllowAllMatching` (Standard `true`; `false` blendet *Alle, auf die der Filter passt* aus, der Wert sind nur die angehakten Benutzer, auf dem Server wird nichts gezählt), `Multiple` (Standard `true`; `false` behält einen Benutzer), `Required` und `Max` (öffentliches `Error`/`HasError` für Formulare), `SelectedIds`/`SelectedIdsChanged`. Bestehende Verwendungen verhalten sich wie bisher. Neu ist `UserPickerField`: ein Formularfeld (`Value` oder mit `Multiple` `Values`), das die Auswahl in einem Popup öffnet, nutzbar mit MudEx `RenderWith`; `Required` und `Max` machen ein umgebendes `MudForm` ungültig. `ODataPicker.Filter` schränkt die Zeilen ein, die ein Picker anbietet (*Benutzer hinzufügen* der Auswahl nutzt ihn); `GroupPickerField.Max` macht jetzt auch ein umgebendes `MudForm` ungültig. Siehe [Benutzer wählen in Blazor](../fundamentals/event-targets.md#benutzer-wahlen-in-blazor).

## 0.1.13 (2026-11-29)

### Geändert

- Die Gruppenauswahl ist exakt: `IGroupScope.ActiveAsync` liefert nur die ausgewählten Gruppen, eine Obergruppe allein ist nur diese Gruppe (nichts ausgewählt heißt weiter alle erreichbaren Gruppen; API-Schlüssel, MCP und Jobs ignorieren die Auswahl). `GroupSelection.Exact` und `ExportSchedule.GroupsExact` sind neue Spalten, eine Migration hinzufügen (`ExactGroupSelection`); der Seed wandelt gespeicherte Auswahlen und Zeitplan-Gruppen einmalig um und ergänzt ihre Untergruppen. Code, der darauf baute, dass `ActiveAsync` Untergruppen einschließt, prüfen. Wer den Zugriff auf eine gespeicherte Obergruppe verloren hat, aber noch eines ihrer Kinder erreicht, sieht danach den Teilbaum dieses Kindes; erneutes Auswählen der Gruppen behebt das.
- Eine neue Gruppe kommt in die gespeicherte Auswahl der Benutzer, die ihre Obergruppe und alle anderen Kinder der Obergruppe halten, nicht in die der Benutzer, die eine Obergruppe mit Kindern allein gewählt haben; eine ausgewählte Gruppe ohne Untergruppen zählt als ganzer Teilbaum, ihre erste Untergruppe kommt also hinzu. Nur das Anlegen fügt hinzu, das Verschieben einer Gruppe nicht (ebenso wenig der Gruppenimport).
- Einmalige Kosten nach dem Update: Der Umwandlungs-Seed legt die Untergruppen jeder gespeicherten Auswahl und jedes Zeitplans als eigene Zeilen an, und die Client-Entitätskopien (SQLite) von Benutzern mit einer Auswahl synchronisieren einmal neu.
- `GroupScopePicker`: *Alle auswählen* ohne Suche setzt die leere Auswahl („Alle meine Gruppen“), statt die gelisteten Zeilen anzuhaken, die im nachladenden Baum nur die obersten und geöffneten Gruppen waren; mit Suche fügt es die Treffer hinzu und bei eingeschaltetem *Untergruppen einbeziehen* und festen Knoten ihre Untergruppen. `GroupTree.Listed()` wird durch `Matches()` ersetzt (die Treffer der Suche, ohne Suche `null`).

### Hinzugefügt

- `GET /api/v1/identity/groups/{id}/subtree` und `ICoworkeeApi.GetGroupSubtreeIdsAsync` (Ids der Untergruppen im Zugriff); `GroupTree.IncludeSubgroups` und der wiederverwendbare `IncludeSubgroupsSwitch` („Untergruppen einbeziehen“, standardmäßig an, pro Benutzer gemerkt), im `GroupScopePicker` der App-Leiste.
- Reporting: Berichte über einen Gruppenbaum-Picker mit Gruppen teilen, der die gewählten Gruppen gegen die Grenze zählt (`SaveReportRequest.MaxGroups`, 100) und *Anwenden* darüber sperrt; das Widget-Vollbild lässt die Seitenleiste frei, schließt per Esc, Hintergrund oder Schaltfläche und animiert; Facetten, Dashboard und Berichtsliste laden nach einer Änderung der Gruppenauswahl neu. Siehe [Identity](../features/identity.md) und [Reporting](../modules/reporting.md).

## 0.1.12 (2026-11-29)

### Geändert

- Mandanten: `Tenant.AcceptsRegistrations` („Nimmt Registrierungen an“ auf der Mandantenseite) entfällt; das Feld wurde gespeichert, aber nie ausgewertet. Die Selbstregistrierung ist die Einstellung `Account.AllowRegistration` („Selbstregistrierung erlauben“ unter Anmeldung) und landet immer im System-Mandanten. `TenantRequest` und `CreateTenantRequest` verlieren ihren Parameter `AcceptsRegistrations`, `TenantRow` seinen letzten: Das Argument aus positionellen Aufrufen streichen. Die Spalte `cw.Tenants.AcceptsRegistrations` entfällt, eine Migration hinzufügen. Siehe [Identity](../features/identity.md).

## 0.1.11 (2026-11-28)

### Hinzugefügt

- OData: `IODataQueries.GetByKeyAsync<T>(route, set, key, query, ct)` liest einen Datensatz im Prozess wie `GET /{route}/{set}({key})`: Datenfilter, die nicht für Details gelten, entfallen für den Datensatz, die Sets, die er erweitert, behalten ihre Listenfilter. Er liefert ein `ODataQueryResult<T>` wie `QueryAsync` mit einer Zeile (typisiert in `Rows` oder `Shaped` mit `$select`/`$expand`; ohne Zählung, ohne Facetten), `NotFound` für eine fehlende oder verborgene Zeile. Siehe [OData](../web/odata.md#abfragen-im-code).
- Reporting: `NumberFormat.Decimal` („Zwei Nachkommastellen“) zeigt immer zwei Nachkommastellen; `WidgetOptions.ColumnOrder` ordnet die Wertspalten (eigene und Join-Werte) gruppierter Tabellen, in Tabelle, Mails und Arbeitsmappen, mit Nach-oben/unten im Widget-Panel. Siehe [Reporting](../modules/reporting.md).
- Setup: einmalige Seed-Schritte. `ClaimOnceAsync(tenantId, name, ct)` (Erweiterung auf `CoworkeeDbContext`, `Coworkee.Settings`) liefert beim ersten Mal je Mandant true (`null`: Host) und fügt eine Marker-Einstellung hinzu, die das Speichern des Seeds ablegt; false, wenn ein Marker mit beliebigem Wert existiert oder noch ungespeichert ist. Siehe [Seed-Contributors](../fundamentals/persistence.md#seed-contributors).
- Identity: `GET /api/v1/identity/groups/locked` (`GetLockedGroups`, `Identity.Groups.View`; Client `ICoworkeeApi.GetLockedGroupIdsAsync`) listet die eigenen obersten Gruppen des Aufrufers unter gruppenbezogener Verwaltung, leer für mandantenweite Aufrufer. Handgeschriebene Implementierungen von `ICoworkeeApi` (auch Fakes in Tests) müssen den Member ergänzen.

### Geändert

- OData: `IODataQueries` hat einen neuen Member, `GetByKeyAsync<T>`: eigene Implementierungen der Schnittstelle (auch Fakes in Tests) müssen ihn ergänzen.
- Reporting: Titel und Untertitel von Widgets mit `{currency}` sowie die Einheiten von Werten gruppierter Tabellen werden übersetzt (in Widgets und Mails): `ReportViews.WithSourceCurrency` und `ReportTableColumns.Format` nehmen ein optionales `translate`, das vor dem Einsetzen der Währung läuft. Berichtsseiten laden neu, wenn sich Datenfilter ändern (`DataFilterTopics.TenantChanged`, `Changed`).
- Identity: Mit gruppenbezogener Verwaltung lassen sich die eigenen obersten Gruppen eines beschränkten Verwalters (seine Mitgliedschaften, über denen keine andere Mitgliedschaft liegt) von ihm nicht verschieben, löschen oder mit anderen Rollen versehen, und Gruppen bleiben unter ihrer obersten Gruppe: `403 identity.root_group_locked` (`AdminReach.RootGroupLocked`). Umbenennen bleibt erlaubt; auch ein Mitglied jeder Gruppe ist gebunden, Inhaber von `ScopeAll` und Administratoren nicht. `AdminReach` bekommt `RootsAsync`, `RootOfAsync`, `ScopedGroupIdsAsync`, `CheckNotRootAsync` und `CheckMoveAsync`; `GroupDto` bekommt ein abschließendes `Locked` (positionelle Konstruktoraufrufe funktionieren weiter). Siehe [Berechtigungen](../security/permissions.md#gruppenbezogene-verwaltung).
- Datenfilter: Mit gruppenbezogener Verwaltung folgen die Gruppen- und die Rollenebene der Reichweite des Verwalters (`IDataFilterReach`, neu in `Coworkee.Application.Groups`; ohne Identity-Modul mandantenweit, das Identity-Modul bildet sie aus `AdminReach`). Ein beschränkter Verwalter listet die Gruppenfilter der Gruppen in seiner Reichweite und speichert, prüft in der Vorschau und löscht nur die der Gruppen unter seinen eigenen obersten Gruppen (die Filter seiner obersten Gruppen legt ein übergeordneter Administrator fest; auch ein Mitglied jeder Gruppe ist beschränkt); Rollenfilter brauchen den ganzen Mandanten. Gruppen außerhalb der Reichweite und unbekannte Schlüssel antworten gleich, `403 data_filters.forbidden`; das Löschen eines Filters einer Gruppe außerhalb der Reichweite antwortet `404`. Ein mandantenweiter Aufrufer, der einen Gruppen- oder Rollenfilter speichert oder in der Vorschau prüft, dessen `LayerKey` keine Gruppe oder Rolle des Mandanten bezeichnet, bekommt `400` (Feld `layerKey`): Apps und Tests, die Filter mit erfundenen Schlüsseln gespeichert haben, müssen vorhandene verwenden. Siehe [Datenfilter](../features/data-filters.de.md#gruppenbezogene-verwaltung).
- Datenfilter: Das Löschen einer Gruppe (samt der Gruppen darunter) oder einer Rolle löscht ihre Gruppen- oder Rollenfilter, und das Realtime-Thema `DataFilterTopics.TenantChanged` feuert. Ein Seed-Contributor (`DataFilterOrphansSeed`, jeder Mandant, jeder Seed-Lauf, idempotent) entfernt die Gruppen- und Rollenfilter von Gruppen und Rollen, die es nicht mehr gibt und die ältere Versionen hinterlassen haben. Siehe [Datenfilter](../features/data-filters.de.md#gruppen-und-rollenfilter).
- Admin-Oberfläche: Ein beschränkter Gruppenverwalter sieht die Datenfilter seiner eigenen obersten Gruppen auf der Gruppenseite schreibgeschützt (als Text unter „Von einem übergeordneten Administrator festgelegt“; `DataFilterList` bekommt `ReadOnly`, `DataFilterEditor` ebenso) und bearbeitet die der Gruppen darunter. Verschieben und Löschen seiner eigenen obersten Gruppen sind auf jedem Knoten mit Tooltip deaktiviert, ihr Reiter Rollen ist schreibgeschützt und nennt den Grund, Umbenennen bleibt (`GroupGeneralTab` und `GroupNodeMenu` bekommen `Locked`). Der Reiter Datenfilter einer Rollenseite zeigt „Nur ein Administrator des ganzen Mandanten verwaltet diese Filter.“, wenn die Liste abgelehnt wird (`403`), statt eines Fehlers. Siehe [Datenfilter](../features/data-filters.de.md#gruppenbezogene-verwaltung).
- Identity: Mit gruppenbezogener Verwaltung ist ein Mitglied jeder Gruppe für die oberste Ebene, die Standardgruppe und Rollen nicht mehr mandantenweit: Eine Gruppe auf oberster Ebene anlegen oder importieren, die Standardgruppe festlegen oder ihre Rollen oder Berechtigungen ändern, Rollen anlegen, ändern und löschen, ihre Berechtigungen und das Löschen eigener Berechtigungen antworten ihm mit `403 identity.all_groups_required` (`AdminReach.CheckAllAsync` bedeutet jetzt mandantenweit: Option aus, das System, Administratoren, Inhaber von `Identity.Groups.ScopeAll`). Wer den ganzen Mandanten verwaltet, bekommt `ScopeAll`. Siehe [Berechtigungen](../security/permissions.md#gruppenbezogene-verwaltung).

### Behoben

- Reporting: Widgets, die ein Leser nicht bekommt, hinterlassen keine Lücke im Board (nicht im Designer; das gespeicherte Layout bleibt): Die anderen Widgets ihrer Zeile (gleiches `Y` und `H`) teilen sich deren Breite, auf ganze Spalten skaliert, und leere Zeilen rücken nach oben (`ReportLayout.ForReader`). Eine gemerkte Wertauswahl auf einer gruppierten Tabelle bringt keine Joins auf Mengen mehr zurück, die der Leser nicht lesen darf (vorher ein Fehlerblock). Apps können CSS entfernen, das solche Zeilen gestreckt hat. Siehe [Reporting](../modules/reporting.md#umschalter-fur-betrachter).

## 0.1.10 (2026-11-28)

### Behoben

- Berichte: gruppierte Tabellen fassen leere und fehlende Texte der Hauptmenge zu einer Zeile zusammen (verbundene Werte zählten doppelt): Texte der Hauptmenge gruppieren in der Datenbank als `COALESCE(x, '')`, die Zeile zeigt einen null-Schlüssel, dessen Filter beide wählt (`(Channel eq null or Channel eq '')`). Hauptgruppen, die ohne Rücksicht auf Groß- und Kleinschreibung ein Schlüssel sind (Postgres, SQLite), bekommen einen verbundenen Wert nur einmal, der erste nach genauem Text. Siehe [Reporting](../modules/reporting.md#gruppierte-tabellen).

### Geändert

- Berichte: `ReportTables` und `ReportTables.MaxRows` (höchstens so viele Gruppen je Quelle und größte Seite einer gruppierten Tabelle) sind öffentlich.

## 0.1.9 (2026-11-27)

### Behoben

- Datentabellen überschreiben die eigenen Query-Parameter einer Seite nicht mehr mit einer veralteten Adresse: die Tabelle schreibt ihren Zustand nur dann in die URL, wenn sich ihr eigener Wert dort unterscheidet.

## 0.1.8 (2026-11-27)

### Hinzugefügt

- Berichte: Widget gruppierte Tabelle, `WidgetType.GroupedTable` (zuletzt angehängt) mit `WidgetQuery.GroupFields`, `WidgetQuery.Joins` (`WidgetJoin`: Entitätsmenge und Werte), `WidgetOptions.HiddenColumns` und `WidgetQuery.OrderBy` als Liste von Spaltennamen (`"Total cost desc, Containers desc"`, Einträge ohne passende Spalte übersprungen); `ReportTableColumns` benennt die Spalten (eindeutig; ein Join-Wert ohne Bezeichnung heißt mit seiner Menge, z. B. `Count (InsightContainers)`; das Speichern lehnt Doppelte ab) und baut die Anfrage. `ReportAggregate` bekommt zwei Parameter am Ende, `Format` und `Unit` (je Wert in gruppierten Tabellen; ein Währungswert nutzt die Währung seiner eigenen Menge; positionale Konstruktoraufrufe funktionieren weiter). Der Designer bearbeitet Bezeichnung, Zahlenformat und Einheit jedes Werts; eine neue Bezeichnung benennt die Einträge des alten Namens in Reihenfolge und ausgeblendeten Spalten um. Neues Sortieren oder Filtern lässt die angezeigten Zeilen abgeblendet stehen, bis die neue erste Seite da ist. Sortiert per Klick auf die Überschrift und seitenweise beim Scrollen auf dem Server (Seiten zu 20), Zahlen rechtsbündig (Anzahlen ganz, sonst im Format des Widgets), Joins auf Mengen, die der Leser nicht lesen darf, fallen mit ihren Spalten weg (`ReportViews.ForReader`), jeder Join wird von den Filtern des Berichts für seine eigene Menge eingegrenzt. Der Designer bearbeitet Gruppierungsfelder, Werte, ausgeblendete Spalten und Reihenfolge und zeigt Joins als entfernbare Chips; das Speichern prüft 1 bis 8 Gruppierungsfelder, 3 Joins und die Felder jeder Quelle; Abo-Mails zeigen die ersten 20 Zeilen. Siehe [Reporting](../modules/reporting.md#widget-gruppierte-tabelle).
- Berichte: gruppierte Tabellen, `POST /api/v1/reports/table` (`RunReportTableQuery`, `IReportsApi.TableAsync`, `ReportTableRequest` mit `ReportTableJoin` und `ReportTableSort`, `ReportTableResult` mit `ReportTableRow`): eine Datenmenge, gruppiert nach 1 bis 8 Feldern, mit ihren Werten, daneben die Werte von bis zu 3 weiteren Datenmengen, nach denselben Feldern gruppiert (Texte gleichen sich ohne Rücksicht auf Groß- und Kleinschreibung, leer gleicht null; eine Gruppe, die einem Join fehlt, bekommt null), nach jeder Spalte sortiert, Gleichstände nach allen Gruppierungsfeldern (Texte ohne Rücksicht auf Groß- und Kleinschreibung, null zuerst, zuletzt nach ihrem genauen Text), seitenweise; jede Quelle aggregiert in der Datenbank über ihre Zeilen- und Datenfilter; eine verbundene Menge braucht ihr Leserecht und jedes Gruppierungsfeld. Siehe [Reporting](../modules/reporting.md#gruppierte-tabellen).
- Berichte: `ChartKind.Chips` (zuletzt angehängt) und `WidgetOptions.ValueIcons` (geordnete `List<ValueIcon>` aus Wert und MudBlazor-Symbol; eine Liste, weil gespeicherte Berichte die Reihenfolge behalten): die Werte des Gruppierungsfelds als Chips mit ihrem ganzzahligen Anteil; ein Klick schaltet den Wert in einem Mehrwert-Kreuzfilter um, der das Feld trägt, und das Widget ignoriert seinen eigenen Filter, die Anteile bleiben also die aller Werte; gewählte Werte, die aus den Daten verschwinden, verlassen den Filter. Werte ohne Symbol zählen zu den 100 %, bekommen aber keinen Chip. Der Designer bietet die Diagrammart und einen Editor für Werte und Symbole; Abo-Mails listen die Anteile. Siehe [Reporting](../modules/reporting.md#chips-diagramm).
- Berichte: `MetricView.EntitySet` (ein Wert aus einer anderen Datenmenge, z. B. Kosten neben der Anzahl), `BucketView.SplitBy` und `BucketView.NoSplit` (eine Gruppierung setzt oder löscht die Serienaufteilung); beide haben Bedienelemente im Umschalter-Editor der Widget-Einstellungen („Datenbestand“, „In Serien aufteilen nach“). `ReportViews.ForReader(widget, readable)` gibt einem Leser ohne das Recht einer Quelle den ersten lesbaren Wert des Widgets oder null (weggelassen); Berichtsseite, `WidgetViewSwitch` und Abo-Mails nutzen es, solche Leser sehen weder Kostenwerte noch Fehler (ein gespeicherter oder gewählter Wert ersetzt den Ersatzwert, statt sich darauf zu stapeln). `ReportPage` lädt bei `GroupScopeState.Changed` neu. `MetricView` und `BucketView` bekommen angehängte Parameter (positionale Aufrufe funktionieren weiter).
- Berichte: `ReportAggregate.EmptyAsZero` (nur Average: Zeilen ohne Wert zählen als 0, `Sum(Feld ?? 0) / Count(*)`; andere Funktionen lehnen es ab; der Designer zeigt „Leer zählt als null“ neben der Funktion in den Widget-Einstellungen und bei den Wert-Umschaltern). `AddReportSource<TRow>(name, label, permission, rows, currency)` nimmt einen Resolver für die Währung der Beträge pro Benutzer; `ReportSourceDto.Currency` nennt sie, Widgets der Quelle formatieren Währungszahlen damit und ersetzen `{currency}` in Titel und Untertitel (`ReportViews.WithSourceCurrency`), Abo-Mails ebenso. `ReportSourceDto` und `ReportAggregate` bekommen einen angehängten Parameter (positionale Konstruktoraufrufe funktionieren weiter).
- Berichte: Facetten und Kreuzfilter gelten für jede Datenmenge mit demselben Feld (gleicher Pfad und `ReportFieldKind`). `ReportFilterValue` bekommt `Field` (gespeicherte Werte ohne `Field` nutzen `GroupKey`), `CrossFilter` und `SelectedFacet` bekommen `Field`, neu sind `ReportFilters.Applying(values, entitySet, fieldsOf)` und eine Überladung von `ReportFilters.For` mit `fieldsOf`; Abo-Mails nutzen sie. Die Filterleiste zeigt eine geteilte Facette einmal.
- Berichte: `ReportDefinition.DateFields` (der Betrachter wählt das Datumsfeld für Zeitraum und Datumsgruppierung; erstes = Standard; gemerkt unter `ReportViews.DateKey`; `ReportViews.WithDateField`, `ReportViewChoice.DateField`), `WidgetQuery.RequireDate` (`{DateField} ne null`, `ReportFilters.RequiredDate`) und `ReportDefinition.FacetFields` (die Filterleiste zeigt genau diese Felder in dieser Reihenfolge; Felder ohne Facette bekommen ihre Werte aus einer Berichtsabfrage, Top 1000). Das Speichern einer Definition mit unbekannten Datums- oder Facettenfeldern wird abgelehnt. `ReportFilterBar` nimmt optional eine `ReportId`. Der Designer bekommt „Datumsfelder zur Auswahl“ und „Felder der Filterleiste“ in den Berichtseinstellungen und den Schalter „Nur Zeilen mit Datum“ in den Widget-Einstellungen; ein Feld der Filterleiste, dessen Werte nicht laden, zeigt „Werte nicht verfügbar“.
- Berichte: Facettenzähler der Filterleiste berücksichtigen die anderen Facetten der Menge, die geteilten Facetten anderer Mengen und die Kreuzfilter (`ReportState.ContextFor(entitySet)`), nicht die eigene Auswahl der Gruppe. Eine Facettengruppe ohne Feld wird auch in der Leiste über ihren Gruppenschlüssel geteilt (`ReportState.CanShare` nimmt ein nullbares Feld).
- Datenfilter: `POST /api/v1/data-filters/preview` zählt, wie viele Zeilen ein Filterentwurf durchlässt, innerhalb der Zeilen, die der Bearbeiter sieht (jeder andere Datenfilter, der ihn bindet, nicht die gespeicherte Fassung des bearbeiteten; alle seine Gruppen), verrät also nichts, was andere Ebenen verbergen (`PreviewDataFilterRequest`, `DataFilterPreviewDto`, `ICoworkeeApi.PreviewDataFilterAsync`, Zeitlimit `CoworkeeODataOptions.DataFilterPreviewTimeout`), `GET /api/v1/data-filters/overview` listet pro Entity-Set die Filter der Ebene des Administrators und seine Verknüpfungen (`DataFilterOverviewDto`, `ICoworkeeApi.GetDataFilterOverviewAsync`), und `DataFilterScope.Off()` schaltet die Datenfilter für den aktuellen Ablauf aus.
- Datenfilter: Der Filtereditor nennt, wen ein Filter nicht bindet (Inhaber von „Alle Zeilen sehen“), und zeigt beim Bearbeiten eine Live-Vorschau „{passing} von {total} Zeilen, die Sie sehen, passieren diesen Filter“ (Laden oder Neuladen einer Filterliste zählt nichts).
- Gruppen und Rollen: Gruppenbaum und Rollentabelle zeigen bei jeder Gruppe oder Rolle mit Datenfiltern ein Filter-Symbol mit der Anzahl der Filter, ein Chip „Nur mit Datenfiltern“ grenzt auf diese ein (Gruppen als flache Liste mit Pfad), und `?tab=data-filters` öffnet den Reiter Datenfilter einer Gruppe oder Rolle.

### Behoben

- Die Partition der Client-Kopien eines Benutzers mit Datenfiltern folgt `DataFilters.Bypass` und dem Systemmandanten-Kennzeichen, die Kopien beginnen also neu, wenn ein Benutzer eines davon bekommt oder verliert.
- Eine Datenfilter-Verknüpfung auf eine Eigenschaft, die eine abgeleitete Entität mit `new` verbirgt, scheitert nicht mehr mit einer `AmbiguousMatchException`; die abgeleitete Eigenschaft gilt.

### Geändert

- Berichte: `ReportAggregate`, `MetricView`, `BucketView`, `ReportSourceDto` und `ReportViewChoice` haben angehängte positionale Parameter bekommen; quellkompatibel (positionale und benannte Aufrufe funktionieren weiter), aber Code, der diese Records dekonstruiert, oder gegen die alten Konstruktoren kompilierte Binärdateien müssen neu kompiliert werden.
- Berichte: Speichern eines Berichts verweigert mehr als 8 Datumsfelder, 20 Felder der Filterleiste und 50 Chips je Widget (Wert 200, Symbol 4.000 Zeichen), Wertbezeichnungen über 100 und Werteinheiten über 16 Zeichen.
- Breaking: Benachrichtigungen prüfen jeden Follower und jedes Mitglied der Zielgruppe gegen die `Followable<TEntity>`-Registrierung der Entität der Nachricht (`EntityType`/`EntityId`), als dieser Benutzer: Eine `Audience` ersetzt die Sichtbarkeitsprüfung nicht mehr, wer die Zeile verloren hat (Datenfilter, Gruppen, Berechtigung), bekommt keine Benachrichtigungen und Mails mehr. Über `Recipients` angesprochene Benutzer bleiben ungeprüft; Apps prüfen eigene Empfänger mit dem neuen `NotificationAudience.SeeingAsync`. Eine Zielgruppe mit einem Entitätstyp ohne `Followable<TEntity>`-Registrierung (nur `Followable("Type")`) erreicht jetzt niemanden; solche Nachrichten ohne `EntityType`/`EntityId` senden oder den Typ registrieren.
- UI-Texte sagen Mandant (englisch tenant) und Gruppe, nie Organisation; Bezeichner (`ReportVisibility.Organisation`, `SetOrganisationDashboardReportCommand`, `DashboardReportDto.Organisation`, die Route `dashboard/organisation`) bleiben. Die Übersetzungsschlüssel sind die englischen Texte; ein geänderter englischer Text ist deshalb in allen 22 Sprachdateien ein neuer Schlüssel, und Apps, die einen Bibliothekstext über den englischen Schlüssel überschreiben, ändern den Schlüssel der Überschreibung (alt -> neu):
  - "Accounts of this organisation, their roles and whether they may sign in." -> "Accounts of this tenant, their roles and whether they may sign in."
  - "Direct messages with the people of your organisation." -> "Direct messages with the people of your tenant."
  - "Chat with people of the organisation" -> "Chat with people of the tenant"
  - "Endpoints that get a signed POST when something happens in the organisation; they receive only what the person who saved them may read." -> "Endpoints that get a signed POST when something happens in the tenant; they receive only what the person who saved them may read."
  - "The language the app starts in. An organisation overrides the system, a user overrides both; empty inherits." -> "The language the app starts in. A tenant overrides the system, a user overrides both; empty inherits."
  - "Your picture and name show next to your messages, changes and documents for everyone in the organisation." -> "Your picture and name show next to your messages, changes and documents for everyone in the tenant."
  - "Organisations using this installation: their edition, features and whether they may sign in." -> "Tenants using this installation: their edition, features and whether they may sign in."
  - "The organisation's drive: folders and files with permissions per folder. Double-click a file to preview it, drag files in to upload them." -> "The tenant's drive: folders and files with permissions per folder. Double-click a file to preview it, drag files in to upload them."
  - "These roles, groups and users lose this permission, in every organisation:" -> "These roles, groups and users lose this permission, in every tenant:"
  - "Choose roles of this organisation; system roles cannot be given to clients." -> "Choose roles of this tenant; system roles cannot be given to clients."
  - "Organisation" -> "Tenant"
  - "The app configuration is managed from the system organisation." -> "The app configuration is managed from the system tenant."
  - "The services are shown in the system organisation." -> "The services are shown in the system tenant."
  - "Organisation default" -> "Tenant default"
  - "The personal keys of the organisation's users; revoking one stops its clients at once." -> "The personal keys of the tenant's users; revoking one stops its clients at once."
  - "On: this organisation sends with the settings below. Off: mails go through the system's server." -> "On: this tenant sends with the settings below. Off: mails go through the system's server."
  - "Everybody in the organisation" -> "Everybody in the tenant"
  - "Each recipient gets the mail in their own language: the user's, else the organisation's, else the default." -> "Each recipient gets the mail in their own language: the user's, else the tenant's, else the default."
  - "Send one of your mail templates to many users of this organisation, now or at a chosen time." -> "Send one of your mail templates to many users of this tenant, now or at a chosen time."
  - "The status of the installation is shown in the system organisation." -> "The status of the installation is shown in the system tenant."
  - "Set as organisation dashboard" -> "Set as tenant dashboard"
  - "Remove as organisation dashboard" -> "Remove as tenant dashboard"
  - "How long data is kept. A nightly job deletes what is older, across all organisations. Empty keeps everything." -> "How long data is kept. A nightly job deletes what is older, across all tenants. Empty keeps everything."
  - "Retention is managed from the system organisation." -> "Retention is managed from the system tenant."
  - "Direct and group chats with the people of your organisation." -> "Direct and group chats with the people of your tenant."
  - "Organisation name" -> "Tenant name"
  - "Enter the name of the organisation." -> "Enter the name of the tenant."
  - "Colors, fonts, radius, shadows, density, navigation and logo. Users choose among the themes switched on for them. Changes to a built-in theme apply to this organisation and can be reset." -> "Colors, fonts, radius, shadows, density, navigation and logo. Users choose among the themes switched on for them. Changes to a built-in theme apply to this tenant and can be reset."
  - "Reset {0} to its built-in look? The changes of this organisation are discarded." -> "Reset {0} to its built-in look? The changes of this tenant are discarded."
  - "Empty: the organisation's setting. 0: unlimited." -> "Empty: the tenant's setting. 0: unlimited."
  - "{0} (organisation setting)" -> "{0} (tenant setting)"
  - "Per entity set: which data the browsers keep a copy of and how they keep it in sync, and which rows each organisation and user sees at all (data filters). Changes reach every open client at once, without a deployment." -> "Per entity set: which data the browsers keep a copy of and how they keep it in sync, and which rows each tenant and user sees at all (data filters). Changes reach every open client at once, without a deployment."
  - Ebenfalls umformuliert, ohne Übersetzungsschlüssel: die Berechtigungsnamen „Write the data filters of all tenants“, „Write the data filters of the tenant“, „See all rows: no data filter of the own tenant applies (System filters neither, in the system tenant)“, „Chat with people of the tenant“, die drei Berichtsberechtigungen („... of the tenant“) und die Fehlermeldungen, die „system organisation“ sagten.
- Entfernt: die Texte „Filter for every organisation (system)“ und „Filter for this organisation“ (ungenutzt, seit die Seite Datentypen die Ebene selbst benennt).
- Coworkee Studio und die CLI sagen ebenfalls Mandant: Die Optionsbeschreibungen von `coworkee options` und Studio (und `spec.schema.json`) sowie die Studio-Übersetzungen (Deutsch, Niederländisch, Französisch, Italienisch, Polnisch, Portugiesisch, Spanisch) sind über ihren englischen Text neu verschlüsselt (alt -> neu):
  - "Folders and files of the organisation with preview, upload and per-folder permissions." -> "Folders and files of the tenant with preview, upload and per-folder permissions."
  - "Kibana sees every organisation's indexed data" -> "Kibana sees every tenant's indexed data"
  - "Postgres unless the organisation runs SQL Server (or Azure SQL); SQLite for demos, prototypes and installs on one machine." -> "Postgres unless your company runs SQL Server (or Azure SQL); SQLite for demos, prototypes and installs on one machine."
  - "Organisations can still choose another" -> "Tenants can still choose another"
  - "... "system organisation" in the option descriptions of Grafana, SigNoz, WebDataStudio, Kibana, Open WebUI and AspireUI" -> "... "system tenant" in the same descriptions"
- Die 13 Sprachen, deren Texte den Mandanten eine Organisation nannten (ar, bg, da, el, es, fr, hr, km, pl, pt, sv, tr, uk), verwenden jetzt ihren eigenen Begriff für Mandant: ar المستأجر, bg наемател, da lejer, el ενοικιαστής, es inquilino, fr locataire, hr zakupac, km អ្នកជួល, pl najemca, pt inquilino, sv hyresgäst, tr kiracı, uk орендар. Auch AirWorks und die App-Vorlage sagen Mandant ("Everybody in the tenant", "Tenant").
- Nextended 10.1.71, MudBlazor.Extensions 9.14.0 und MudBlazor 9.14.0.
- Die Seite Datentypen: ein Suchfeld und zwei Schnellfilter („Nur lokale Kopien“, „Nur mit Datenfiltern“), ein Aktionsmuster pro Zeile (Stift, Zurücksetzen, dann ein Filter-Symbol, das die Filter der Zeile öffnet und mit einer Marke zeigt, wie viele Filter und Verknüpfungen das Set hat) und eine Filterebene pro Administrator: der Systemmandant bearbeitet die Systemebene und die Verknüpfungen („Filter für alle Mandanten“), jeder andere Mandant seine eigene („Filter für Mandant {Name}“). Gruppenfilter bleiben auf der Gruppenseite.
- Das Ablegen einer Spaltenüberschrift auf der Gruppierungszeile der Datentabelle funktioniert mit MudBlazor 9.14 wieder; MudBlazor meldet Ablagen außerhalb der eigenen Spalten nicht mehr an das Grid, die Zeile hört deshalb direkt auf den Drop-Container.

## 0.1.7 (2026-11-26)

### Geändert

- Das Abfragemodell (`QueryGroup`, `QueryRule`, `QueryField`, `QueryOption`, `QueryOperator`, `QueryFieldType`, `QueryLogic`, `QueryJson`, `QueryDescriber`, `QueryDates`, `QueryOperators`) und `ODataQueryTranslator` sind von `Coworkee.Client.Blazor.Components.Query` nach `Coworkee.Contracts.Query` umgezogen, damit Servercode eine gespeicherte Abfrage in `$filter` übersetzen kann. Die Editoren (`QueryBuilder`, `QueryGroupEditor`, ...) und `LinqQueryTranslator` bleiben im Client-Namespace; `coworkee update` ergänzt `using Coworkee.Contracts.Query;` neben dem alten. Neu: `EdmQueryFields.For(model, entitySet)` (`Coworkee.OData.Query`) listet die Abfragefelder eines Sets aus seinem EDM-Modell. Voll qualifizierte Verweise auf `Components.Query` im Code müssen von Hand nach `Coworkee.Contracts.Query` umgestellt werden.
- **Vor dem ersten Start nötig:** die Migration für `cw.DataFilters` und `cw.DataFilterLinks`. Jede Abfrage eines Entity-Sets liest sie bei kaltem Cache, ohne die Tabellen schlagen Abfragen fehl. `coworkee migrations add AddDataFilters` ausführen, bevor die aktualisierte App startet.

### Hinzugefügt

- `QueryBuilder` verschiebt, gruppiert um und packt nachträglich aus: Drag and Drop plus ein Aktionsmenü pro Knoten (hoch, runter, in eine Gruppe, aus einer Gruppe, einpacken, auspacken), *Wrap selected* für angehakte Bedingungen, alles innerhalb von `MaxDepth`. `QueryMoveButtons` heißt jetzt `QueryNodeMenu`; `QueryTree` hält die Änderungen. Kein Handlungsbedarf, außer Sie nutzten `QueryMoveButtons` direkt.
- **Gestaffelte Datenfilter.** Administratoren legen pro Entity-Set Filter auf vier Ebenen fest (System, Mandant, Gruppe, Rolle), die Benutzer nie sehen; sie gelten für OData-Listen und -Zähler, `$expand`, Client-Entities, Suche, Berichte und Exporte. Neue Berechtigungen `DataFilters.ManageSystem`, `ManageTenant`, `ManageGroups`, `ManageRoles` und `DataFilters.Bypass` (überspringt die Ebenen Mandant, Gruppe und Rolle; die Systemebene nur in der Systemorganisation, da der Admin jeder Organisation sie hat), Tabellen `cw.DataFilters` und `cw.DataFilterLinks`, `DataFilterScope.ByKey()`, verknüpfte Sets, die Seite „Datentypen“ und ein Reiter „Datenfilter“ auf Gruppen- und Rollenseite. Siehe [gestaffelte Datenfilter](../features/data-filters.de.md).
- `IGroupRowSource<T>` (`Coworkee.OData.DataFilters`): Eine App sagt, welche Zeilen eines Sets über welche Gruppe kommen, damit ein Gruppenfilter nur diese Zeilen einschränkt. Ohne Quelle gilt „Filter irgendeiner Gruppe“. Der Gruppenteil verneint „kommt über eine Gruppe“: Mit der EF-Standard-Null-Semantik bleibt eine Zeile mit leerer Gruppenverknüpfung dem eigenen Scope der App überlassen, mit `UseRelationalNulls(true)` bleibt sie verborgen (sicher geschlossen).
- `IActiveRoles` (`Coworkee.Identity`) und `IPermissionChecker.GetRoleIdsAsync`: die Rollen, in denen ein Benutzer arbeitet, für Regeln, die an Rollen hängen. Ein eigener Berechtigungsprüfer ohne `GetRoleIdsAsync` bekommt keine Rollenfilter.
- `IHasRealtimeSignals` und `RealtimeEventTypes.Signal`: Echtzeit-Signale ohne Nutzdaten und ohne Akteur. „Signal“ ist ein reservierter Ereignisname.

## 0.1.6 (2026-11-26)

### Geändert

- `GroupTree` ist eine virtualisierte Liste von Zeilen statt eines `MudTreeView`: Alle obersten Gruppen laden auf einmal, und nur die sichtbaren Zeilen werden gerendert, Tausende scrollen also ohne „Weitere laden“. `GroupTree.PageSize` und `ShowMoreAsync` entfallen; neu sind `GroupTree.RowHeight` (36 px) und `Listed()` (die Gruppen, die die Liste zeigt). Ein Klick auf eine Zeile wählt sie, im Checkbox-Modus hakt er sie an; ein Deep Link scrollt die Gruppe ins Bild (`scrollIntoRange` in `coworkee.js`). Tests, die `.mud-treeview-item-arrow` klickten, klicken `[data-group-expand]`; die gewählte Zeile hat `aria-selected="true"`.
- `GroupScopePicker` hat „Alle auswählen“ (was die Liste zeigt; mit Suche die Treffer) und „Alle abwählen“ (zurück zu allen meinen Gruppen) statt des Buttons „Alle meine Gruppen“ (`data-testid` `group-scope-select-all`, `group-scope-deselect-all`). Neue Texte „Select all“ und „Deselect all“.

### Behoben

- Eine Gruppenauswahl aus Tausenden Gruppen („Alle auswählen“ mit `ScopeAll`): `IGroupScope.ActiveAsync` verglich jede Gruppe mit jeder gewählten; jetzt schlägt es die Codes der Vorfahren nach.

## 0.1.5 (2026-11-24)

### Geändert

- `GroupScopePicker` hat keine Übernehmen- und Abbrechen-Buttons und keine Beschriftungen mehr: Das Schließen der Liste (ein Klick daneben oder auf den Button) speichert die Häkchen einmal. „Alle meine Gruppen“, die Suche und der Speicher-Spinner bleiben.
- `GroupTree` rendert weitere oberste Gruppen, während die Liste an ihr Ende scrollt (je 100, ein `IntersectionObserver` über `observeEnd` in `coworkee.js`), statt eines „Weitere anzeigen“-Buttons und eines Hinweises auf die Suche; eine Suche rendert ihre Treffer genauso. Das gilt für die Gruppenseite, den Gruppen-Auswahldialog und den Scope-Picker. Die Texte „{0} of {1} groups shown; search to find the others.“, „{0} chosen“ und „Applied when the list closes.“ entfallen.

## 0.1.4 (2026-11-24)

### Geändert

- `GroupScopePicker` speichert die Auswahl einmal, wenn seine Liste schließt (Übernehmen, ein Klick daneben; Abbrechen verwirft den Entwurf), statt bei jedem Häkchen: Jedes Häkchen lud die Daten der Seite neu, während der Benutzer noch auswählte. Die Suche bleibt sichtbar, während die Liste scrollt; der Button zeigt das Speichern.
- `GroupTree` zeigt 100 oberste Gruppen auf einmal (`GroupTree.PageSize`, „Weitere anzeigen“, Hinweis auf die Suche) und einen Ladebalken; neuer Parameter `ListStyle` für eine scrollende Liste unter der Suche. Die Gruppenseite zeigt einen Balken, während die gewählte Gruppe lädt. Bei 3.300 obersten Gruppen renderte der Baum jede einzelne und brauchte 11 Sekunden pro Klick.

## 0.1.3 (2026-11-23)

### Behoben

- Die Anmelde-Proxys von SigNoz und Kibana öffnen ihr Tool auf Azure Container Apps: Sie schickten dem Tool ihren eigenen öffentlichen Hostnamen, und Container Apps, das nach Host routet, antwortete mit 404 („This Container App is stopped or does not exist“). Sie reichen den Host-Header nicht mehr durch (Nextended.Aspire.Hosting.SigNoz 10.1.70).

## 0.1.2 (2026-11-22)

### Behoben

- SigNoz auf Azure Container Apps speichert wieder Telemetrie: ClickHouse bekommt dort kein Volume. Azure Files über SMB erlaubt weder Dateizeiten zu setzen noch Hardlinks, darum scheiterten jeder Insert und die Schema-Migrationen (`Cannot set modification time`). Die Telemetrie liegt im Container und ist nach einem Neustart weg; das SigNoz-Volume (Benutzer, Dashboards, Alert-Regeln) bleibt. Docker Compose behält das ClickHouse-Volume. Das Volume `<app>-signoz-clickhouse-data` einer bestehenden Azure-Installation wird nicht mehr eingehängt und kann gelöscht werden.

## 0.1.1 (2026-11-22)

### Behoben

- SigNoz lässt sich in Azure Container Apps deployen: ClickHouse hört in einer Installation auf 29000 (Nextended.Aspire.Hosting.SigNoz 10.1.69); die bisherige 19000 reserviert Container Apps als Zielport und lehnte die Revision ab.

## 0.1.0 (2026-11-22)

### Behoben

- Eine Anmeldung, die einen alten Passwort-Hash erneuert (älteres Format oder weniger Iterationen, wie bei importierten Hashes üblich), gilt nicht mehr als Passwortwechsel: ein verlangter Wechsel (`MustChangePassword`), `PasswordChangedAt`, der Passwortverlauf und der Security-Stamp bleiben, und das Sicherheitsprotokoll bekommt kein *Passwort geändert*. Bisher übersprang eine solche Anmeldung den erzwungenen Wechsel und beendete die anderen Sitzungen des Benutzers. Siehe [Passwortregeln und Sperre](../security/clients.md#passwortregeln-und-sperre).

## 0.0.1.100 (2026-11-22)

### Behoben

- `coworkee deploy` erzeugt die Cookie-Secrets der oauth2-proxys (Kibana, SigNoz) mit 32 Zeichen; die bisherigen 40 nimmt oauth2-proxy nicht an (16, 24 oder 32 Bytes). Einen schon in `.env` stehenden Wert (`*_COOKIE_SECRET`) leeren, damit er neu erzeugt wird.

## 0.0.1.99 (2026-11-22)

### Neu

- **SigNoz** als zweites Observability-Werkzeug neben Grafana: `options.UseSigNoz()` / `WithoutSigNoz()`, `CoworkeeTools.SigNoz`, `app.SigNoz`. Es bringt SigNoz, seinen Collector und ClickHouse mit, dazu Dashboards (HTTP services, .NET runtime, Database calls, Logs and traces) und Alert-Regeln, die bei jedem Start angelegt werden, und die Anmeldung am Auth-Server über oauth2-proxy (das eigene SSO von SigNoz braucht seine Enterprise-Lizenz). Grafana bleibt der Standard; SigNoz ist optional, beide laufen auch zusammen. Es wird wie Grafana mit ausgerollt (`--without signoz`). Die Template-Option heißt `signoz` (`coworkee add signoz`), und das Studio hat eine Karte dafür. Siehe [SigNoz](../hosting/observability.md#signoz).
- Die Service-Defaults des Templates exportieren an SigNoz, wenn der App-Host `SIGNOZ_OTLP_ENDPOINT` setzt. Eine bestehende App ergänzt den Exporter neben dem von Grafana (`coworkee update` weist darauf hin).
- Die Service-Defaults des Templates tracen Npgsql (`AddSource(..., "Npgsql")`): ein Span je Datenbankbefehl, den die Datenbank-Dashboards von Grafana und SigNoz zeigen. Für bestehende Apps optional.

## 0.0.1.98 (2026-11-22)

### Neu

- `CoworkeeDataTable.PageFacets`: Facettengruppen der Seite, gezeigt und gewählt mit denen des Servers, jede Option mit eigenem OData-Filter (für Werte, die der Server nicht facettieren kann, etwa eine Sammlung); ein negativer Count zeigt keine Zahl. Siehe [Facetten der Seite](../ui/data-table.md#facetten-der-seite).

### Geändert

- `CoworkeeUserSelection`: Rollen und Gruppen sind Facetten neben den anderen (Gruppen als Baum) statt zwei Auswahlfelder; *Benutzer hinzufügen* steht in der Werkzeugleiste der Tabelle.
- Das JSON der Werte im Versand-Assistenten für Mail-Vorlagen wird im Code-Editor (Monaco) bearbeitet.

## 0.0.1.97 (2026-11-21)

### Breaking Changes

- `ICoworkeeApi.PreviewMailTemplateSendAsync` nimmt den Empfänger der Vorschau: `(name, request, index = 0, cancellationToken)`; eigene Implementierungen ergänzen den Parameter, Aufrufe mit einem Token an Position benennen ihn (`cancellationToken: ct`).

### Neu

- **Eine Mail-Vorlage wirklich senden ist ein Assistent**: Empfänger, Werte, Vorschau und Senden. Der Schritt Werte fragt nur, was die Texte der Vorlage in allen Sprachen lesen (`MailTemplateDto.SendModel`: das Beispielmodell, zugeschnitten von `MailTemplateUsage`, Scriban-Pfade inklusive der Mitglieder von Schleifenvariablen), nie nach `user` und `unsubscribe_url`, in `MudExStructuredDataEditor` mit Beschriftungen, Gruppen und Beispielen oder als JSON. Die Vorschau blättert durch die Empfänger (`POST .../send/preview?index=n`, `MailTemplateSendPreviewDto.Recipient`). Der Versand füllt `user` für jeden Empfänger auch, wenn das übergebene Modell es auslässt. Siehe [Eine Vorlage wirklich senden](../modules/mailing.md#eine-vorlage-wirklich-senden).
- `CoworkeeUserSelection` schränkt auf **Rollen** (direkt oder über eine Gruppe) und **Gruppen** (mit Untergruppen) ein; die Menge Users filtert nach Rolle: `Roles/any(r: r/RoleId in (...))` (neue Navigation `User.Roles`, keine Schemaänderung). Die Seite Benachrichtigung senden hat sie auch.

## 0.0.1.96 (2026-11-20)

### Breaking Changes

- `ICoworkeeApi` hat `CountUserSelectionAsync`, `SendNotificationAsync`, `PreviewMailTemplateSendAsync` und `SendMailTemplateAsync` bekommen, `ISocialApi` `GetFeaturesAsync`: eigene Implementierungen ergänzen sie (Substitute in Tests brauchen nichts).
- **Grund im Audit-Protokoll** braucht eine Migration der App: die neue optionale Spalte `cw.AuditEntries.Reason` (`coworkee migrations add AuditReason`).
- Dekorierer von `INotifier` sollten das neue `SendAsync` an den Notifier weitergeben, den sie umhüllen: ohne das gibt die Vorgabe der Schnittstelle gespeicherte Anfragen an Benutzer-IDs an `PublishAsync` weiter und lehnt Toasts und andere Ziele ab (`NotSupportedException`).

### Hinzugefügt

- **Benutzerauswahl**: `UserSelection(Filter, AllMatching, Included, Excluded)` (Contracts) ist eine serialisierbare Auswahl von Benutzern (ein OData-Filter der Menge Users, dazu hinzugefügte, ohne ausgelassene Benutzer), die der Server mit den Rechten des Aufrufers auflöst (`Identity.Users.View`, Organisation, Zeilenfilter, Gruppenauswahl): `EventTarget.Users(selection)`, `IUserSelectionResolver`, `POST /api/v1/identity/users/selection/count` (`UserSelectionCountDto`). Blazor: `CoworkeeUserSelection`, eine Benutzertabelle mit Facetten und Suche, Zeilen zum Auslassen oder Hinzufügen, *Benutzer hinzufügen*, die Zahl des Servers live. Siehe [Benutzerauswahl](../fundamentals/event-targets.md#benutzerauswahl).
- Seite **Benachrichtigung senden** (Administration → Kommunikation, Seitenschlüssel `send-notification`, neue Berechtigung `Notifications.Send`, die Empfänger zu wählen braucht zusätzlich `Identity.Users.View`): Titel, Text, Argumente, Link, Schweregrad, Eingang/Toast, Mail-Modus und Typ für eine Benutzerauswahl, gesendet über `INotifier.SendAsync`; `POST /api/v1/notifications/send` (`SendNotificationRequest`, `NotificationMail`). Die System-Admin-Rolle hat die Berechtigung; anderen Rollen, die senden sollen, geben Sie sie.
- **Eine Mail-Vorlage wirklich senden**: *Senden…* auf der Vorlagenseite (`Mail.Templates.Manage` + `Mail.Campaigns.Send` + `Identity.Users.View`): eine Benutzerauswahl, die Werte der Vorlage im `MudExStructuredDataEditor` (vom Beispiel, `MailTemplateDto.SampleModel`), eine Vorschau der Mail des ersten Empfängers, dann eine Mail je Empfänger (höchstens 1.000) über das Mail-Log mit seinen `user`-Feldern und seinem Abmeldelink. `POST /api/v1/mail/templates/{name}/send` und `/send/preview`; Kampagnen nehmen eine Auswahl als Empfängerquelle `Selection`.
- **`<CoworkeeSocial EntityType="Products" EntityId="id" />`**: Bewertung, Reaktionen, Tags und Kommentare in einer Komponente, die Bausteine, für die der Server den Typ freigeschaltet hat (`GET /api/v1/social/{entityType}`, `SocialFeaturesDto`, `ISocialApi.GetFeaturesAsync`) und die der Benutzer sehen darf, live bei Änderungen der Berechtigungen; `Show*`-Parameter blenden Teile aus, `ReadOnly`, `RatingSize`, `Emojis`, `NewStatus`, `TagsChanged` gehen an die Bausteine. Die Beispiel-App zeigt sie in den Produktzeilen, wenn sie mit `--social` erzeugt wird.
- **Typisierte Realtime-Events**: `[EventName("orders.approved")]` benennt einen Event-Typ stabil; `RealtimeEvents.PublishAsync(target, new OrderApproved(...))` veröffentlicht ihn, `RealtimeClient.On<OrderApproved>(...)` und `<RealtimeEvent T="OrderApproved" OnEvent="..." />` empfangen ihn auf jedem Thema, auf dem ein Ziel den Benutzer erreicht. `On<EntityChanged<OrderDto>>` folgt `type:Order` mit `Actor` und `At`, `skipOwn: true` lässt eigene Änderungen aus, `topic:` folgt einem anderen Thema; Abonnements, Neuverbinden und Wiederabonnieren wie bei `SubscribeAsync`. TypeScript: `onEvent`, `targetedTopics`. Siehe [Typisierte Events](../fundamentals/event-targets.md#typisierte-events).
- **Änderungen an Entities**: Jedes Speichern wird einmal zu `EntityChange` durchsucht (Typ, Id, `ChangeAction` Created/Updated/Deleted/Restored, maskierte `PropertyChange`s, `Actor`, `At`, `Reason`, `CorrelationId`, `TenantId`) für die Senken Audit-Protokoll, Realtime, Webhooks und Elsa. `services.AddCoworkeeEvents(e => e.PublishChanges<Order>())` oder `[PublishChanges]` schreibt pro Änderung dieses Typs eine Outbox-Zeile für `IEntityChangeHandler<Order>` (nach dem Commit, mit Wiederholung, einmal pro Handler, als der speichernde Benutzer); andere Typen kosten nichts. `IEntityEvents.Subscribe<EntityChange<Order>>(...)` hört Änderungen im Prozess nach dem Commit (nicht dauerhaft). `IEntityChangeSink` fügt Senken der App hinzu. Siehe [Änderungen an Entities](../fundamentals/entity-changes.md).
- `ChangeReason.Begin("...")` und `IHasChangeReason` an Anfragen: Der Grund landet auf jeder `EntityChange` und jedem Audit-Eintrag (`AuditEntry.Reason`, `AuditEntryDto.Reason`, `EntityHistoryEntryDto.Reason`), angezeigt in `AuditTimeline` und `CoworkeeEntityHistory`.
- `Coworkee.Testing.Golden.Match(text)`: Golden-Dateien neben dem Test (`Golden/{test}.txt`, GUIDs und Assembly-Versionen normalisiert, `COWORKEE_UPDATE_GOLDEN=1` schreibt sie).
- **Event-Ziele**: `EventTarget` nennt, wer etwas bekommt, gleich für Benachrichtigungen, Toasts, Mails und Realtime-Events: `All`, `Global`, `Current`, `Users(ids)`, `Permission(name)`, `Role(name)`, `Group(id)` (mit Untergruppen), `Users(u => ...)` über `EventUser` mit den Markern `HasPermission`, `IsInRole`, `InGroup`, `IsOnline` (eine Datenbankabfrage, die Regeln von `IPermissionChecker`; ein nicht übersetzbares Prädikat schlägt mit klarer Meldung fehl), `Custom<TResolver>(args)` mit einem `IAudienceResolver` der App, `|` und `Except(...)`. `IEventTargetResolver` (Coworkee.Identity) löst in der aktuellen Organisation auf: Realtime und Toasts gehen bei `All` an `tenant:events`, bei `Current` an die Sitzung, sonst an die Themen `user:{id}` der angemeldeten Benutzer, die das Ziel nennt (zuerst die angemeldeten Benutzer); gespeicherte Benachrichtigungen und Mails an aktive Benutzer. Ein Ziel schränkt nur ein: Themen behalten ihre Prüfung beim Abonnieren, Benutzer anderer Organisationen werden nie aufgelöst. Siehe [Events und Ziele](../fundamentals/event-targets.md).
- `INotifier.SendAsync(NotificationRequest)`: ein Event-Ziel statt Benutzer-IDs, `Delivery` (`Stored` wie bisher, `Toast`: eine Snackbar für die angemeldeten Benutzer des Ziels, keine Zeile), `Severity` (`NotificationSeverity`) und `Mail` (`ByPreference` wie bisher, `Never`, `Always`, `WhenOffline` aus der Anwesenheit; die Verzögerung des Typs bleibt). `INotifier.ToastAsync(target, title, severity)` für einen Toast allein. Ein Toast einer Unit of Work geht nach ihrem Commit hinaus. `NotifyAsync`, `NotifyLocalizedAsync` und `PublishAsync` bleiben unverändert. Siehe [Benachrichtigungen](../modules/realtime.md#benachrichtigungen).
- Toasts in Blazor: `CoworkeeAppShell` (und damit `CoworkeeLayout`) zeigt `notification.toast` (`ToastPayload`) als Snackbar, übersetzt, mit dem Link als Aktion *Öffnen* (`ToastNotifier`); `options.ShowToasts = false` schaltet das ab.
- `RealtimeEvents.PublishAsync(target, type, payload)`: Realtime-Events für ein Event-Ziel, nach dem Commit der offenen Unit of Work. Neue Themen `tenant:events` und `global:events` (`RealtimeTopics.TenantEvents`, `RealtimeTopics.GlobalEvents`), offen für jeden angemeldeten Benutzer der Organisation bzw. aller.
- Jeder `RealtimeEnvelope` trägt `Id`, `At`, `Actor` (`ActorInfo(UserId, Name, ImpersonatorId)`) und `CorrelationId`, gefüllt vom Publisher; ältere Clients übergehen sie, `@coworkee/client` kennt sie (auch `Toast`, `realtimeTopics.tenantEvents`/`globalEvents`/`session`). Siehe [Wer, wann, warum](../fundamentals/event-targets.md#wer-wann-warum).
- Das Aspire-Dashboard auf der Seite **Dienste**: eine hervorgehobene Karte oben mit **Dashboard öffnen**, sichtbar, solange das Dashboard antwortet (die API fragt es höchstens alle 30 Sekunden, 1,5 Sekunden Zeitlimit). Ein lokaler Lauf gibt die Adresse des Dashboards mit dem Browser-Token (`/login?t=…`) weiter, ein Deployment auf Azure Container Apps die Dashboard-Komponente seiner Umgebung (`https://aspire-dashboard.ext.<Standarddomäne>`), als `Coworkee:Services:dashboard` (`CoworkeeServicesOptions.Dashboard`). Docker Compose und Kubernetes betreiben ein Dashboard ohne öffentliche Adresse und zeigen keines, außer die Einstellung ist gesetzt. Siehe [Das Aspire-Dashboard auf der Seite Dienste](../hosting/aspire.md#das-aspire-dashboard-auf-der-seite-dienste).
- `coworkee deploy azure --apply` schreibt das Dashboard in den Deployment-Eintrag (`urls["aspire-dashboard"]`); Coworkee Studio listet es als **Aspire-Dashboard** zuerst.

### Geändert

- Die vier Change-Tracker-Interceptoren sind jetzt ein Sammler: `RealtimeChangeInterceptor`, `WebhookChangeInterceptor`, der Elsa-`EntityChangeInterceptor` und `AuditTrailInterceptor` (alle intern) wurden zu Senken von `EntityChangeCollector`; ihre Ausgabe ist Byte für Byte gleich (Golden-Tests). Ein `IInterceptor` der App, der Zeilen nach dem Audit-Protokoll anlegte, ist nicht betroffen; Audit-Einträge entstehen weiter vor Schnappschüssen und Outbox.

### Behoben

- Eine hängengebliebene Mail, die `MailOptions.RetryStuckSending` erneut einreiht, geht über die Mail-Verbindung ihrer eigenen Organisation raus; der Sweep läuft ohne Organisation und schickte sie über die Verbindung des Systems.
- SQLite-Kopien von Client-Entities: eine Sammlungsspalte, die der Snapshot des Servers `NULL` lässt (eine Liste des Zeilentyps außerhalb des `Expand` der Kopie, z. B. `List<OrderLineDto> Lines`), liest sich als leere Sammlung, oder `null`, wo die Eigenschaft nullable ist. Bisher scheiterte jede Abfrage eines solchen Sets mit *The data is NULL at ordinal n* und ging an den Server, während der Sync-Ring die Kopie als aktuell zeigte. Apps mit einem sammlungsfreien Zeilentyp als Umgehung können ihn behalten. Siehe [SQLite im Browser](../ui/client-entities.md#wie-die-kopie-arbeitet).
- Ein Client-Entity-Set, dessen lokale Kopie eine Abfrage nicht beantworten kann, schreibt beim ersten Mal eine Warnung ins Log (mit dem Grund; spätere auf Debug-Ebene), statt still an den Server zu gehen.
- **Echtzeit verstummte nach der Token-Lebensdauer.** Der Hub schloss eine Verbindung mit abgelaufenem Access Token per `Abort()`, was SignalR-Clients sagt, sich nicht wieder zu verbinden (`allowReconnect: false`): Live-Aktualisierungen blieben nach 15 Minuten (die Standard-Lebensdauer des Tokens) aus, bis die Seite neu geladen wurde, in jedem Deployment und lokal. Der Hub schließt sie jetzt so, wie es ein Herunterfahren des Servers tut; die Clients (Blazor, `@coworkee/client`, eigene SignalR-Clients mit automatischem Reconnect) verbinden sich sofort mit einem frischen Token neu und abonnieren ihre Topics wieder. Kein Handlungsbedarf. Siehe [Topics](../modules/realtime.de.md#themen).
- **Ein Redis, das erst nach dem Dienst antwortet.** Container Apps und Kubernetes starten Redis und die Dienste nebeneinander; die gemeinsame Redis-Verbindung warf eine Ausnahme, solange Redis noch nicht antwortete, und Präsenz, Sitzungsänderungen, Nachprüfungen der Berechtigungen und die Cache-Invalidierung blieben bis zum Neustart des Dienstes pro Instanz. Die Verbindung versucht es jetzt weiter und legt ihre Abonnements an, sobald Redis antwortet. Siehe [Skalieren mit Redis](../hosting/redis.de.md#wie-es-funktioniert).
- **Azure Container Apps ohne Redis** (`options.WithoutRedis()`): Die Dienste liefen mit der Standard-Skalierungsregel von Container Apps (bis zu 10 Replikate); ein Ereignis erreichte nur die Clients des eigenen Replikats, ein Anmelde-Cookie nur das eigene Replikat. Ohne Redis läuft jetzt jeder Dienst als ein Replikat; mit Redis (Standard) skalieren sie wie bisher, jetzt mit den Sticky Sessions des Ingress: Ein SignalR-Client, der aushandelt (`@coworkee/client`, ein eigenes Frontend der App), bekam ein 404, wenn seine Verbindung ein anderes Replikat erreichte als seine Negotiate-Anfrage. Siehe [Skalieren mit Redis](../hosting/redis.de.md#deployments).

## 0.0.1.95 (2026-11-19)

### Breaking Changes

- **Nextended 10.1.66**: seine Aspire-Pakete nutzen Aspire 17.0.0 und zielen nur noch auf net10.0; Apps, die Nextended-Pakete festlegen, ziehen nach (`coworkee update` erledigt das).
- **Client-Werte** brauchen eine Migration der App: die neue Tabelle `cw.ClientValues` (`coworkee migrations add AddClientValues`).
- **Aspire 17.0.0** (von 13.6.5): `Coworkee.Aspire` und das Template nutzen Aspire 17.0.0, `Aspire.Hosting.Kubernetes` 17.0.0 (jetzt stabil) und `Aspire.Hosting.Keycloak` 17.0.0-preview.1.26567.5. Die Aspire-17-Pakete zielen nur auf `net10.0`. `CommunityToolkit.Aspire.Hosting.MailPit` und `.Ollama` bleiben auf 13.6.1 (ihre 17er-Builds sind bisher Betas). `coworkee update` hebt `Aspire.AppHost.Sdk`, `Aspire.Hosting.Testing` und die anderen Aspire-Pakete der App auf 17.0.0.
- `Aspire.AppHost.Sdk` ist in Aspire 17 veraltet (`ASPIRE012`, mit `TreatWarningsAsErrors` ein Fehler). Der App-Host behält es mit `<SuppressAspireAppHostSdkObsoleteWarning>true</SuppressAspireAppHostSdkObsoleteWarning>`; `coworkee update` ergänzt die Eigenschaft. `Coworkee.Aspire` fügt die Dienste weiterhin als `ProjectResource` aus den `Projects.*`-Typen hinzu, `AddMigrations`, `AddApi`, `AddWeb` und die anderen Methoden von `CoworkeeApp` bleiben gleich.
- Der Build eines Aspire-17-App-Hosts braucht das Aspire-CLI-Bundle (Dashboard und Orchestrator, keine NuGet-Pakete mehr): eine installierte [Aspire-CLI](https://get.aspire.dev) 17, sonst holt der Build es einmal über `dotnet dnx aspire.cli` nach `~/.aspire`. `AspireUseCliBundle=false` ist jetzt ein Fehler (`ASPIRE013`); das `NoWarn` des Templates für `ASPIRE010` entfällt.
- Aspire 17 markiert `AddProject` als veraltet (`CS0618`) zugunsten von `AddDotnetProject` (Paket `Aspire.Hosting.Dotnet`, liefert eine `DotnetProjectResource`). App-Hosts, die selbst `builder.AddProject<...>` aufrufen, unterdrücken dort `CS0618` oder stellen den Aufruf um; `coworkee update` nennt die Stellen.
- Seit Aspire 17 übergibt `dotnet run` eines App-Hosts an `aspire run` (die Aspire-CLI), das die Publish-Operation ablehnt (*use aspire publish instead*) und statt des Logs des App-Hosts eine eigene Ansicht zeigt. `coworkee run`, `coworkee deploy` und das Studio setzen `ASPIRE_SUPPRESS_CLI_RUN_HOOK=1` und starten den App-Host wie bisher selbst; ein einfaches `dotnet run` oder F5 läuft über die Aspire-CLI und legt neben dem App-Host eine `aspire.config.json` an.


### Hinzugefügt

- `CoworkeeAppShell`: Start und Provider von Coworkee ohne den Admin-Rahmen (Setup-Prüfung, Weiterleitung zur Anmeldung, Einstellungen, Theme, Sprache, Head-Skript, MudBlazor-Provider, Sitzungswächter, Live-Einstellungen, Ende des Ladebildschirms) um ein eigenes Layout der App; `Theme` legt ein `MudTheme` statt des Themes der Organisation fest, `DarkMode` den Farbmodus. `CoworkeeLayout` rendert jetzt darin, kein Handlungsbedarf. Siehe [Ein eigenes Layout](../ui/customizing.de.md#ein-eigenes-layout).
- `options.Pages.Only(params string[] keys)`: behält nur die genannten Seiten der Bibliothek und schaltet alle anderen ab (`Only()` behält keine), für einen Client, der die Administration nicht erreichen darf. Ein unbekannter Schlüssel stoppt die App beim Start. Siehe [Seiten der Bibliothek](../ui/customizing.de.md#seiten-der-bibliothek).
- App-Host: `app.AddBffClient<T>(suffix, displayName, allowImpersonation, forwardedPrefixes)` fügt einen weiteren Blazor-Client mit eigenem Host hinzu: der nächste OIDC-Client des Auth-Servers, ein eigenes Sitzungscookie `{name}-{suffix}`, `/hubs` standardmäßig weitergeleitet, übernommene Sitzungen mit `allowImpersonation: true`; im Deployment ein eigener Container. Siehe [Ein weiterer Blazor-Client](../hosting/aspire.de.md#ein-weiterer-blazor-client).
- `CoworkeeDataTable` für einen eigenen Listen-Look der Seite (alles optional, ohne ändert sich nichts; siehe [Ein eigener Listen-Look](../ui/data-table.de.md#ein-eigener-listen-look)):
    - `ColumnChooserContent` und `ViewMenuContent` (`RenderFragment<CoworkeeDataTable<T>>`) ersetzen Spalten- und Ansichtenmenü; `LayoutColumns` (`DataTableColumn`: `Key`, `Title`, `Visible`) und `SetColumnsAsync(keys)` lesen und setzen die Spalten, `ApplyStateAsync(DataTableState)` ist öffentlich und geht auch vor dem ersten Rendern.
    - `Toolbar="false"` blendet Werkzeugleiste und Filterchips aus; `@bind-SearchText`, `@bind-Sort` (`IReadOnlyList<DataTableSort>`), `FacetGroups` (mit `Selection`), `FacetsLoaded`, `TotalCount` und `TotalCountChanged` speisen eine Filterleiste der Seite.
    - `ColumnFilterSort="true"`: Einträge *Sortierung* (aufsteigend, absteigend) oben in jedem Spaltenfilter, neben den Facettenwerten mit ihren Zahlen (Server oder lokale Kopie).
    - `RowActions="false"` lässt die Aktionsspalte weg; Zeilen öffnen weiter per Klick.
    - `ItemTemplate` und `View` (`DataTableView.Table`, `Cards`): die Zeilen als Karten mit der Abfrage der Tabelle, die nächste Seite, sobald das Ende der Karten ins Bild scrollt; der Wechsel vom endlosen Scrollen zu den Karten lädt die erste Seite sofort.
- `ClientEntitySwitch` außerhalb einer Tabelle: `EntitySet` nennt das Set, `Table` ist jetzt optional. Siehe [Der Schalter in der Tabelle](../ui/client-entities.de.md#der-schalter-in-der-tabelle).

- Berichte in einer anderen App: `ReportingOptions.BasePath` (Standard `reports`) verlegt die Berichtsseiten, ihre Links und den Navigationseintrag; `Dashboards`, `Subscriptions` und `DataPages` (alle Standard `true`) schalten *Als mein Dashboard festlegen*, *Per Mail abonnieren* und den Drill-down auf die allgemeine Datenseite ab; `ReportPage.AllowEdit` (Standard `true`) zeigt einen Bericht auch seinem Besitzer nur lesend. Siehe [Berichte in einer anderen App](../modules/reporting.de.md#berichte-in-einer-anderen-app).
- Diagramm-Look der Berichte: `ReportingOptions.Colors` ersetzt die Reihenfarben des Themes, `ReportingOptions.ConfigureChart` ändert die ApexCharts-Optionen jedes Diagramms, nachdem das Modul sie gebaut hat (eckige Balken, durchgezogene Gitterlinien). Siehe [Berichte in einer anderen App](../modules/reporting.de.md#berichte-in-einer-anderen-app).
- Seiten und Gesamtzahlen der globalen Suche: `GET /api/v1/search` und `/stream` nehmen `skip` (lässt die ersten Treffer eines Providers aus, höchstens `Coworkee:GlobalSearch:MaxSkip`, Standard 1000) und `totals=true` (`GlobalSearchProviderStatus.Total`, `GlobalSearchEvent.Total`); `IGlobalSearchApi.SearchAsync(text, types, limit, skip, totals)`, Überladungen von `GlobalSearcher.SearchAsync`/`StreamAsync` mit `skip` und `totals`. `IGlobalSearchProvider.CountAsync` (Vorgabe null) zählt die Treffer; Sets aus `AddGlobalSearch` zählen. Eigene `IGlobalSearchApi`-Fakes kompilieren weiter (Standard-Member). Siehe [Seiten und Gesamtzahlen](../web/global-search.de.md#seiten-und-gesamtzahlen).
- Globale Suche eines OData-Sets: `LeadFields(when, fields)` durchsucht Felder, die ein Index beantwortet (eine Nummernspalte), zuerst allein, wann immer `when` es sagt (z. B. für einen Benutzer, der Millionen Zeilen sieht), und schickt ihre Treffer, bevor die anderen Felder gelesen sind. Siehe [Leitfelder](../web/global-search.de.md#leitfelder-für-große-sets).
- Benachrichtigungen: `category` nimmt mehrere Kategorien durch Kommas getrennt, `oldestFirst=true` dreht die Reihenfolge (`NotificationFilter.OldestFirst`, `GetNotifications.OldestFirst`). Siehe [Benachrichtigungen](../modules/realtime.de.md#benachrichtigungen).
- `CoworkeeLocalizer.CustomizeCulture` passt die Kultur, mit der der Client formatiert, nach jedem Sprachwechsel an (ein Datumsmuster des Benutzers, eine 24-Stunden-Uhr); `ApplyCulture()` wendet sie erneut an und rendert neu. Siehe [Eigene Formate](../modules/localization.de.md#eigene-formate).
- Client-Werte: freie Werte eines Clients unter einem Schlüssel (Listen-Layouts, Vorlagen, Voreinstellungen), der eigene des Benutzers oder der globale der Organisation für alle Benutzer, beim Lesen zusammengeführt (`isUserValue`). `/api/v1/client-values` (Liste, Schlüssel, `value?key=`, `PUT`, `DELETE`), Berechtigung `Settings.ClientValues.ManageGlobal` für globale Werte, Grenzen `Coworkee:ClientValues` (`MaxValueBytes` 65536, `MaxKeysPerUser` 1000), live über das Topic des Benutzers und `tenant:client-values`; `IClientValues` im Blazor-Client (`GetAllAsync`, `FindAsync`, `GetAsync<T>`, `SetAsync`, `DeleteAsync`, `Changed`). Neue Tabelle `cw.ClientValues`: **eine Migration anlegen** (`coworkee migrations add ClientValues`). Siehe [Client-Werte](../modules/settings.de.md#client-werte).

### Geändert

- Mit `?embed=1` geöffnete Seiten (Fenster von AirWorks) folgen Änderungen der Einstellungen jetzt live wie die volle App (`SettingsLiveUpdates` ist vom Rahmen in die Shell gewandert).

### Behoben

- `coworkee deploy azure` (und jedes Publish nach Azure Container Apps oder Kubernetes) hängt mit Aspire 17 nicht mehr: Deploy-Parameter ohne Wert (öffentliche Adressen, Administrator, Mailserver) sind jetzt optional, denn Aspire 17 fragt nach einem leeren Pflichtparameter, und ohne Aspire-CLI antwortet niemand. Sie starten weiterhin leer.

## 0.0.1.94 (2026-11-16)

### Hinzugefügt

- Seite **Lokale Kopien** (`/admin/local-copies`, Seitenschlüssel `local-copies`, `Settings.Manage`, nur Systemorganisation, kommt mit `AddCoworkeeClientEntities`): jede Entitätsmenge, die gespiegelt werden könnte (OData-Sets mit einer `Guid`-`Id`), im Code markiert oder nicht, mit Kopie (nur Server, Speicher, SQLite oder automatisch), Zeilenlimit, Paketgröße, parallelen Seiten, Aktualisierungsintervall und Standardmodus, jeweils mit der Quelle, die entschieden hat (Standard, Attribut, Code, Service, Überschreibung); je Set in einem Sheet bearbeitbar, auf den Code zurücksetzbar. Änderungen wirken live: die API liest die Überschreibungen mit `IOptionsMonitor`, offene Clients erfahren es (`global:client-entities`), laden das Manifest neu und beginnen nur die Kopien neu, deren Einstellungen sich geändert haben. Siehe [Zur Laufzeit ändern](../ui/client-entities.de.md#zur-laufzeit-andern-die-seite-lokale-kopien).
- Konfiguration `Coworkee:ClientEntities:Sets:{EntitySet}` mit `Copy` (`Off`, `Memory`, `Sqlite`), `MaxRows`, `BatchSize`, `ParallelPages`, `RefreshInterval` und `DefaultMode` (`Client`, `Server`), angewendet nach Attribut, Optionen und Dienst: `Off` lässt ein markiertes Set auf dem Server, `Memory`/`Sqlite` spiegelt auch ein nicht markiertes. Die Seite speichert sie als App-Konfiguration (Abschnitt vom Settings-Modul registriert).
- `ClientEntitySettings.Copy` und `ClientEntitySettings.DefaultMode`; das Manifest trägt beide (`ClientEntitySetInfo.Copy`, `.DefaultMode`). Der Client hält ein Set in der Engine, die der Server nennt; `Sqlite` ohne SQLite-Paket oder natives SQLite bleibt im Speicher und schreibt eine Warnung ins Log. Ohne Wert entscheidet die Client-App wie bisher.
- `IClientEntityEngine.OpenRequested<T>(key)` (ein Store unabhängig von der eigenen Zeilentyp-Wahl der Engine) und `IClientEntityEngine.IsAvailable`; beide haben Standardimplementierungen, eigene Engines brauchen keine Änderung. `ClientEntities.Reconfigured` meldet Tabellen, dass sich die Einstellungen eines Sets geändert haben.
- `GET /api/v1/client-entities/admin` (`GetClientEntityAdmin`, `Settings.Manage`).
- Virenscan der Uploads (`Coworkee.Storage`): `IVirusScanner` mit `ScanAsync(content, fileName)` und `VirusScanResult` (`Clean`, `NotScanned`, `Infected` mit dem Fund, `Failed`; `RefusalFor(fileName)`). Der Standard `ClamAvVirusScanner` fragt clamd (`INSTREAM`) unter `ConnectionStrings:antivirus`; ohne diesen Connection String geht jede Datei durch (einmal auf Information geloggt), mit ihm lehnt ein Fund die Datei mit seinem Namen ab und ein clamd ohne Urteil lehnt sie als nicht geprüft ab. Dateien, Datensatz-Anhänge, Chat-Dateien und Registrierungsdokumente rufen ihn, bevor sie eine Datei speichern; ein eigener `IVirusScanner` ersetzt den Standard. Kein Handlungsbedarf: Ohne `ConnectionStrings:antivirus` ändert sich nichts. Siehe [Virenscan](../modules/storage.md#virenscan).
- AppHost: `options.UseAntivirus()` fügt einen ClamAV-Container `clamav` hinzu (`clamav/clamav:1.4`, Streams bis 2 GB, lokal mit den Signaturen des Images), der in Deployments mitgeht (1,5 CPU, 3 GiB und TCP-Ingress innerhalb der Umgebung auf Container Apps), und gibt jedem Dienst mit `Coworkee.Storage` außer den Migrationen `ConnectionStrings:antivirus`; `options.UseAntivirus(clamd)` nimmt einen eigenen clamd, `builder.AddClamAv()` den Container ohne `AddCoworkeeApp`.
- CLI, Template und Studio: die Option `antivirus` (`coworkee new --antivirus`, `coworkee add antivirus`, `coworkee remove antivirus`, die Karte *Virenscan* bei der Infrastruktur im Studio; das Preset *SaaS platform* hat sie an).
- Seite Dienste: Health Checks mit dem Tag `CoworkeeServicesOptions.HealthCheckTag` sind Kacheln mit Zustand und Beschreibung (ClamAV als `antivirus`: *Läuft* mit Version und Signaturdatum, *Eingeschränkt*, solange er seine Signaturen lädt). `ServiceHealth.Degraded` und `ServiceDto.Description` sind neu; Code, der über `ServiceHealth` verzweigt, behandelt `Degraded`.

### Behoben

- `ApiException.Message` ist der lesbare Grund: die Validierungsmeldungen, sonst der Titel des Problems, sonst sein Code, sonst der Status. Komponenten, die nur die Meldung zeigen, nannten bisher den Code: Ein abgelehnter Upload auf der Seite **Dateien** hieß *ApiException: validation*, jetzt *ApiException: Could not complete the security scan on the uploaded file.* (oder die Größen- oder Typregel). `SnackbarApiExtensions.Describe` liefert dieselbe Meldung. Code, der `exception.Message` mit einem Code verglich, vergleicht `exception.Code`. Siehe [Die eigene API aufrufen](../ui/client.md#die-eigene-api-aufrufen).
- Die Seite **Dateien** ist live: Uploads, neue Ordner, Umbenennungen, Verschiebungen und Löschungen anderer Sitzungen (`type:StoredFile`, `type:FileFolder`) laden das Laufwerk einmal je Schwall neu, und der Ordner, in dem der Benutzer ist, bleibt offen. Siehe [Dateien](../features/files.md#die-seite-dateien).
- Ein Schwall von Realtime-Änderungen (ein Ereignis je geänderter Zeile, etwa ein Sync-Job, der 40 Sendungen aktualisiert) rendert eine offene `CoworkeeDataTable` nicht mehr zweimal je Ereignis: die Ereignisse starten nur die Wartezeit, die Tabelle rendert einmal nach ihrem einen Neuladen. In CoShipee kostete das auf der Sendungsseite jede Minute 1,5 bis 3,4 Sekunden blockierten Browser; Anfragen und Klicks warteten so lange.

## 0.0.1.91 (2026-11-15)

### Hinzugefügt

- Die Admin-Benutzerseite nimmt Reiter von Modulen und Apps auf: `services.AddUserDetailTab<TComponent>(title, permission, icon, order)`; die Komponente bekommt `[Parameter] Guid UserId`, der Reiter erscheint nur mit seiner Berechtigung.
- Die Admin-Benutzerseite hat den Reiter **Dateien** (`Files.View`): die Registrierungsunterlagen des Benutzers und seine anderen Uploads getrennt, mit Vorschau und Download, live.
- Der Dokumentschritt der Registrierung zeigt jedes Dokument als Ablagefläche mit seiner Regel in Worten (*Bilder, PDF · bis 10 MB*), die gewählte Datei mit Name, Größe, Typ-Symbol und einer Schaltfläche zum Entfernen, prüft Typ (auch Platzhalter) und Größe im Browser vor dem Absenden und listet über der Schaltfläche die noch fehlenden Pflichtdokumente. Die Prüfungen des Servers bleiben gleich; ohne Skript funktionieren die normalen Dateifelder wie bisher. Siehe [Registrierung](../security/registration.md).
- Coworkee Studio, Schritt *Anmeldung*: die sieben Layouts `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack` und `Minimal`, jedes mit einer eigenen animierten Skizze, und nur die Optionen, die das Layout bietet. Jeder Hintergrund (Seite, Formularseite, Medienseite, Panel, Poster, Karten dahinter) ist der des Themes, ein Bild oder Video, eine Farbe oder ein Verlauf; die neue Verlaufssteuerung hat einen Vorschaubalken mit ziehbaren Stopps (ein Klick fügt einen in der Farbe an dieser Stelle hinzu), einen Farbwähler, Position und Löschen je Stopp, die Art (linear, radial, konisch), den Winkel und *Animiert*. Die Karte *Aussehen* hat Seite, Oberfläche `Solid`/`Glass`, *Aurora*, Abdunkeln, Neigung und Logogröße, wo das Layout sie hat. Siehe [Coworkee Studio](../getting-started/studio.md#anmeldung).
- CLI und App-Spezifikation: `signInLayout` nimmt die neuen Layouts; neue Optionen (und `branding`-Schlüssel) `signInBackground`, `signInPageFill`, `signInPanelFill`, `signInBackgroundDim`, `signInSurface`, `signInAnimation`, `signInTilt` und `signInLogoSize`, geprüft wie die Anmeldeseiten sie prüfen (Farben, zwei bis acht Stopps, Wertebereiche) und mit Warnung weggelassen, wo das Layout sie nicht bietet. Die Hintergrunddatei geht in den AppHost (`options.SignIn.BackgroundUrl`, eine lokale Datei nach `wwwroot/media`); Füllungen und Aussehen nach `Coworkee:Auth:Design` der `appsettings.json` von Auth-Server und API; `coworkee add` überträgt sie ebenso. Spezifikationen mit den alten Layouts `Glass` oder `Aurora` werden zu `Card` mit `signInSurface Glass` oder `signInAnimation Aurora`. `signInMediaSide` hängt jetzt vom Layout ab (`Split`, `Slide`, `Spotlight`, `Poster`) statt vom Medium. Siehe [Füllungen der Anmeldeseiten](../getting-started/cli.md#fullungen-der-anmeldeseiten).
- Anmeldestile **Spotlight** (der Hintergrund füllt den Bildschirm, das Formular schwebt in einem Panel voller Höhe an einem Rand, auf Telefonen ein Bottom Sheet), **Poster** (zwei Spalten ohne Karte: der App-Name in riesigen Buchstaben mit dem Anmeldetitel als Claim, eine ruhige Formularseite mit Linien-Eingabefeldern), **Stack** (die Formularkarte vor zwei geneigten Karten, die sich zwischen Anmeldung und Registrierung drehen, Option `Tilt`) und **Minimal** (keine Karte, ein großes Logo mit `LogoSize`, das Formular direkt auf dem Hintergrund). Alle funktionieren hell und dunkel, auf Telefonen und ohne Bewegung für alle, die das wünschen. Siehe [Anmeldeseiten](../security/sign-in-pages.de.md#layouts).
- Beide Hintergründe eines Anmeldedesigns können neben Bild oder Video eine Farbe oder ein Verlauf sein: `PageFill` und `PanelFill` (`SignInFill` mit `Color` oder `Gradient`: linear, radial oder konisch, Winkel, bis zu 8 Farbpunkte, auf Wunsch animiert; Farben als Hex, `rgb()`/`hsl()` oder eine Theme-Farbe wie `primary`). Auth-Server, Vorschau und Keycloak-Theme bauen sie nur aus geprüften Teilen neu zusammen, und Text auf einer Füllung wird je nach ihrer Helligkeit hell oder dunkel. Siehe [Hintergründe](../security/sign-in-pages.de.md#hintergrunde-dateien-farben-und-verlaufe).
- `SignInLayoutOptions.For(layout)` sagt, welche Optionen ein Layout zeigt (Beschriftungen seiner zwei Hintergründe und seiner Seite, Oberfläche, Animation, Abdunkeln, Neigung, Logogröße); Admin-Karte, Doku und Studio nutzen es.
- Die Admin-Karte eines Anmeldedesigns zeigt nur die Optionen des gewählten Layouts, mit einem Füllungseditor je Hintergrund (*Vom Theme*, *Bild oder Video*, *Farbe*, *Verlauf*) und einer Verlaufssteuerung mit mehreren Farbpunkten: Live-Vorschau, Klick auf die Leiste fügt einen Punkt mit der Farbe an dieser Stelle hinzu, Ziehen oder Pfeiltasten verschieben ihn, je Punkt Farbe, Theme-Farbe und Position, dazu Art, Winkel, Animation und Vorlagen. Beides sind Komponenten der Bibliothek (`FillEditor`, `GradientEditor` in `Coworkee.Client.Blazor.Components.Editors`). Die Vorschaubilder der Layouts zeigen die Füllungen des Designs.
- Der Aspire-App-Host reicht `Surface`, `Animation`, `Tilt`, `LogoSize`, `PageFill` und `PanelFill` aus `options.SignIn` an Auth-Server und API weiter.

### Geändert

- **Glass** und **Aurora** sind keine Layouts mehr, sondern Optionen von **Card**: `Surface = Glass` und `Animation = Aurora` (Spotlight und die anderen Layouts bieten sie an, wo sie passen). Gespeicherte Designs funktionieren weiter: `Layout` `Glass` gilt als Card mit Glasoberfläche (sein Medium wird zum Seitenhintergrund, wenn es keinen hat), `Aurora` als Card mit Aurora; das nächste Speichern auf der Seite **Anmeldung** legt die neue Form ab. `SignInLayouts.Glass` und `SignInLayouts.Aurora` bleiben, sind aber veraltet, `SignInLayouts.All` nennt die sieben Layouts. Eine eigene `Pages/_DesignGlass.cshtml` oder `_DesignAurora.cshtml` des Auth-Hosts gewinnt weiterhin. Eigenes CSS für `body.layout-glass` oder `body.layout-aurora` zielt jetzt auf `body.layout-card.surface-glass` und `body.layout-card.with-aurora`; das Milchglas-Panel ist `.panel.glass`.
- Die Aurora wandert in den Farben der Seitenfüllung, wenn es eine gibt, und liegt über dem Seitenhintergrund.

## 0.0.1.90 (2026-11-15)

### Behoben

- Die Dokumente auf der Admin-Seite **Anmeldung** zeigen in Apps mit Lokalisierung ihre ganze Regel (*Reisepass · Pflicht · PDF-Dokument · bis 10 MB*); sie zeigten nur den Namen, weil die Liste den Namen des Dokuments übersetzte statt des Regeltexts.

## 0.0.1.89 (2026-11-15)

### Breaking Changes

- Dokumente bei der Registrierung brauchen einen Store im Auth-Host. Apps mit `Coworkee.Files` nehmen `typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule)` in das `DependsOn` ihres Auth-Moduls auf (`coworkee update` weist darauf hin); ohne Store überspringt die Registrierung die Dokumente.

### Behoben

- Dokumente bei der Registrierung funktionieren in Apps, deren Auth-Host kein `Coworkee.Files` lädt: Sie im Admin einzuschalten hielt den Auth-Server dauerhaft an (eine Options-Validierung schlug bei jedem Start fehl, niemand konnte sich anmelden). Das neue `CoworkeeFileRegistrationDocumentsModule` (`Coworkee.Files`) bringt Store und Datei-Tabellen in einen Auth-Host, ohne Datei-API; der Auth-Host der Vorlage hängt davon ab. Apps nehmen `typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule)` in das `DependsOn` ihres Auth-Moduls auf; `coworkee update` weist darauf hin. Siehe [Registrierung](../security/registration.md#wohin-die-dokumente-gehen).
- Angeforderte Dokumente ohne Store halten den Auth-Server nicht mehr an: Die Registrierung überspringt den Dokumentschritt und schreibt einen Fehler mit dem fehlenden Store ins Log.
- Die Dokumente auf der Admin-Seite **Anmeldung** sind eine Liste von Regeln, eine Zeile je Dokument (*Reisepass · Pflicht · PDF-Dokument · bis 10 MB*), hinzugefügt und bearbeitet in einem Dialog. Die erlaubten Dateitypen sind ein Feld mit einer Liste von Chips, und die größte Datei steht auf einer Linie mit ihrer Einheit (KB, MB, GB), beide in der Variante des Formulars um sie herum. Listeneinträge, die im Dialog eines Einstellungsformulars bearbeitet werden, tragen ihren `[Display(Name)]` als Beschriftung (*Erlaubte Dateitypen*) statt des Property-Namens (*ContentTypes*), und die optionalen Übersetzungen stehen am Ende.

## 0.0.1.88 (2026-11-15)

### Hinzugefügt

- Anmeldedesigns je Theme: Neben dem Standarddesign enthält `Coworkee:Auth:Design:Designs` benannte Designs (`Key`, `Name`, Layout, Medium und seine Seite, Seitenhintergrund und Abdunklung), und ein Theme nennt eines mit dem neuen `CoworkeeTheme.SignInDesign` (Theme-Option `SignInDesign`, eine Auswahl im Theme-Editor; `AppTheme.Options` setzt es für die Themes einer App). Die Anmeldeseiten zeigen das Design des zuletzt im Browser verwendeten Themes (das BFF nennt es in der Autorisierungsanfrage als `coworkee_theme`, der Auth-Server hält es in seinem Cookie `coworkee-theme`; nur mitgelieferte oder veröffentlichte Themes der Systemorganisation zählen, mit ihren Farben und ihrem Logo), sonst das des Standard-Themes, sonst das Standarddesign, auch bei einem Design, das es nicht mehr gibt. Die Keycloak-Seite zeigt das Design des Standard-Themes. Texte, App-Name und Ladebildschirm bleiben die des Standarddesigns. Bestehende Konfigurationen sehen aus wie bisher; nichts zu tun. Siehe [Designs je Theme](../security/sign-in-pages.md#designs-je-theme).
- Zwei neue Anmelde-Layouts, auf dem Auth-Server und im Keycloak-Login-Theme: `Glass`, eine Milchglas-Karte über dem Seitenhintergrund, dem Medium oder einem Verlauf aus den Theme-Farben, und `Aurora`, eine Karte über langsam wandernden Feldern aus Primär-, Sekundär- und Tertiärfarbe des Themes (still bei reduzierter Bewegung). Das Stylesheet hat die neue Variable `--tertiary` (Palette `Tertiary`), das Keycloak-Theme `--cw-secondary` und `--cw-tertiary`. Eine App mit einem eigenen Layout namens `Glass` oder `Aurora` behält es (ihre View gewinnt); eine, die den Namen zu `SignInLayouts` hinzugefügt hat, sieht die Kachel doppelt und entfernt ihren Eintrag.
- Admin-Seite *Anmeldung*, Tab *Darstellung*: Die Karte *Anmeldedesigns* zeigt das Standarddesign und die benannten als Kacheln mit den Themes, die sie zeigen, fügt sie hinzu, dupliziert, benennt um und löscht sie (das Löschen nennt die Themes, die dann das Standarddesign zeigen); die Karte darunter bearbeitet das gewählte Design und zeigt seine Vorschau. Neue Komponenten `SignInDesignList`, `SignInLayoutThumb` und `SignInDesignSelect`; `SignInDesignCard.Value` ist jetzt ein `SignInLook` (die Basis von `SignInDesign` und `NamedSignInDesign`) mit `Defaults`, `Title` und `Description`.

### Behoben

- Admin-Seite *Anmeldung*, Tab *Registrierung*: Die Dokument-Karte sagt, wofür sie da ist. *Dokumente bei der Registrierung* mit kurzer Erklärung, der Schalter *Neue Benutzer nach Dokumenten fragen* zeigt die angeforderten Dokumente (je eine Karte mit Namen oder *Dokument 1* und *Pflicht*/*Optional*), der Button heißt *Dokument anfordern*, und eine leere Liste sagt, dass die Registrierung den Schritt überspringt.
- Admin-Seite *Anmeldung*: Der Tab *Darstellung* hat wieder die Karte *Keycloak-Anmeldeseite* mit dem Button *Nach Keycloak übernehmen* (sie war nur auf der Seite Themes geblieben, als das Design umzog). Sie erscheint überall dort, wo die API ein Keycloak-Login-Theme pflegt, also bei lokalen Läufen.
- Anmeldung über Keycloak auf Azure Container Apps: Der Auth-Server fragte den Realm unter `http://keycloak:8080` an, was Container Apps nicht auflöst (ein App-Name antwortet nur auf Port 80), und antwortete nach dem Timeout mit 500. Er nimmt jetzt den Keycloak-Endpunkt so, wie ihn jedes Ziel auflöst, wie die Migrationen: `http://keycloak:8080` in Docker Compose und Kubernetes, die öffentliche Adresse auf Container Apps. Zum Übernehmen neu deployen.

## 0.0.1.87 (2026-11-14)

### Geändert

- Admin-Seite *Anmeldung*: eine eigene Oberfläche statt der allgemeinen Formulare. Tabs *Methoden*, *Sicherheit*, *Registrierung*, *Darstellung* und *Texte* mit einer Karte je Thema: eine Segmentauswahl für die Anmeldemethoden, Schalter, Zahlen mit Einheiten, erlaubte E-Mails als Chips, die Registrierungsdokumente als Liste, die Texte je Sprache mit Sprachumschalter und eine Speicherleiste mit Änderungsstand und *Verwerfen* in der klebenden Tab-Leiste. Die Speicherung bleibt, wie sie war (Einstellungen, der Teil `Registration` der App-Einstellungen, der Abschnitt `Coworkee:Auth:Design`), daher zeigt und ändert *Einstellungen* dieselben Werte; ein festgelegter `ModeOverride`, gesperrte oder ausgeblendete Konfigurationswerte sowie fehlende Einstellungen oder ein fehlender Dokumentenspeicher werden berücksichtigt. `SignInDesignCard` bearbeitet jetzt einen `Value`, den die Seite übergibt, und hat keinen eigenen Speichern-Knopf mehr. Neue Komponente `SettingField` (eine Einstellung als Bedienelement ihres Typs) sowie `SettingsModel.Definition`, `Get`, `Set`, `Editable` und `Select`. Siehe [Anmeldeseiten](../security/sign-in-pages.md#auf-der-seite-anmeldung).

### Behoben

- Der Vorschaudialog der Anmeldeseite startet wie jeder andere Dialog versteckt mit der Initial-Klasse von MudEx (`MudExCss.Classes.Dialog.Initial`) und blitzt vor seiner Öffnungsanimation nicht mehr kurz auf. Ein Test schlägt jetzt für jeden `<MudDialog>` der Bibliothek ohne die Klasse fehl.
- Klebende Leisten folgen dem Layout: Die Tab-Leiste von `StickyMergeTabs`, die klebende Toolbar der Einstellungsformulare und die Facetten einer Tabelle kleben an der neuen CSS-Variable `--cw-sticky-top`, unter der oberen App-Leiste oder ganz oben, wenn die Kopfleiste links, rechts oder unten sitzt (dazu die Notch eines Telefons), statt immer unter einer oberen Leiste. Die klebende Tab-Leiste hat die Oberflächenfarbe als Hintergrund und einen Schatten, verschmilzt mit der Toolbar des offenen Panels in deren Höhe, ohne ihre Knöpfe zu verdecken, und überlässt auf Telefonen das Kleben dieser Toolbar.

### Geändert

- Nextended 10.1.65 und MudBlazor.Extensions 9.13.0: xlsx-, csv- und pptx-Dateien öffnen sich in den Tabellen- und Folien-Editoren von MudEx (in Dateivorschauen schreibgeschützt), dessen Dialoge mit der MudEx-Animation. Apps, die diese Pakete pinnen, heben sie an (`coworkee update` macht das); MudExFileDisplayExcel, MudExFileDisplayExcelUniver, MudExFileDisplayPresentation und `IMudExFileService.ReadExcelFile` gibt es nicht mehr.

## 0.0.1.86 (2026-11-14)

### Hinzugefügt

- Anmeldeseite: ein optionaler Seitenhintergrund (`Coworkee:Auth:Design:BackgroundUrl`, Bild oder Video, mit `BackgroundDim` zum Abdunkeln) hinter der ganzen Seite in jedem Layout, unabhängig vom Medium des Feldes, auch im Keycloak-Login-Theme und in `options.SignIn` des Aspire-AppHosts. Die Karte auf der Themes-Seite bearbeitet ihn (mit Dateiauswahl) und bekommt einen Knopf *Vorschau*, der die echte Anmeldeseite mit dem ungespeicherten Design in einem Rahmen zeigt. Die Content Security Policy der Web-App erlaubt dafür die Origin des Auth-Servers in `frame-src`; Apps mit eigener `ContentSecurityPolicy` ergänzen sie für die Vorschau selbst. Videos auf den Kontoseiten stehen still, wenn das System reduzierte Bewegung verlangt. Gespeicherte Designs ohne die neuen Werte sehen aus wie bisher; Apps ändern nichts. Siehe [Anmeldeseiten](../security/sign-in-pages.md).
- Admin-Seite *Anmeldung* (`/cw/admin/sign-in`, Seitenschlüssel `sign-in`, `Settings.Manage`, im Menü für die Systemorganisation): die ganze Anmelde- und Registrierungskonfiguration an einem Ort, mit den Formularen der Einstellungsseite. Die Einstellungsgruppen *Anmeldesicherheit* und *Konten*, der Teil `Registration` der App-Einstellungen, die Karte *Anmeldeseite* (von der Themes-Seite hierher verschoben, die jetzt dorthin verlinkt) und die Texte der Anmeldeseite. Nichts wird anders gespeichert; die Einstellungsseite zeigt alles wie bisher. Siehe [Anmeldeseiten](../security/sign-in-pages.md#auf-der-seite-anmeldung).
- Texte der Anmeldeseite: `Coworkee:Auth:Design:Texts` (`Title`, `Subtitle`, `Notice`, jeweils mit einem Wörterbuch je Sprache `Titles`, `Subtitles`, `Notices`) und `ShowAppName` (Standard `true`), kodiert auf der Anmeldeseite gerendert und an das Keycloak-Login-Theme weitergegeben. Ohne Werte bleibt die Seite genau wie bisher; Apps ändern nichts.
- Einstellungen: Eine Definition kann einen `fixedValue` tragen (`Add(..., fixedValue: ...)`, `SettingDefinitionDto.FixedValue`), schreibgeschützt mit Hinweis angezeigt. `Auth.LoginMode` nutzt ihn für `Coworkee:Auth:External:ModeOverride`; setz den Override deshalb auch für die API.
- `SettingsForm` nimmt `Groups` (nur diese Einstellungsgruppen), `AppConfigurationEditor` nimmt `Only` (nur diese Eigenschaftspfade, der Rest wird unverändert gespeichert). Beide laden neu, wenn jemand speichert: ein `SettingsForm` über das Einstellungsthema seines Bereichs, außer es hat ungespeicherte Änderungen, ein `AppConfigurationEditor` über das neue Thema `type:ConfigurationEntry` (`ConfigurationEntry` ist `[Realtime(Settings.Manage)]`, der Schlüssel als Id, nie der Wert).

### Geändert

- Die `.gitignore` des Templates ignoriert `.data/`, wo der App-Host den lokalen Blob-Speicher und SQLite-Dateien ablegt (`Coworkee.Aspire` `BlobRoot`); `coworkee update` ergänzt die Zeile in bestehenden Apps.

### Behoben

- Das Speichern der App-Einstellungen (Abschnitt `Coworkee`) löscht nicht mehr die Werte eines darin registrierten Abschnitts wie des Anmeldedesigns `Coworkee:Auth:Design` und führt sie nicht mehr als geändert.

## 0.0.1.85 (2026-11-13)

### Geändert

- Nextended 10.1.64: Generierte Typen tragen `[GeneratedCode("Nextended.CodeGen", null)]`; der erste Build nach dem Update ergänzt diese Zeile einmal in jeder generierten Datei (committen), `Defaults(d => d.GeneratedCodeAttribute(false))` lässt die Dateien, wie sie waren. Die Fluent-Konfiguration nimmt Typen und Attribute typisiert: `Attribute<T>(args)` (typisierte Aufrufe addieren sich), `BaseType<T>()`, `Interface<T>()` und für TypeScript `IncludeTypesWithAttribute<T>()`. `BaseType(null)` braucht jetzt einen Cast: `BaseType((string?)null)`. Apps, die Nextended-Pakete pinnen, heben sie auf 10.1.64 (`coworkee update` macht das). Siehe [Im Code konfigurieren](../fundamentals/dtos.md#im-code-konfigurieren-fluent).

## 0.0.1.84 (2026-11-13)

### Behoben

- Tests: `DatabaseFixture.ResetAsync()` lässt auf SQL Server keinen Test mehr scheitern, wenn Hintergrundarbeit der App (Outbox, Jobs, eine Anfrage des Tests davor) mit ihm in einen Deadlock gerät. Das Zurücksetzen läuft mit `DEADLOCK_PRIORITY LOW`, SQL Server rollt also das Zurücksetzen statt der Arbeit der App zurück, und es läuft erneut (Fehler 1205, bis zu 20-mal), so wie Postgres eine nicht erhaltene Sperre schon wiederholt. Apps ändern nichts. Siehe [Testen](../testing.md).

### Geändert

- Nextended 10.1.63: Die Member eines generierten DTOs (und seines TypeScript-Typs), dessen Entity eine über mehrere Dateien verteilte `partial`-Klasse ist, kommen in fester Reihenfolge, nach Dateipfad und dann Position, statt in der Reihenfolge, in der der Compiler die Dateien bekam (Visual Studio, CLI und inkrementelle Builds unterschieden sich, z. B. sprang eine Property einer zweiten partial-Datei zwischen erster und letzter Stelle). Typen aus einer Datei werden generiert wie bisher. Apps, die Nextended-Pakete pinnen, heben sie auf 10.1.63 (`coworkee update` macht das); einmal neu generieren und die umsortierten Dateien committen.

## 0.0.1.83 (2026-11-12)

### Hinzugefügt

- `FacetBehaviorAttribute.Display`: die Darstellung der Werte einer Facette (`[FacetDisplay]`, `[CountryCode]`) im Code, für Entities, die das Attribut nicht tragen können: `services.ConfigureFacet<Shipment>(x => x.LoadingPort, f => f.Display = "port")`. Gesetzt gewinnt sie über das Attribut der Property, ungesetzt gilt das Attribut wie bisher. Apps ändern nichts. Siehe [Facetten ohne Attribute](../web/odata.md#facetten-ohne-attribute).

## 0.0.1.82 (2026-11-12)

### Hinzugefügt

- KI-Assistent: Abfragen von Datensets, die der Browser als [Client-Entities](../ui/client-entities.md) hält, werden aus der lokalen Kopie beantwortet, in Millisekunden statt mit einer Datenbankabfrage. Ein `query_data` auf ein Set, das das Fenster in `AiUiContext.LocalSets` nennt, streamt ein `client_query`-Ereignis; das Fenster beantwortet es aus der Kopie und schickt die Zeilen (in der Form des Server-Werkzeugs) an `POST /api/v1/ai/sessions/{id}/client-results`. Der Server führt die Abfrage selbst aus, wenn die Kopie sie nicht beantworten kann oder innerhalb von `Ai.LocalQueryTimeout` Sekunden (standardmäßig 4) keine Antwort kommt; `Ai.LocalQueries` = `false` schaltet es ab. Das Audit kennzeichnet diese Aufrufe mit dem Kanal `chat-local`. Antworten kann nur der Benutzer des laufenden Durchlaufs, und nur `query_data` geht an den Browser; `global_search`, Änderungen und MCP bleiben auf dem Server. Apps ändern nichts. Mit mehreren API-Instanzen die Anfragen eines Benutzers an dieselbe Instanz leiten (Sticky Sessions), sonst antwortet der Server nach der Wartezeit. Siehe [Antworten aus den lokalen Daten des Browsers](../modules/ai.md#antworten-aus-den-lokalen-daten-des-browsers).
- `IClientDataCache.LocalSets` und `QueryLocallyAsync(entitySet, query)`: die Sets, die gerade lokal antworten, und eine Abfrage aus der lokalen Kopie als `LocalRows` (Zeilen nach Feldnamen und die Gesamtzahl), oder `null`, wenn nur der Server es kann, auch wenn sie weniger Felder hätte als die Antwort des Servers. `ClientEntitySetInfo.Fields` (Manifest von `GET /api/v1/client-entities`) nennt die Felder, die `query_data` vom Set für den Benutzer liefert. `IAssistantApi` hat `SendClientResultAsync`; eine eigene Implementierung von `IAssistantApi` ergänzt es.
- KI-Assistent: `list_data_sets` nennt die `indexed`-Felder jedes Sets (`DataSetInfo.Indexed`): die erste Eigenschaft jedes Schlüssels und ungefilterten Index im EF-Modell des Sets und die, die das Set mit dem neuen `ODataEntityOptions<T>.IndexedFields(...)` angibt (`AddODataEntity<T>(set, permission, o => o.IndexedFields(s => s.HouseBill))`, für eine Tabelle einer fremden Datenbank, deren EF-Mapping Indizes weglässt). Die Beschreibungen von `list_data_sets` und `query_data` sagen dem Modell, auf ihnen zu filtern. Apps ändern nichts. Siehe [die Werkzeuge des Assistenten](../modules/ai.md#werkzeuge).

### Geändert

- KI-Assistent: `query_data` liest die Schlüssel der passenden Zeilen einmal und nimmt Gesamtzahl und Seite daraus statt einer Zählung und einer Seitenabfrage, ein Filter, den kein Index bedient, liest die Tabelle also einmal statt zweimal (6,9 Millionen Zeilen: 1,4 Millionen gelesene Seiten wurden 0,7 Millionen). Bis zu `Coworkee:OData:KeyedRowLimit` Schlüssel (Standard 50.000; `0` schaltet es ab); bei mehr passenden Zeilen zählt es wie bisher. Zeilen, Reihenfolge, Gesamtzahl und Felder bleiben gleich; ein Aufruf ohne `orderBy` liefert seine Zeilen in der Reihenfolge, in der die Datenbank die Schlüssel liest, die nie festgelegt war. Apps ändern nichts. Siehe [die Werkzeuge des Assistenten](../modules/ai.md#werkzeuge).

## 0.0.1.81 (2026-11-12)

### Hinzugefügt

- Facetten ohne Attribute: OData-Facetten, ihre Zählung und die Beschriftungen in Berichten lesen Facetten über Nextendeds `FacetRegistry`, im Code konfigurierte Facetten (Fluent `Facets<T>(...)` in einer `CodeGenConfig`-Klasse oder `FacetRegistry.Register`) zählen also wie `[ProvideFacet]`. Entities nur mit Attributen funktionieren wie bisher. Siehe [Facetten ohne Attribute](../web/odata.md#facetten-ohne-attribute) und [Im Code konfigurieren](../fundamentals/dtos.md#im-code-konfigurieren-fluent).
- Gravatar für Benutzer-Avatare: `UserAvatar` (und damit `UserCard`, das Kontomenü, Chat, Kommentare, Workflows, Protokolle, Profil- und Personenseite) zeigt den Gravatar eines Benutzers, solange er kein Bild hochgeladen hat, und die Initialen, wenn gravatar.com keinen hat (`d=404`). Mit hochgeladenem Bild wird gravatar.com nie gefragt. `UserCardDto` hat das neue optionale `GravatarHash` (SHA-256 der getrimmten, kleingeschriebenen E-Mail-Adresse; null mit Bild). Neue Einstellung `Theme.Gravatar` (*Gravatar-Bilder*, System, Organisation oder Benutzer, Standard `true`): `false` zeigt nur die Initialen, und kein Browser fragt bei gravatar.com an. Datenschutz: Mit eingeschalteter Einstellung erhält gravatar.com den Hash der E-Mail-Adresse und die IP-Adresse des Betrachters; Apps, die das nicht dürfen, setzen `Theme.Gravatar` auf `false` (etwa `seed.Settings["Theme.Gravatar"] = "false"`). Siehe [Personen](../ui/client.md#personen).

### Geändert

- Nextended 10.1.61 (`Coworkee.CodeGen` bringt Nextended.CodeGen 10.1.61: Fluent-Facetten, `ViewDefaults`, `OrderLast`, `DeleteStaleFiles`). Apps, die `Nextended.Core` unter 10.1.61 pinnen, scheitern beim Restore mit NU1605: `coworkee update` hebt die gepinnten Nextended-Pakete an.

### Behoben

- App-Leiste am linken oder rechten Rand: Die Leiste ließ sich seitwärts scrollen. `overflow-y: auto` allein macht `overflow-x` zu `auto`, und der Konto-Button behielt sein `ml-2` (eine `!important`-Abstandsklasse, gegen die das `margin: 0` der Seitenleiste verlor) und stand damit 8 px über die 64 px breite Leiste hinaus; in einem Fenster, das für die Leiste zu niedrig ist, kam deren senkrechte Bildlaufleiste dazu. Die Seitenleiste blendet waagerechten Überlauf jetzt aus, nutzt eine schmale Bildlaufleiste, nimmt ihren Buttons die Außenabstände und lässt Name und Impersonation-Chip Platz für die Bildlaufleiste; der Aufklapppfeil des Konto-Buttons ist dort wie vorgesehen ausgeblendet (der Selektor nannte eine Klasse, die MudBlazor nicht verwendet). Leisten oben und unten bleiben unverändert.

## 0.0.1.80 (2026-11-12)

### Geändert

- Nextended 10.1.59 (`Coworkee.CodeGen` bringt Nextended.CodeGen 10.1.59): Der Generator hält keinen Zustand mehr zwischen Kompilierungen, parallel von einem Compiler-Server gebaute Module mit `codegen.json` (Visual Studio, `dotnet build` der Solution) schreiben keine DTOs mehr in die Ordner der anderen. `Coworkee.CodeGen` setzt `UseSharedCompilation` nicht mehr auf `false`; diese Projekte kompilieren wieder im gemeinsamen Compiler-Server. `coworkee update` hebt die gepinnten Nextended-Pakete an (`Nextended.Core`, `Nextended.Web`, `Nextended.CodeGen`, `Nextended.Aspire.Hosting.*`). Änderungen an Nextended sind additiv: Eine App darf jede neuere Nextended-Version pinnen, aber keine ältere als die, die Coworkee referenziert (NU1605).

## 0.0.1.79 (2026-11-11)

### Behoben

- Befehlspalette: Ihr Hintergrund lag über der Palette, Treffer ließen sich nicht anklicken. Die App-Leiste ist ein Stapelkontext (fixiert mit z-index) und enthielt die Palette, deren Dialog keinen eigenen z-index unter den 1450 des Hintergrunds hatte. Die Palette sitzt jetzt neben der App-Leiste (die Leiste zeigt nur den Suchknopf, `CommandPaletteButton`) und ihr Dialog liegt über ihrem Hintergrund, in jeder Position der Kopfleiste, in der zweiten Leiste, im Überlaufmenü und verborgen. Apps, die `<CoworkeeCommandPalette />` in eine eigene Leiste setzen, setzen sie mit `ShowButton="false"` außerhalb dieser Leiste und öffnen sie über `<CommandPaletteButton OnClick="..." />`.

## 0.0.1.78 (2026-11-11)

### Behoben

- `CoworkeeDataTable`: Eine `PropertyColumn` über zwei oder mehr Navigationen (`o => o.Supplier.Organization.Name`) warf in jeder Zeile, in der eine Navigation vor der letzten null war, eine `NullReferenceException`, auch mit `CellTemplate` oder `Editable="false"` (MudBlazor 9.12 schützt nur den letzten Schritt des Zellausdrucks, und das Grid liest den Wert in jedem Fall zum Bearbeiten). Jede `PropertyColumn` mit Punkt-Pfad bekommt eine null-sichere Zell-, Sortier- und Gruppierfunktion in jeder Tiefe, auch in den Zeilen offener Gruppen; die OData-Pfade bleiben gleich. Siehe [Datentabellen](../ui/data-table.md#spalten-gruppierung-und-ansichten).

### Geändert

- Sicherheitsupdates: ASP.NET Core-, EF Core- und Microsoft.Extensions-Pakete 10.0.15 (`Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.14 hat die Sicherheitswarnung GHSA-wr8v-9x5q-ggcm, Schweregrad hoch), Aspire 13.6.5 (App-Host-SDK, `Aspire.Hosting.*`, `Aspire.Hosting.Testing`, `Aspire.StackExchange.Redis`; 13.6.4 hat GHSA-f7vh-h5g3-7jrh; `Coworkee.Aspire` referenziert `Aspire.Hosting.AppHost` 13.6.5 selbst, da die Nextended-Aspire-Pakete 13.6.4 mitbringen). Neue Apps bekommen sie; `coworkee update` hebt die festgelegten Aspire-Pakete und das App-Host-SDK an. Apps: ihre 10.0.14-Referenzen ebenfalls auf 10.0.15 anheben, sonst schlägt der Restore mit NU1605 fehl.
- Nextended 10.1.55 (`Coworkee.CodeGen` bringt Nextended.CodeGen 10.1.55 mit): Ein zweites `[AutoGenerateDto]` an einer Entity erzeugt ein weiteres DTO, eine View; eine Entity mit einem Attribut erzeugt dasselbe wie bisher. Siehe [DTOs und Mapping](../fundamentals/dtos.md#entities-markieren).

## 0.0.1.77 (2026-11-11)

### Behoben

- Enums über die Leitung: OData und die API senden Enum-Namen, aber `IODataClient`, `ApiClientBase` (und damit die Proxys der Application Services), Client-Entitäten und `Coworkee.Client` lasen nur mit Web-Standards, ein DTO mit Enum scheiterte also an `"Status":"Shipped"`. Alle nutzen jetzt `CoworkeeJson.Web` (`Coworkee.Contracts`): Namen und Zahlen lesen sich, `[Flags]` gehen als `"A, B"` hin und zurück, Request-Bodies tragen Namen (die Minimal APIs der API nehmen Namen und Zahlen an; ein eigener MVC-Controller braucht einen `JsonStringEnumConverter` in seinen `JsonOptions`). `Coworkee.Client` referenziert `Coworkee.Contracts`. Siehe [OData aus dem Blazor-Client](../web/odata.md#aus-dem-blazor-client).
- `CoworkeeDataTable`: Eine `PropertyColumn` über eine Navigation (`o => o.OrderStatus.Code`) warf eine `NullReferenceException`, wo die Navigation null war, sobald das Grid die geladene Seite gruppierte (Datenquelle, Client ohne `GroupAsync`) oder seine Zeilen sortierte, und ein Werttyp dahinter zeigte `0`. Solche Spalten bekommen null-sichere Sortier- und Gruppierfunktionen (außer die Seite setzt `SortBy`/`GroupBy`), die Zelle bleibt leer, die OData-Pfade bleiben gleich. `None`-Platzhalter in DTOs können entfallen. Siehe [Datentabellen](../ui/data-table.md#spalten-gruppierung-und-ansichten).

## 0.0.1.76 (2026-11-10)

### Geändert

- Benutzerverwaltung: Der Reiter *Rollen* ist eine filterbare Checkliste aller Rollen, die Rollen des Benutzers angehakt oben, mit Zähler (*3 von 12 zugewiesen*); der Reiter *Gruppen* zeigt oben *Mitglied in* und darunter die übrigen Gruppen als virtualisierte Checkliste (ohne Filtertext der Baum, Ebene für Ebene, mit Filtertext die Suchtreffer des Servers mit Pfad). *Rolle hinzufügen*, *Gruppe hinzufügen* und ihre Auswahllisten entfallen, und die Dialoge der Benutzerliste (*Rollen von Bob* …) sind sofort bedienbar. Eine angeklickte Zeile bleibt an ihrem Platz, bis sich der Filter ändert, der Reiter neu geöffnet wird oder ein Realtime-Neuladen nach drei Sekunden ohne Klick kommt. Alle drei Reiter sagen *Nur lesen*, wer sie nicht ändern darf. E2E-Tests, die `user-roles-add`/`user-roles-picker` klickten, haken die Rolle stattdessen in `user-roles-list` an; die Zeilen tragen `data-role`/`data-group` mit der Id. Siehe [Benutzerverwaltung](../features/identity.md#benutzerverwaltung).

### Behoben

- Azure Container Apps: SQL Server lief mit den Standardwerten 0,5 CPU und 1 GiB, ging unter Last der Speicher aus („insufficient system memory in resource pool 'internal'“), er lehnte Verbindungen schon beim Pre-Login-Handshake ab, und jede Anmeldung und jedes Laden einer Seite schlug fehl. Der SQL-Server-Container bekommt jetzt 1 CPU und 2 GiB; erneut deployen.
- Berechtigungen im Browser: Ein Server, der nicht antwortete (5xx, keine Verbindung), zählte als „keine Berechtigungen“: Die Navigation leerte sich und Seiten meldeten *Dir fehlt die Berechtigung für diese Seite*, obwohl der Benutzer angemeldet war. Nur eine Ablehnung (401, 403) bedeutet jetzt keine Berechtigungen; sonst bleiben die zuletzt bekannten Berechtigungen, `PermissionStore.Unavailable` ist gesetzt, die Seite zeigt *Der Server antwortet gerade nicht. Neuer Versuch läuft…*, und der Store fragt nach einigen Sekunden erneut.
- Realtime: Hinter mehreren Instanzen (Container Apps skaliert hoch) landeten der Negotiate-Request und der WebSocket danach auf verschiedenen Instanzen; die zweite antwortete 404, und die Verbindung stand erst nach einigen Versuchen. Der Client öffnet den WebSocket direkt (ohne Negotiate) und fällt auf die ausgehandelte Verbindung zurück, wo WebSockets nicht durchkommen.

## 0.0.1.75 (2026-11-10)

### Hinzugefügt

- CLI: `--codegen` für `coworkee module add`, `coworkee entity add` und `coworkee entity import` (MCP-Werkzeuge `add_module`, `add_entity`, `import_entities`: `codegen`). Statt `<Entity>Dto` und das Mapping einmalig zu schreiben, markiert die CLI die Entity mit `[AutoGenerateDto]`, verweist im Modul auf `Coworkee.CodeGen` (und `Riok.Mapperly`), legt daneben eine `codegen.json` an, wenn es keine gibt, und baut das Modul einmal; DTO und Mapping entstehen so bei jedem Build, und der nächste Build kompiliert. Standard-Mapping ist Mapperly, `--mapping Manual` nimmt die generierten Extension-Methoden. Referenzen müssen auf generierte Entities desselben Moduls zeigen; inverse Collections bleiben aus dem DTO draußen. Siehe [DTOs und Mapping](../fundamentals/dtos.md#mit-der-cli) und [CLI](../getting-started/cli.md#generierte-dtos).

### Behoben

- `Coworkee.CodeGen`: Projekte mit `codegen.json` kompilieren in einem eigenen Compiler-Prozess (`UseSharedCompilation` `false`). Nextended.CodeGen teilt seinen Generator zwischen den Kompilierungen eines Compiler-Servers; zwei parallel gebaute Module mit generierten DTOs schrieben deshalb DTOs in die Ordner des jeweils anderen und brachen den Build der Contracts. Apps mit eigenem Workaround können ihn entfernen.

## 0.0.1.74 (2026-11-10)

### Hinzugefügt

- Benutzerseite (*Administration › Benutzer › ein Benutzer*): Reiter *Allgemein*, *Rollen*, *Gruppen*, *Berechtigungen* und *Sitzungen*. Rollen und Gruppen sind filterbare, virtualisierte Tabellen; *Rolle hinzufügen* öffnet eine filterbare Liste, *Gruppe hinzufügen* den nachladenden Gruppenbaum mit seiner Suche (keine Liste der ersten 200 Gruppen mehr, Organisationen mit Tausenden Gruppen funktionieren also). Jedes Häkchen und jedes Entfernen speichert sofort für sich: Die Änderung erscheint, bevor der Server antwortet, Speichervorgänge laufen nacheinander im Hintergrund, ohne die Seite zu sperren, und ein fehlgeschlagener nimmt nur sein Element zurück und nennt den Grund in einer Snackbar. Die Reiter laden neu, wenn ein anderer Administrator Rollen, Gruppen oder Berechtigungen ändert (`RealtimeTopics.TenantPermissions`). *Berechtigungen* zeigt, was der Benutzer hat, mit Herkunft (Rolle, Rolle über eine Gruppe, Gruppe, direkt vergeben, berechnet), und vergibt ihm Berechtigungen direkt (`Identity.Permissions.Manage`). Die Reiter sind eigene Komponenten (`UserRolesTab`, `UserGroupsTab`, `UserPermissionsTab` in `Coworkee.Client.Blazor.Components.Users`, Parameter `UserId`) ([Benutzerverwaltung](../features/identity.md#benutzerverwaltung)).
- Benutzerliste: ein Aktionsmenü pro Zeile mit *Rollen…*, *Gruppen…*, *Berechtigungen…* und *Sitzungen…* (dieselben Komponenten in einem Seitenblatt), *Link zum Zurücksetzen des Passworts senden*, *Überall abmelden*, *Sperren*/*Entsperren*, *Anmelden als* und *Benutzer löschen*, jeweils mit ihrer Berechtigung. `UserRow` hat das neue optionale Mitglied `LockoutEnd`.
- Einzelne Änderungen statt ganzer Mengen, damit zwei Administratoren am selben Benutzer einander nichts zurücksetzen: `POST`/`DELETE /api/v1/identity/users/{id}/roles/{roleId}` (`AddUserRole`, `RemoveUserRole`, `Identity.Users.Manage`), `POST`/`DELETE /api/v1/identity/permissions/grants/{providerType}/{providerKey}/{name}` (`AddGrant`, `RemoveGrant`, `Identity.Permissions.Manage`); Mitgliedschaften nutzen die vorhandenen `groups/{id}/members/add` und `remove`. `GET /api/v1/identity/users/{id}/permissions/sources` (`GetUserPermissions`, `Identity.Users.View`) liefert `UserPermissionsDto`. `ICoworkeeApi` hat die neuen Mitglieder `AddUserRoleAsync`, `RemoveUserRoleAsync`, `AddGrantAsync`, `RemoveGrantAsync` und `GetUserPermissionsAsync`: Handgeschriebene Implementierungen und Test-Fakes ergänzen sie.
- Coworkee Studio, Deploy-Assistent: die Abonnements aller Konten, die die Azure CLI angemeldet hält (`az account list --all`), gruppiert nach Konto und Mandant; das Konto folgt dem gewählten Abonnement. *Mit einem anderen Konto anmelden* ruft `az login` auf, wahlweise mit einem Mandanten (`--tenant`, für Gastzugriff), und lässt die anderen Konten angemeldet. Ein Update wählt das Abonnement seines Eintrags vor; sieht kein angemeldetes Konto es, sagt der Assistent das und trägt den Mandanten des Eintrags für die Anmeldung ein. Siehe [Studio](../getting-started/studio.md#deployen).
- Eigene Azure-Anmeldung pro App (standardmäßig aus): Der Studio-Schalter *Eigene Azure-Anmeldung für diese App* und `coworkee deploy azure --apply --own-azure-sign-in` geben der App einen eigenen Ordner der Azure CLI (`AZURE_CONFIG_DIR` = `~/.coworkee/azure/<app>-<hash>`, nie im Repository) für jeden `az`-Aufruf, das Deployment und den AppHost; die globale Anmeldung bleibt unberührt. Der Eintrag merkt sich `ownAzureSignIn`, Updates nutzen dieselbe Anmeldung; `--own-azure-sign-in false` schaltet sie ab. Siehe [Deployment](../hosting/deployment.md#von-deinem-rechner-deployen).
- Theming: `ShowAppNameInAppBar` und `ShowAppNameInNav` entscheiden, ob der Name der App neben dem Logo in der App-Leiste und im Kopf der Navigation steht (beide standardmäßig an, wie bisher).
- Eine Angabe der Suchfelder je Set: `AddODataEntity<T>(set, permission, o => o.SearchFields(p => p.Name, p => p.Brand!.Name))` gilt für `$search`, das Suchfeld jeder `CoworkeeDataTable` des Sets ohne eigene `SearchFields` (die Tabelle fragt einmal je Sitzung `GET /api/v1/search/fields`) und `AddGlobalSearch<T>`, das keine `Fields` mehr braucht, wenn das Set sie angibt. `Searchable="false"` blendet das Feld aus ([Suchfelder](../ui/data-table.md#suchfelder)).
- Befehlspalette: Datensätze einer [Client-Entity](../ui/client-entities.md), deren Kopie im Browser liegt, erscheinen sofort aus der Kopie, bevor der Server antwortet; die Treffer des Servers für dieselben Datensätze kommen ohne Doppelte dazu. `GET /api/v1/search/providers` sagt dem Client, wie (`GlobalSearchProviderDto.Local`); `IGlobalSearchProvider.Local` und `IGlobalSearchApi.GetSearchFieldsAsync` sind neue Member mit Standard ([zuerst die lokalen Kopien](../web/global-search.md#zuerst-die-lokalen-kopien)).
- Befehlspalette: **Strg+Enter** (**Cmd+Enter**) öffnet alle Ergebnisse (`/search?q=`); die Fußzeile zeigt es ([Befehlspalette](../ui/command-palette.md)).

### Geändert

- Benutzerliste: Die Rollenspalte zeigt die Rollen nur noch an; sie ändern sich über *Rollen…* im Menü der Zeile, eine Rolle nach der anderen. Das eingeblendete Feld der effektiven Berechtigungen und die Symbole der Zeile entfallen (*Berechtigungen…* und das Menü ersetzen sie). `GroupTree` nimmt `NodeChecked`, das einen Klick auf ein Kästchen nach dem anderen meldet.
- Befehlspalette: **Enter** direkt nach dem Tippen öffnet den gewählten Eintrag nur, wenn sein Titel genau dem Getippten entspricht (eine vollständige Nummer, der Name eines Befehls); sonst, auch während die Suche läuft oder ohne Treffer, öffnet es alle Ergebnisse. Nach einer Wahl mit Pfeiltasten oder Maus öffnet es den Eintrag wie bisher.
- Datentabellen über einer lokalen Kopie warten nach der letzten Taste 90 ms statt 300 ms, bevor sie suchen (der Server behält 300 ms).

### Behoben

- Azure-Deployment mit mehreren angemeldeten Konten: Das Azure-CLI-Credential von Aspire fragte `az` nur nach einem Token des Mandanten und bekam das Konto des Standardabonnements der CLI, das das Ziel-Abonnement womöglich nicht sieht. Mit `Azure:CredentialSource=AzureCli` und `Azure:SubscriptionId` (wie `coworkee deploy azure --apply` sie setzt) fragt `AddCoworkeeApp` nach dem Token des Abonnements. Die Coworkee-Pakete des AppHosts aktualisieren.
- Gruppenauswahl: Fügte ein Administrator eine Mitgliedschaft hinzu oder entfernte sie (oder verschob oder löschte eine Gruppe), erfuhr das Mitglied es erst nach einem Neuladen; die Auswahl behielt die verlorene Gruppe und die Kopien im Browser (Client-Entitäten) ihre Zeilen. `GroupScopeState` folgt jetzt `RealtimeTopics.TenantPermissions`, lädt die Gruppen des Benutzers einmal pro Schub neu und verwirft, wenn sie oder die Auswahl sich geändert haben, die Kopien des alten Bereichs und löst `Changed` aus, Tabellen laden also sofort neu.
- Azure Container Apps: Die Seite *Dienste* eines Deployments listete nichts. Die öffentlichen Adressen der Tools fehlten auf Azure in `Coworkee:Services`; sie werden wieder geschrieben. Erneut deployen.
- Layout: Mit der App-Leiste allein am linken oder rechten Rand und nicht angehefteter Navigation (Overlay) ließ sich die Navigation nicht mehr öffnen: ihr einziger Menüknopf saß in der ausgeblendeten Navigation. Die seitliche Leiste zeigt dann einen Menüknopf.
- Theming: Das Logo des Themes wurde auf die Breite seines Platzes gestaucht; es behält jetzt seine Proportionen.
- Client-Entities in SQLite: jede Suche einer Datentabelle ging an den Server. Das `tolower` des Filters wurde zu `ToLowerInvariant`, das EF Core nicht übersetzt; jetzt ist es `lower()` von SQL. Filter auf verschachtelte Objekte (JSON-Spalten) oder berechnete Eigenschaften und Sortierungen danach laufen auf den Zeilen der Kopie im Speicher statt auf dem Server.

## 0.0.1.73 (2026-11-10)

### Behoben

- Seite Sitzungen (*Administration › Überwachung › Sitzungen*): Die Liste der aktiven Sitzungen lud nie, der Balken lief weiter, und nach *Beendete anzeigen* und zurück blieben die Zeilen der beendeten stehen. `UserSession.EndedAt` und `EndReason` hatten keinen öffentlichen Setter, das OData-Modell ließ sie weg, und der Server lehnte den Filter der Seite `EndedAt eq null` ab (400); die beendeten zeigten weder Ende noch Grund. Beide sind jetzt im Modell.
- Mail-Protokoll (*Administration › Kommunikation › Mail-Protokoll*): Suche, Kampagnenfilter und Sortieren nach Datum wurden abgelehnt (400), und die Zeilen kamen ohne Empfänger, Betreff, Vorlage und Datum: `OutgoingMail.To`, `Subject`, `TemplateName`, `CampaignId` und `QueuedAt` hatten keinen öffentlichen Setter und fehlten in der OData-Menge `Mails`. Sie sind jetzt drin.
- Datentabellen: Eine Abfrage, die der Server ablehnt, zeigt *Die Daten konnten nicht geladen werden.* und eine leere Tabelle statt eines laufenden Balkens über den Zeilen des letzten Ladens.

## 0.0.1.72 (2026-11-10)

### Geändert

- Coworkee Studio: Das Sprachkürzel in der Titelleiste öffnet ein Menü mit der Sprache des Systems und den acht Sprachen, die aktuelle abgehakt, statt bei jedem Klick zur nächsten Sprache zu wechseln.

### Behoben

- Azure Container Apps: Die Grafana-Dashboards eines Deployments blieben leer, weil die Dienste den Collector nicht auflösen konnten (`Name or service not known (otel-collector:4318)`): Container Apps gibt einer App namens `otel-collector` keinen Namen in der Umgebung. Der Collector heißt in einem Azure-Deployment `telemetry`; deploye erneut und lösche danach die alte Container-App `otel-collector`.
- Coworkee Studio: Das Logo der Titelleiste bleibt verborgen, während das Logo des Startbildschirms darauf zufliegt, sodass nur ein Logo zu sehen ist; es erscheint, wenn das Logo landet, auch wenn die Animation übersprungen wird.
- Seite Sitzungen (*Administration › Überwachung › Sitzungen*): Sie lud wieder und wieder. Ihr Filter der aktiven Sitzungen enthielt die aktuelle Zeit, jedes Rendern war also ein neuer Filter, und die Tabelle lud neu, samt Benutzernamen und Zählern, solange ein Laden länger als eine Sekunde dauerte. Der Filter wird jetzt beim Wechsel des Modus gesetzt. *Beendete anzeigen* lädt einmal mit dem Filter des neuen Modus (es lud auch mit dem des eben verlassenen, und beide Ladevorgänge liefen um die Wette: Zeilen beider Modi, Spalten des einen). Die Seite kennzeichnet die eigene Sitzung (*Diese Sitzung*) und eine ohne Ende abgelaufene (*Abgelaufen*, ohne Aktionen), so lesen sich zwei Zeilen eines Benutzers als zwei Sitzungen.
- Client-Entitäten: Der Sync-Ring in der Werkzeugleiste der Tabelle zeigte nichts, während eine Kopie in SQLite lud. SQLite holt die ganze Kopie als eine Snapshot-Datei, es kamen also keine Zeilen einzeln an, und der Ring nach Zeilen blieb bei null. Ein Download ohne angekommene Zeile zeigt einen laufenden Ring, ohne den Sync zu bremsen; Downloads Seite für Seite behalten ihren Ring nach Zeilen.
- Erweiterter Filter und Enums: In einer SQLite-Kopie traf `has` (die Regeln eines `[Flags]`-Enums) nichts, weil die Kopie Enums als Namen ablegt und die Bits aus dem Text 0 lasen; es vergleicht jetzt die Namen aller Werte mit dem Flag. Der Query-Builder einer Server-Tabelle nimmt ein `[Flags]`-Enum des Clients als einfaches Enum, wenn die Facette des Servers zur Eigenschaft das sagt: Seine Regeln vergleichen mit `eq` statt `has`, das ein Server mit einfachem Enum (als Text gespeichert) nicht beantworten konnte, und der Wert null ist wieder wählbar.

## 0.0.1.71 (2026-11-10)

### Behoben

- Coworkee Studio: Die Kacheln der Startseite wachsen mit ihrem Text, statt ihn abzuschneiden (*Eine deiner Apps starten, deployen oder erweitern.*); die Deploy-Karte der Anlegen-Seite setzt ihre Schaltflächen unter den Statustext, den sie auf wenige Buchstaben pro Zeile gedrückt hatten.

## 0.0.1.70 (2026-11-09)

### Neu

- Coworkee Studio spricht neben Englisch und Deutsch auch Französisch, Spanisch, Italienisch, Niederländisch, Polnisch und Portugiesisch: Das Sprachfeld in den Einstellungen listet alle, das Sprachkürzel in der Titelleiste wechselt zur nächsten, `--lang` nimmt ihre Kürzel ([Sprache und Updates](../getting-started/studio.md#sprache-und-updates)).

### Behoben

- `coworkee deploy azure --apply` blieb im Publish-Schritt hängen, wenn ein Parameter leer war (SMTP-Host, -Port, -Benutzer und Absender ohne Mailserver): Aspire wertet einen leeren Wert als fehlend und wartet still auf einen. Die CLI schreibt leere Werte nicht mehr in Aspires Deployment-Zustand und entfernt solche, die ein früheres Deployment dort hinterlassen hat; der App-Host startet einen Parameter mit leerem konfiguriertem Wert ebenfalls leer.

## 0.0.1.69 (2026-11-09)

### Neu

- `coworkee deploy azure --resource-group <name> --location <region> --apply` deployt nach Azure Container Apps in genau diese Ressourcengruppe (angelegt, falls sie fehlt; Deployments auf sie begrenzt, nichts auf Ebene der Subscription): Es prüft die Anmeldung der Azure CLI mit einem echten Token, behält die erzeugten Parameter je Deployment in `.coworkee/deployments/<name>.secrets.json` (von git ignoriert), lässt Aspire bauen, pushen und deployen, startet den Migrations-Job und schreibt `.coworkee/deployments/<name>.json` mit den Adressen ([Deployment](../hosting/deployment.md)).
- Azure Container Apps, gefunden im ersten echten Deployment und in der Bibliothek behoben: Öffentliche Adressen, Adressen der Werkzeuge und der Single-Page-Apps kommen aus den Apps selbst (keine Adress-Parameter); Parameter ohne Wert lassen das Publish nicht mehr stumm warten; verwaltete Speicher bekommen eindeutige Namen; das Datei-Volume der Dienste ist ein gemeinsamer Share; Secret-Namen verlieren ihre Punkte; Container mit Zustand laufen als eine Replik; Azure-Files-Mounts verzichten auf Byte-Range-Sperren (SQLite von Grafana und WebDataStudio); Grafana legt seine Daten unter `/var/lib/grafana-data` ab, damit die eingebauten Dashboards sichtbar bleiben; der Auth-Server wiederholt das Anlegen seiner Clients, bis das Schema existiert.
- Coworkee Studio: Eine bestehende App (*Bestehende App öffnen*, *Zuletzt geöffnet*, *Meine Apps*) öffnet ihre Übersicht statt des Assistenten: Laufstatus mit **Starten**/**Stoppen** und Links, ihre Deployments aus `.coworkee/deployments` mit ihren Adressen, Ordner, Solution und VS Code; **Im Assistenten bearbeiten** führt zu den Änderungen ([Bestehende App öffnen](../getting-started/studio.md#bestehende-app-offnen)). **Deployen …** ist ein Assistent für Azure: Azure CLI installiert und angemeldet (mit der Lösung für das Problem mit dem Windows-Broker), Abonnement, Ressourcengruppe und Region, eine Zusammenfassung, dann `coworkee deploy azure --apply` mit der Ausgabe live; **Aktualisieren** deployt ein aufgezeichnetes Deployment erneut ([Deployen](../getting-started/studio.md#deployen)).
- `coworkee deploy azure --apply`: Der Deployment-Eintrag behält die Tool-Schalter (`tools`), damit ein Update dieselben Tools deployt.
- GitHub-Deploy-Workflow: `coworkee deploy azure --github` schreibt `.github/workflows/deploy-azure.yml`, der jeden Push auf die genannten Branches nach Azure Container Apps deployt, je Branch eine GitHub-Umgebung und eine Ressourcengruppe (`<präfix>-<branch>`), angemeldet per OIDC; die erzeugten Parameter einer Umgebung bleiben in ihrem Secret `COWORKEE_DEPLOY_SECRETS`, ein gelöschter Branch kann seine Ressourcengruppe mitnehmen. Die Optionen `deployWorkflow`, `deployResourceGroupPrefix`, `deployLocation`, `deployBranches` und `deployTeardown` schreiben ihn aus `coworkee new`, einer Spezifikation oder `coworkee add`; Coworkee Studio bearbeitet die Einstellungen in der Deploy-Karte (*GitHub-Deploy-Workflow …*). Ein von Hand geänderter Workflow wird nur auf Nachfrage überschrieben ([Deployment](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen)). Die einmalige Einrichtung in Azure und GitHub machst du selbst.
- Seed-Contributors: `ISeedContributor` (`Coworkee.Application.Setup`) für Daten, die jede Datenbank braucht, in einem Modul oder im Migrationsprojekt mit `[RegisterAs(typeof(ISeedContributor))]`. Die Migrationen führen sie bei jedem Lauf nach dem Identity-Seed und den Development-Benutzern aus, nach `Order`, für jeden Mandanten oder einmal (`Target`), in Development-Läufen und/oder Deployments (`Environments`), jeden Aufruf in eigenem Scope und eigener Transaktion als das System mit allen Berechtigungen; ein fehlschlagender beendet den Lauf mit Exit-Code 1, außer er ist nicht `Required`. Ein im Browser eingerichteter oder später angelegter Mandant bekommt die Contributors der Module je Mandant sofort von der API, nach dem Commit. `RunSeedContributorAsync<T>` führt einen in Tests aus ([Seed-Contributors](../fundamentals/persistence.md#seed-contributors)).
- `CoworkeeMigrationsOptions.SyncRolesInDeployments`: Die Rollen von `DeploymentSeed` und ihre Berechtigungen erreichen deployte Datenbanken bei jedem Lauf (ergänzt, nie entfernt; Benutzer unberührt). Standardmäßig aus.
- CLI: `coworkee seed add <Name> [--module <Modul>] [--host] [--development | --deployment]` und das MCP-Tool `add_seed` schreiben einen Seed-Contributor ([CLI](../getting-started/cli.md#seed-contributors)).
- Sicherheitsprotokoll: Anmeldungen (erfolgreich oder fehlgeschlagen mit Grund), Abmeldungen, Sperren, Änderungen an Passwörtern, E-Mail-Adressen, Zwei-Faktor-Anmeldung und Passkeys, *Anmelden als*, API-Schlüssel (erstellt, widerrufen, erste Nutzung eines Tages) sowie Rollen und eigene Berechtigungen eines Benutzers, mit Organisation, Benutzer, Handelndem, Angemeldetem, Client, IP-Adresse, Browser, Trace-ID und Details. Immer an, geschrieben von jedem Host mit der App-Datenbank (Tabelle `cw.SecurityEvents`); Änderungen an Zugangsdaten und Zugriffen kommen aus den Speichervorgängen, jeder Code-Pfad zählt also. `ISecurityLog.WriteAsync(new SecurityLogEntry(...))` schreibt eigene Einträge (`SecurityActions.SessionEnded`, ...). Seite *Administration > Überwachung > Sicherheitsprotokoll* (`Audit.SecurityLog`), OData-Set `SecurityEvents`, ein Link auf der Benutzerseite ([Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll)).
- Request-Log: jeder API-Aufruf mit Benutzer, Angemeldetem, Client oder API-Schlüssel, Methode, Pfad, Route, geschicktem Request, Status, Dauer, IP-Adresse, Browser, Trace-ID, Exception, Headern und JSON-/Formular-Inhalten (bereinigt: `Authorization`, Cookies, API-Schlüssel und jeder Name mit password, secret, token, apikey oder credential, auch in Query-Strings und verschachtelten Inhalten; gekürzt bei `RequestLog.MaxBodyKb`, 32 KB). Erfasst ohne Puffern, in Paketen gespeichert von einem Hintergrunddienst aus einer begrenzten Warteschlange, die verwirft (Metrik `coworkee.request_log.dropped`, Meter `Coworkee.Auditing`), statt Aufrufe zu bremsen; etwa 0,1 ms pro Aufruf in den Tests. Die Einstellung `RequestLog.Requests` (Lesend, Schreibend, standardmäßig beides; nichts gewählt schaltet es aus) gilt sofort auf jeder Instanz. Seite *Administration > Überwachung > Request-Log* (`Audit.Requests`; Inhalte brauchen `Audit.Requests.Bodies`), OData-Set `RequestLog` (ohne Header und Inhalte), `GET /api/v1/audit/requests/{id}`, *Trace öffnen* in Grafana oder im Aspire-Dashboard (`GET /api/v1/audit/trace-viewer`), `.SkipRequestLog()` für Endpunkte ([Request-Log](../modules/auditing.md#request-log)).
- Retention-Ziele `security-events` (365 Tage) und `request-log` (30 Tage); Abschnitte `securityLog` und `requests` im Export personenbezogener Daten, das Löschen behält die Einträge ohne den Benutzer.
- Einstellungen: der Typ `MultiChoice` (mehrere der `choices`, kommagetrennt gespeichert, ein leerer Wert heißt keiner) in den Blazor-Einstellungen und der Einstellungs-App von AirWorks.
- Aktive Sitzungen: Jede Anmeldung am Auth-Server ist eine Sitzung mit Gerät, Browser, IP-Adresse, App und letzter Aktivität. **Administration › Überwachung › Sitzungen** listet sie live mit der Zahl je Benutzer und beendet eine oder alle eines Benutzers, die Benutzerseite zeigt die des Benutzers, und Benutzer beenden ihre anderen Sitzungen auf der Kontoseite (*Sicherheit › Sitzungen*). Eine beendete Sitzung verliert genau ihre Tokens und ihre Anmeldung, ihr Browser wird sofort abgemeldet (`SessionRevoked` mit `EndedSessionId`); Berechtigungen `Identity.Sessions.View` und `Identity.Sessions.Manage`, Requests und Endpunkte unter `/api/v1/identity/sessions` und `/users/{id}/sessions`, das OData-Set `UserSessions`, `ISessionsApi` in Blazor, Seitenschlüssel `sessions`. Jedes Ende schreibt `UserSessionEnded` in die Outbox, für ein Sicherheitsprotokoll ([Sitzungen](../security/clients.md#sitzungen)).
- Sitzungslimit: die Einstellungen `Account.Sessions.MaxPerUser` (Standard 0, unbegrenzt) und `Account.Sessions.LimitMode` (`EndOldest`, der Standard, oder `Refuse`) und ein Limit je Benutzer (`User.MaxSessions`, `PUT /api/v1/identity/users/{id}/session-limit`). Eine Anmeldung darüber beendet die ältesten Sitzungen oder wird abgelehnt ([Sitzungslimit](../security/clients.md#sitzungslimit)).
- Sicherheitsprotokoll und Sitzungen: Jede beendete Sitzung ist ein Eintrag `SessionEnded` im Sicherheitsprotokoll (der Grund des Endes, wer sie beendet hat, die Sitzungs-ID), und eine Anmeldung, die das Sitzungslimit ablehnt, ist eine fehlgeschlagene Anmeldung mit dem Grund `SessionLimit` ([Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll)).
- Rollenseite: Der Stift einer Zeile und der auf der Seite der Rolle benennt eine Rolle um und ändert ihre Beschreibung; die API konnte es, die Seite bot keinen Weg. *Benutzer verschieben oder kopieren…* gibt den Benutzern einer Rolle (allen oder den gewählten) andere Rollen und lässt oder nimmt ihnen die Rolle (`POST /api/v1/identity/roles/{id}/users/transfer`, `Identity.Users.Manage`, `ICoworkeeApi.TransferRoleUsersAsync`), mit den Konto-, Rechte- und Letzter-Administrator-Regeln einzelner Änderungen; `GET /api/v1/identity/users?roleId=` listet die Benutzer einer Rolle ([Rollen umbenennen und ihre Benutzer verschieben](../security/permissions.md#rollen-umbenennen-und-ihre-benutzer-verschieben)).
- `Coworkee:Identity:FixedRoleNames` (Rollenname: was sich auf ihn verlässt): Rollen, die Code über den Namen sucht, werden weder umbenannt noch gelöscht (`409 identity.role_name_fixed`, die Meldung nennt den Code). Files trägt *Registration documents* ein, Coworkee.Workflows die Rollen, die seine Workflows nennen. Trage die Rollennamen ein, die dein Code oder deine Daten nutzen; prüfe Seeds, Elsa-Aktivitäten *Notify* und gespeicherte Namen, bevor du eine Rolle umbenennst oder löschst.
- Coworkee Studio: ein Startbildschirm gleich beim Start (das Fenster erscheint nach etwa einer Sekunde statt nach 2,5): das animierte Coworkee-Logo, die Version und was gerade lädt; ist das Studio dahinter aufgebaut, fliegt das Logo in die Titelleiste. Ein Klick oder `Esc` überspringt ihn, **Weniger Bewegung** in den Einstellungen blendet nur ein ([Installieren und starten](../getting-started/studio.md#installieren-und-starten)).

### Geändert

- Der Migrationslauf verwirft an seinem Ende die zwischengespeicherten Berechtigungen, Einstellungen und Features laufender Dienste (mit Redis auf jeder Instanz).
- Template: Der Beispielkatalog (`DemoData`) ist ein Seed-Contributor für lokale Läufe in eine neue Datenbank; Deployments mit Deploy-Parametern bekommen keine Beispieldaten mehr. Bestehende Apps behalten ihre `ISetupStep`-Registrierung und verhalten sich wie bisher. `AfterSeed` bleibt; seine Dokumentation verweist auf Seed-Contributors.
- `CoworkeeAuditingModule` hängt von `CoworkeeSettingsModule` ab. Das Template trägt den Meter `Coworkee.Auditing` in OpenTelemetry ein. Apps brauchen eine Migration für die Tabellen `cw.SecurityEvents` und `cw.RequestLog`.
- Identity: Sitzungen stehen in der neuen Tabelle `cw.UserSessions`, und `cw.Users` bekommt die Spalte `MaxSessions`; Apps brauchen eine Migration. `RealtimeConnections.EndAsync` und `SessionRevokedPayload` nehmen eine beendete Sitzung (`EndedSessionId`), `IUserSessionListener` bekommt `SessionEndedAsync` (mit Standardimplementierung). Der Auth-Server benennt jede Autorisierung, die er anlegt, nach ihrer Sitzung (`coworkee_sid`), auch außerhalb von „Anmelden als“.
- `PUT /api/v1/identity/roles/{id}` antwortet für eine Systemrolle mit `409 identity.role_system` statt 404.
- Die Benutzerliste, die Benutzerseite und der Rollen-Reiter einer Gruppe zeigen umbenannte und neue Rollen sofort.
- Client: Ein fehlgeschlagener API-Aufruf zeigt in Snackbars und Bearbeitungsdialogen die Meldung des Problems (`ApiException.Title`) statt seines Codes, übersetzt wie die Texte der App (ohne Übersetzung auf Englisch). `Error.Conflict(code, template, arguments)` schickt eine Meldung mit variablen Teilen übersetzbar (`template`, `arguments` im Problem) ([Meldungen des Servers](../modules/localization.md#im-client)); die Meldungen der Rollen gibt es in allen Sprachen.
- Client-Entities (SQLite): Mehr als 500 geänderte Zeilen auf einmal (mehr als zehn Blöcke zu 50) kommen als ein Snapshot des Sets statt als Blöcke per Id, von denen jeder den Server ein Lesen der sichtbaren Schlüssel kostete; die Tabelle sucht in der alten Kopie, bis die Datei sie ersetzt ([wie die Kopie arbeitet](../ui/client-entities.md#wie-die-kopie-arbeitet)). Die Kopien im Speicher bleiben unverändert.
- Client-Entities: Eine Aktualisierung speichert die Kopie (IndexedDB) und lädt ihre Tabellen und Facettenzahlen nur neu, wenn eine Zeile hinzukam, wegfiel oder sich ein Wert änderte. Zeilen, die der Änderungsfeed unverändert erneut meldet (innerhalb seines `Overlap`), schreiben nicht mehr die ganze SQLite-Datei und bauen die Kopie im Speicher nicht mehr neu; echte Änderungen erscheinen so schnell wie bisher. Ein eigener `IClientEntityStore<T>` gibt aus `ApplyAsync` zurück, ob er eine Zeile geändert hat (`Task<bool>`).

### Behoben

- Client-Entities (SQLite): Eine Änderung an Zeilen, die die Kopie schon hatte, oder eine Löschung, die der Änderungsfeed erneut meldet (seine Überlappung), liest nicht mehr alle sichtbaren IDs auf dem Server und im Browser; die Kopie vergleicht IDs nur, wenn ihre Zeilenzahl nach den Änderungen von der des Servers abweicht.
- Client-Entities: Realtime-Anstöße, die während einer Synchronisierung kamen, warteten jeder auf eine eigene Synchronisierung, sodass eine Kopie, deren Synchronisierung länger dauerte als die Änderungen kamen, ohne Pause synchronisierte; jetzt bringen sie höchstens eine weitere Synchronisierung.
- Client-Entities: Nach einer anderen Gruppenauswahl zeigte der Schalter einer Tabelle das verworfene Set weiter als lokal, und eine Kopie in SQLite hielt ihre Datenbankverbindung offen; ein verworfenes Set meldet jetzt, dass auf dem Server gesucht wird (der Schalter folgt dem Set der neuen Auswahl), und schließt seinen Speicher.
- Client-Entities: Das Menü des Schalters einer Tabelle hakte *Im Browser suchen* ab, sobald der Browser gewählt war, auch während die Abfragen noch an den Server gingen (der erste Download, eine wiederhergestellte Kopie vor ihrer ersten Aktualisierung, ein zu großes Set, ein fehlgeschlagener Download, eine pausierte Synchronisierung); das Häkchen steht jetzt dort, wohin die Abfragen gehen, und eine Kopie auf dem Weg heißt *Im Browser suchen (wird geladen…)* ([der Schalter](../ui/client-entities.md#der-schalter-in-der-tabelle)).

## 0.0.1.68 (2026-11-08)

### Neu

- App-Spezifikationen: Eine Entity nimmt einen `workflow` (Zustände, Übergänge mit ihrer Berechtigung, Genehmigungen mit Frist und Erinnerung, Benachrichtigungen, Zeitstempel, ein gespiegelter Zustand). Die CLI schreibt die Deklaration für Coworkee.Workflows, registriert sie und setzt die Statusspalte in die Liste, in neuen Apps und mit `coworkee add --spec` oder `coworkee entity add` ([Workflows in einer Spezifikation](../getting-started/cli.md#workflows)); Coworkee Studio bearbeitet ihn auf der Seite *Entities*.
- Startvorlagen: ERP (Auftrag bis Zahlung, Einkauf bis Wareneingang, Rechnungen), HR-Selfservice (Urlaub und Spesen), Reparaturwerkstatt und Recruiting. Die sechs anderen haben ihre Abläufe bekommen: Deals mit Rabattfreigabe, Tickets mit Eskalation, Bestellungen bis zum Versand mit Erstattungsfreigabe, Events im Verkauf und Reservierungen mit Warteliste und Check-in, eine Rechteprüfung für Assets, Anträge mit Erinnerung ([Startvorlagen](../getting-started/gallery.md)).
- Coworkee Studio: *Zuletzt geöffnet* auf der Startseite listet Apps neben Spezifikationen; eine App öffnet sich im Assistenten zum Erweitern, und *Meine Apps* hat **Im Studio bearbeiten**.

### Geändert

- App-Spezifikationen: Namen von Entities, die Namespaces der App sind (`Application`, `Contracts`, `Infrastructure`, `Domain`, `Features`, `Persistence`, `Permissions`, `Endpoints`), werden abgelehnt; der Namespace verdeckte den Typ, und die App baute nicht.

### Behoben

- Vorlage: Eine neue App referenzierte die Microsoft-Pakete in 10.0.13, die eine bekannte Sicherheitslücke hat (NU1903) und älter ist, als die Coworkee-Pakete brauchen (NU1605); ihr Restore schlug deshalb fehl. Sie stehen jetzt auf 10.0.14.

## 0.0.1.67 (2026-11-07)

### Geändert

- Client-Entities: `AddCoworkeeClientEntitiesSqlite()` legt nur die Zeilentypen in SQLite, die die Kopie im Speicher als JSON hält (eine Liste unter ihren Properties); Zeilentypen aus einfachen Properties bleiben Spalten im Speicher, deren Facetten etwa zehnmal schneller antworten. `AddCoworkeeClientEntitiesSqlite(o => o.AllRowTypes = true)` legt jede Kopie in SQLite ([welche Kopien](../ui/client-entities.md#welche-kopien)).

### Behoben

- Client-Entities (SQLite): Bereichs-Facetten über viele verschiedene Werte holten jeden Wert in den Browser (100.000 Auftragsdaten: 1,3 s); sie zählen jetzt in einer Abfrage (etwa 60 ms). Die Werte eines Filters sind Parameter, ein anderer Suchtext oder eine andere Auswahl übersetzt also nicht mehr jede Abfrage neu: gefilterte Anzahl und Seite brauchten 38 und 36 ms, jetzt 7 und 5 ms.

## 0.0.1.65 (2026-11-07)

### Hinzugefügt

- Client-Entities: `Coworkee.Client.Blazor.ClientEntities.Sqlite` hält die lokalen Kopien in SQLite im Browser (`AddCoworkeeClientEntitiesSqlite()`, EF Core; das Paket schaltet `WasmBuildNative` ein, zum Bauen des Clients braucht es den `wasm-tools`-Workload). Der Server schickt die erste Kopie als eine SQLite-Datei (`POST /api/v1/client-entities/{set}/snapshot`, über denselben OData-Weg wie die Seiten), ein Reload öffnet die gespeicherte Datei statt Zeilen zu parsen, Abfragen und Facetten sind SQL. 23.177 Sendungen eines Hubs mit Tags: erste Kopie 12-16 s statt 59-80 s, Reload etwa 1 s statt 20-29 s mit blockierter Seite, gefilterte Seiten 6-40 ms. Ein Client ohne natives SQLite hält seine Kopien im Speicher ([SQLite im Browser](../ui/client-entities.md#sqlite-im-browser-optional)).
- OData: Eine Liste liest zuerst die Schlüssel ihrer sichtbaren Zeilen (`Coworkee:OData:KeyedRowLimit`, Standard 50.000; ein Lesen der Schlüssel, die Zählung der sichtbaren Zeilen zwei Minuten je Benutzer und Gruppenauswahl gemerkt), dann Seite, `$count`, Gruppen, Facetten und die Seiten einer lokalen Kopie unter ihnen, mit allen Filtern. Ein teurer Zeilenfilter läuft einmal, für die Schlüssel, und eine Bedingung, die kein Index bedient, liest nicht mehr die ganze Tabelle: 282 von 19.007 Hub-Sendungen, gefiltert nach Abholdatum, brauchten 117 s für eine Seite mit Zählung, jetzt etwa 2,5 s; eine Seite mit 1.000 Zeilen für eine lokale Kopie brauchte 36 bis 46 s, jetzt etwa 2 s (19.000 Sendungen in etwa einer Minute statt über zehn).
- Kopfzeile: Abstandhalter (*Abstandhalter hinzufügen* auf der Kopfzeilen-Seite, Ids `spacer`, `spacer-2`, ... in `Header.Items`) schieben die Elemente danach ans andere Ende ihrer Leiste; ohne einen bleiben die Elemente, wo sie waren. Menüs der App-Leisten öffnen sich weg vom Rand der Leiste und vom Ende, an dem ihr Element steht (`HeaderMenuOrigins`, an jedes Element weitergereicht; die Menüs der Bibliothek und die Gruppenauswahl lesen es).
- Themes: Speichern eines eingebauten Themes ändert es für die Organisation an Ort und Stelle statt eine Kopie anzulegen; Name und Id bleiben, die Kachel zeigt *geändert* und bietet *Auf das mitgelieferte Aussehen zurücksetzen* (`POST /api/v1/themes/{id}/reset`).
- Themes: Jede Kachel hat den Schalter *Für Benutzer wählbar*, auch eingebaute Themes (`PUT /api/v1/themes/{id}/published`).
- Themes: `NavMiniMode` (jeder Link, oder die erste Ebene mit den Links einer Gruppe in einem Menü per Klick oder Hover), `NavMiniDividers` (Linien zwischen den Gruppen der schmalen Navigation) und `NavBesideAppBar` (die Navigation in voller Höhe neben der App-Leiste, im Kopf Name der App und Menüknopf).
- Kopfzeile: Die App-Leiste oben, rechts, unten oder links (`Header.Position`) und eine optionale zweite App-Leiste an einem anderen Rand (`Header.SecondPosition`), jede mit eigenem Überlaufmenü; die Seite zeigt das Layout als kleines Bild und gibt jedem Element ein Menü statt fünf Knöpfen.
- App-Themes (`ThemingOptions.Themes`) bringen `Options`, `Layout`, `Typography` und `CustomCss` über die ihres Basis-Themes.

### Geändert

- Client Entities: Eine Kopie fragt den Server höchstens alle 10 Minuten nach den Facetten aller Zeilen (ein Lesen der ganzen Menge) statt nach jeder Änderung; die Zahlen kommen weiter aus den lokalen Zeilen. Eine Menge, die der Server minütlich ändert (die Sendungen eines Hubs), wird nicht mehr minütlich ganz gelesen.
- Client Entities: Die Facetten des Servers werden mit der Kopie gespeichert; nach einem Neuladen zählen sie sofort auf den wiederhergestellten Zeilen und werden im Hintergrund neu angefragt.

### Behoben

- Client-Entities: ein Filter auf eine `TimeOnly`-Property mit einem Zeit-Literal (`Start lt 12:00:00`) schlug in der lokalen Kopie fehl und ging an den Server; er läuft jetzt lokal.
- OData: Das Lesen der Facetten-Member per Schlüssel ließ alle Query-Filter weg, auch die der Navigationen, über die es las (eine Beschriftung über ein soft gelöschtes oder fremdes Ziel); jetzt bleiben sie.
- OData: Facetten einer begrenzten Menge lesen erst die Schlüssel der passenden Zeilen und dann deren Felder per Schlüssel. In einem Zug unter einem teuren Zeilenfilter (ein Organisations-Scope mit `EXISTS` über Millionen Zeilen) prüfte SQL Server den Filter Zeile für Zeile: Die Facetten von 11.772 Hub-Sendungen brauchten über fünf Minuten und kamen weder in der Tabelle noch in der lokalen Kopie an; jetzt etwa 3 s (Schlüssel 0,7 s, Felder 2,7 s).
- Kopfzeile: Der schwebende Assistent und die Chat-Leiste lagen unter einer Leiste am rechten oder unteren Rand; jetzt halten sie Abstand zu Seiten- und unteren Leisten, der Assistent in voller Größe passt zwischen die Leisten. Seitenleisten und der Platz, den die Seite ihnen lässt, werden von rechts nach links gespiegelt.
- Client Entities: Zeilen mit einer Liste unter ihren Eigenschaften (z. B. `Tags`) luden ganze Serverzeilen; sie wählen jetzt nur ihre eigenen Eigenschaften (bei den Sendungen eines Hubs ein Drittel der Daten), die Liste kommt weiter über `$expand`.
- Client Entities: Ein sofort fertiges Laden der Facetten verhinderte, dass die Kopie sie je wieder anfragte.
- Themes: Ein geändertes Theme oder ein neuer Standard erreichte nur die offenen Seiten von Theme-Verwaltern; jetzt übernimmt jede Seite der Organisation es sofort.
- Themes: Ein selbst gewähltes Theme behielt nach einer Änderung (Logo in der Navigation, Farben) sein altes Aussehen und blieb nach dem Löschen aktiv, auch bei dem, der es geändert hat; jetzt ändert es sich sofort, ein gelöschtes weicht dem Theme der Organisation. Theme-Menü, Theme-Karten der Benutzereinstellungen, Befehlspalette und Assistent zeigen gelöschte Themes nicht mehr und neue sofort (`ThemeService.ThemesAsync`).
- Lokalisierung: Geänderte Übersetzungen, eine neue Standardsprache und eine anderswo gespeicherte Sprache des Benutzers erreichten offene Apps erst nach einem Neuladen; jetzt erscheinen sie sofort, auch wenn das Sprachmenü ausgeblendet ist. Nur eine auf dem Gerät gewählte Sprache wird im Browser gemerkt (`coworkee.culture.chosen`); der Hinweis zur abgeschalteten Sprache nennt ihren Namen statt des Codes.

## 0.0.1.64 (2026-11-05)

### Geändert

- MudExRichTextEditor 9.5.7 (auf MudBlazor.Extensions 9.12.2).

### Behoben

- Theme-Editor: Die Optionen von `CoworkeeTheme` und der Theme-Klasse der App standen ohne Grid-Elemente im Bereich der Palette, ihre erste Zeile war oben abgeschnitten. Sie sind jetzt eine eigene Gruppe (*Darstellung*), drei pro Zeile; Logo und eigenes CSS behalten die volle Breite.

## 0.0.1.63 (2026-11-05)

### Hinzugefügt

- Eigene Theme-Klasse je App: `AddCoworkeeTheme<TTheme, TEditMeta>()` im Client macht jedes Theme zu einem `TTheme : CoworkeeTheme`; seine Eigenschaften sind Felder im Theme-Editor und werden mit dem Theme gespeichert und geladen. `CoworkeeThemeEditMeta<TTheme>` ist die Basis der Editor-Konfiguration der App (`ConfigureAsync` überschreiben, Basis aufrufen). Neue Apps bekommen ein leeres `MyAppTheme` in `Theming/` und `MyAppThemeEditMeta` im neuen Ordner `ObjectEdit/` des Clients, registriert in `Program.cs`. Bestehende Apps: siehe *Ältere Apps aktualisieren* auf der Seite [Themes](../modules/theming.md).
- Der Veröffentlicht-Chip eines eigenen Themes auf der Themes-Seite veröffentlicht es sofort oder nimmt die Veröffentlichung zurück.
- Dialogoptionen an einer Stelle: `DialogOptionsContributor` gibt jedem Dialog der Bibliothek seine `DialogOptionsEx` je `DialogPart` (Side-Sheet, rechtes Sheet, klein, Vollbild, Fortschritt, Listeneintrag); eine App überschreibt Teile mit `AddSingleton<DialogOptionsContributor, MyAppDialogOptions>()`, die Standards bleiben wie bisher. Mit `AdminEditable` bearbeiten Administratoren jeden Teil unter *Administration > Benutzeroberfläche > Dialogoptionen* (Einstellung `Dialogs.Options`, live). Siehe [Dialoge](../ui/client.md#dialoge).

### Geändert

- MudBlazor 9.12.0, MudBlazor.Extensions 9.12.2 und Nextended 10.1.51; `coworkee update` hebt die festgelegten Pakete an.

### Behoben

- `CoworkeeDataTable` mit Seiten: Wurde die erste Ladung des Grids von einer neueren abgebrochen (beim Wiederherstellen von Layout oder URL), zählte der Pager weiter, aber keine Seite lud mehr; MudDataGrid richtet sich erst fertig ein, wenn seine erste Ladung zurückkommt. Eine abgebrochene Ladung liefert jetzt die angezeigten Zeilen, die neuere bringt ihre, auch in den Seiten einer Gruppe.
- „Die App konnte nicht starten“ nach einem Update: Der Browser hielt Dateien des älteren Builds (Cache Storage, Service Worker), die ihre Integritätsprüfung nicht bestehen, sodass Neuladen wieder scheiterte, während ein privates Fenster ging. Ein fehlgeschlagener Start verwirft sie jetzt und lädt einmal pro Sitzung neu, der Knopf „Neu laden“ ebenso.
- Live-Änderungen nach einem Start ohne Realtime-Hub: Antwortete der Hub beim Start der App nicht, folgten Komponenten, die nur einmal abonnieren (die Einstellungen des Layouts, also App-Leiste, Theme und Tabellenmodus), keiner Änderung mehr, bis die Seite neu geladen wurde. Der Client versucht den Start jetzt im Hintergrund erneut und abonniert danach alle verfolgten Themen; `RealtimeClient.SubscribeAsync` behält den Handler immer.

## 0.0.1.62 (2026-11-04)

### Hinzugefügt

- Live-Beobachter lassen sich zur Laufzeit aus- und einschalten: `GET /api/v1/realtime/watches`, `PUT /api/v1/realtime/watches/{entityType}` (Berechtigung `Realtime.Watches.Manage`) und die Komponente `RealtimeWatchSwitch EntityType="…"` für eine Seite über einer beobachteten Liste.
- Client-Entities: Die Synchronisierung lässt sich im Status-Menü der Tabelle pausieren und fortsetzen (`ClientEntitySet.PauseSync`/`ResumeSync`); ein pausierter Download macht dort weiter, wo er stand.
- Facetten-Grenze pro Set: `AddODataEntity<T>(…, o => o.MaxFacetRows(20_000))`. Darüber werden die Facetten über die ersten Zeilen nach Schlüssel gezählt statt weggelassen, markiert mit `FacetGroupDto.SampleRows`/`TotalRows`, und die Tabelle sagt es. Eine lokale Kopie fordert die Facetten aller ihrer Zeilen an (`X-Coworkee-Facets-All-Rows`, gilt innerhalb von `FacetRowLimit`). Das globale `Coworkee:OData:MaxFacetRows` lässt sie weiter weg.
- Der Mailvorlagen-Editor öffnet jede Vorlage visuell: Scriban-Anweisungen, gestaltete Schaltflächen, Tabellen und anderes Markup, das der Editor umschreiben würde, werden zu geschützten Chips, die Byte für Byte gespeichert werden; der Text um sie herum bleibt bearbeitbar. Nur ein ganzes Dokument wie das Layout öffnet sich weiterhin im Quelltext.
- Verwaltete Kopfzeile: Administratoren ordnen jedes Element der App-Leiste (Bibliothek und Apps), legen es in die Leiste oder ins Überlaufmenü oder blenden es aus, unter *Administration > Benutzeroberfläche > Kopfzeile* (Einstellung `Header.Items`, live). `AppBarItem` bekommt `Id` und `Title`.
- Anzeige des Assistenten (`Ai.Display`): schwebender Knopf unten rechts oder links, Knopf in der App-Leiste, Eintrag in der Navigation oder aus; `Strg+I` geht in jedem Modus, `Ai.Enabled` schaltet den Assistenten weiterhin ein. Der Navigationseintrag öffnet das Fenster über der aktuellen Seite.
- Neue Navigationsgruppe *Administration > Benutzeroberfläche* mit Themes und Kopfzeile.
- Der Assistent kennt die Oberfläche: Das Fenster schickt mit jeder Nachricht die sichtbaren Seiten (mit neuem `CoworkeeNavItem.Description`), die aktuelle Seite, Themes, Farbmodus, Sprachen und Rechts-nach-links, sodass „Wie mache ich…“ echte Klickpfade bekommt.
- Client-Aktionen: Der Assistent öffnet Seiten und schaltet Theme, Farbmodus, Rechts-nach-links und Sprache im Browser um (Stream-Ereignis `client_action`); Apps ergänzen eigene mit `IAssistantClientAction`.
- Länderflaggen kommen mit dem Client (flag-icons, MIT, ohne CDN): `<CountryFlag Code="DE" />`, `<LanguageFlag Culture="de-AT" />`, `CountryCodes.Resolve`, `LanguageFlags.Region` und `CoworkeeClientOptions.LanguageRegions`.
- `[CountryCode]` und `[FacetDisplay("…")]` legen fest, wie die Werte einer Eigenschaft erscheinen. Facetten liefern das als `display`; Facetten-Optionen, Chips gewählter Facetten und Tabellenzellen rendern über `CoworkeeClientOptions.ValueRenderers`. „country“ (Flagge und Text) ist eingebaut, Apps ergänzen eigene, etwa „port“.
- Das Sprachmenü zeigt Flaggen mit dem Namen in der Landessprache und auf Englisch; die Seite Sprachen und die Sprach-Chips der Mailvorlagen zeigen Flaggen. Das Theme-Menü zeigt Farbmuster und einen Umschalter Hell/System/Dunkel; die Theme-Karten zeigen App-Bar, Fläche und Text jedes Themes als Vorschau.
- Die Kopfzeilen-Seite ordnet die App-Leiste per Drag & Drop, innerhalb und zwischen den Bereichen Leiste, Überlaufmenü und ausgeblendet; die Knöpfe bleiben für die Tastatur.
- Kopfzeilen-Elemente lassen sich auf Benutzer mit einer oder allen von mehreren Berechtigungen beschränken (`Header.Items`: `permissions`, `match`), gewählt in einem Blatt von rechts; die App-Leiste folgt Berechtigungsänderungen sofort. Das Benutzermenü bleibt für alle sichtbar.
- Der Umschalter der aktiven Rolle ist das Kopfzeilen-Element `role` statt ein Teil des Benutzermenüs: Administratoren verschieben ihn, legen ihn ins Überlaufmenü (`ActiveRoleMenu Nested`), blenden ihn aus oder beschränken ihn auf Berechtigungen.
- Neue Komponente `PermissionPicker`: gruppierte, durchsuchbare Auswahl von Berechtigungen mit entfernbaren Chips und optionaler Wahl „eine/alle“; `PermissionStore.HasAsync(permissions, match)` prüft eine solche Auswahl.
- Eigene Berechtigungen: Administratoren der Systemorganisation legen unter *Administration > Identität > Eigene Berechtigungen* eigene Berechtigungen an (`Custom.*`, Anzeigename, Beschreibung, Gruppe), vergeben sie über Rollen, Gruppen oder Benutzer wie jede andere und löschen sie nach einer Vorschau der Rollen, Gruppen und Benutzer, die sie verlieren; das Löschen entfernt jede Zuweisung. Endpunkte unter `/api/v1/identity/permissions/custom`, neue `ICoworkeeApi`-Member, `IStoredPermissionDefinitions` für zur Laufzeit hinzugefügte Definitionen.
- Apps brauchen eine Migration: neue Tabelle `cw.CustomPermissions`. Ohne sie laufen die Code-Berechtigungen weiter, es wird eine Warnung geloggt.

### Geändert

- Tabellen fragen die Zeilen vor den Facetten ab: Eine sofort antwortende lokale Kopie hält beim Zählen nicht mehr die letzte Seite auf dem Bildschirm.
- `CoworkeeDataTable`: Mit Seiten und gruppiert scrollen die Zeilen innerhalb der Tabelle (`FillHeight`, standardmäßig an, höchstens `Height`, Standard `EndlessHeight`): Spaltenköpfe und Gruppierzone bleiben oben, waagrechte Scrollleiste sowie Pager oder Gesamtzahl bleiben sichtbar, eine andere Seite beginnt bei ihrer ersten Zeile; unter 960 px scrollt die Seite wie bisher.
- `CoworkeeDataTable` rendert seine Zeilen seltener: Facetten, die nach den Zeilen eintreffen, der Wechsel der Ansicht einer Facette und die Gesamtzahl einer neuen Endlos-Abfrage rendern die Zeilen nicht mehr neu.
- `IAssistantApi.SendAsync`/`ConfirmAsync` haben den Parameter `AiUiContext? ui`: Apps, die die Schnittstelle selbst implementieren, ergänzen ihn.
- ASP.NET Core, EF Core und Microsoft.Extensions-Pakete 10.0.14 (Sicherheitsupdate für `Microsoft.AspNetCore.Components.WebAssembly.Server` 10.0.13). Apps: ihre 10.0.13-Referenzen ebenfalls anheben.

### Behoben

- Eine nach einem Filterwechsel wieder geöffnete Gruppe zeigte Zeilen des alten Filters.
- `CoworkeeDataTable`: Der Pager einer geöffneten Gruppe sitzt links; der Pager der Tabelle bleibt rechts.
- Die Wahl eines Themes zeigt nicht mehr kurz das Theme der Organisation: `ThemeService.LoadAsync` liest erst das aktuelle Theme und die Wahl des Benutzers und wendet dann einmal an.

## 0.0.1.61 (2026-11-03)

### Hinzugefügt

- `AddRealtimeWatch<T>(permission, watch => watch.CreatedAt(…).ChangedAt(…))` sendet Änderungen an Zeilen, die ein anderes System schreibt (eine externe Datenbank), wie Änderungen in der App: Solange jemand `type:X` oder `entity:X:{id}` folgt, wird das Set in jedem Intervall (30 s) über seine Datumsspalten gelesen, und jede neuere Zeile geht als `EntityChanged` raus. Tabellen, Detailseiten und Client-Entity-Kopien folgen ihr; zum Folgen braucht man die angegebene Berechtigung. Siehe [Realtime](../modules/realtime.de.md).
- Gecachte Queries: `ICachedQuery.CacheRefreshAfter` liefert einen älteren Eintrag sofort und lädt ihn im Hintergrund neu (Stale-while-revalidate), `CacheByGroups` hält einen Eintrag pro Auswahl aktiver Gruppen. Die neue Einstellungsgruppe *Cache* (`CacheSettings`) enthält die Standards für Queries ohne eigene Zeiten: Dauer, Neu laden nach und einen Schalter für das Neuladen im Hintergrund (`ICacheDefaults`).

## 0.0.1.60 (2026-11-03)

### Hinzugefügt

- Gespeicherte Einstellungen erreichen jede offene Seite sofort: Eine Änderung an `SettingValue` geht auf `SettingTopics.Global` (`global:settings`), `SettingTopics.Tenant` (`tenant:settings`) oder das Topic des Benutzers, und `CoworkeeLayout` (`SettingsLiveUpdates`) lädt die Client-Einstellungen neu; `ThemeService.Changed` folgt. Der Assistant-Knopf und *Den Assistant fragen* der Palette erscheinen und verschwinden, wenn ein Administrator den Assistant ein- oder ausschaltet oder `Ai.Chat` vergeben oder entzogen wird, ohne Neuladen.
- Gruppierte Tabellen: Eine Gruppe zeigt *wird geladen*, bis ihre ersten Zeilen da sind; ihre Zeilen bleiben erhalten, wenn sie zugeht, und wieder geöffnet (oder nach einem Neuladen der Tabelle) zeigt sie sie sofort und lädt sie im Hintergrund neu.

### Behoben

- Der Assistant scheiterte mit *The AI provider could not answer*, wenn ein Request eine Eigenschaft mit dem Namen eines JSON-Schema-Schlüsselworts hatte (`Properties`, `Items`): Ihr Eingabeschema bekam `"type": {}`, das Anthropic ablehnt (*input_schema: JSON schema is invalid*). Geöffnet werden jetzt nur Unterschemas.

## 0.0.1.59 (2026-11-03)

### Hinzugefügt

- `IODataClient.GroupAsync<T>(entitySet, filter, by)`: die Gruppen einer gefilterten Menge mit ihren Zahlen (`$apply=groupby` auf dem Server, bei Client-Entities im Browser gezählt). Die Standard-Implementierung wirft `NotSupportedException`.
- `LocalQueryNotSupportedException`: Die Kopie einer Client-Entity kann eine Abfrage nicht beantworten; `ClientEntitySet<T>.MeasureAsync` wirft sie für die Browser-Seite.

### Breaking Changes

- Gruppierte Tabellen listen jede Gruppe des ganzen Ergebnisses mit ihrer Zahl auf, zugeklappt, und laden die Zeilen einer Gruppe, wenn sie aufgeht (Pager je Gruppe oder im Endlos-Modus scrollend in ihr), statt die geladene Seite zu gruppieren. Eigene Decorators von `IODataClient` reichen `GroupAsync` an den umhüllten Client weiter, sonst gruppieren ihre Tabellen wie bisher die geladene Seite. Siehe [Gruppen des ganzen Ergebnisses](../ui/data-table.md#spalten-gruppierung-und-ansichten).
- `DataTablePages<T>.GetAsync` nimmt das Laden mit einem Abbruch-Token und hat ein eigenes Token: Ein Block lädt weiter, wenn sein Aufrufer nicht mehr wartet, nur eine neue Abfrage beendet ihn.

### Behoben

- Endlos-Tabellen fragten beim Scrollen denselben Block immer wieder an (jeder Scrollschritt brach den Block davor ab, und nichts blieb erhalten): über 1.000 Anfragen für einige Sekunden Scrollen und flackerndes *Wird geladen*. Ein Block lädt jetzt einmal.
- Eine gruppiert wiederhergestellte Endlos-Tabelle (gespeicherte Ansicht, Link) begann zu scrollen, lud Zeilen und wechselte nie in die gruppierte Darstellung.
- *Vergleichen und das Schnellere wählen* einer Client-Entity scheiterte mit *Vergleich fehlgeschlagen: … has no property …* bei einer Abfrage, die die Kopie nicht beantworten kann; jetzt sagt es das und sucht auf dem Server.
- Apps, die Coworkee als Projekte referenzieren (`CoworkeeReferenceMode=Project`), importieren die Build-Targets der Pakete (`Coworkee.Client.Blazor`: alle ICU-Daten, ohne die der Blazor-Client in einem nicht englischen Browser beim Start stehen blieb; `Coworkee.CodeGen`). Template: `Directory.Build.targets`; bestehende Apps ergänzen die beiden `Import`-Zeilen.

## 0.0.1.58 (2026-11-02)

### Hinzugefügt

- Nextendeds `[RegisterAs]` registriert Dienste ohne `services.Add...`: `AddCoworkeeModules` (und `AddCoworkee`) registriert die markierten Klassen jeder Modul-Assembly nach `ConfigureServices`; `services.AddRegisterAsServices(assemblies)` für andere Assemblies. Registrierungen, die schon da sind, kommen nicht doppelt dazu. `Coworkee.Core` referenziert jetzt `Nextended.Core`. Siehe [Registrieren per Attribut](../fundamentals/modules.md#registrieren-per-attribut).
- `[Get]`, `[Post]`, `[Put]`, `[Patch]`, `[Delete]` und `[Endpoint]` (`Coworkee.Application.Messaging`) an einem Request hängen ihn als Endpunkt ein, der ihn dispatcht; `UseCoworkee` hängt die Requests aller Modul-Assemblies ein (`MapCoworkeeRequests`). Siehe [Routen am Request](../web/http-api.md#routen-am-request).
- MVC-Controller der Modul-Assemblies werden gefunden und eingehängt: `AddCoworkee` fügt die Controller mit den Modul-Assemblies als Application Parts hinzu, `UseCoworkee` hängt sie ein.

## 0.0.1.57 (2026-11-01)

### Hinzugefügt

- `Coworkee:Bff:Pwa:Icons` (`BffPwaOptions.Icons`): mehrere Icons des Web-Manifests mit Größe, Typ und Zweck (z. B. PNGs mit 192 und 512 Pixeln), statt des einen `Icon` gelistet, solange das Theme kein Logo hat. Siehe [Smartphones und PWA](../ui/phones-and-pwa.md).
- `IClientEntityChangeLog.Touch<T>(ids)` (L86): meldet Zeilen an die Client-Entity-Kopien, wenn keine `ChangedAt`/`ModifiedAt`-Spalte sich bewegt hat (ein Tag über eine Verknüpfungstabelle); gespeichert mit dem Command in der neuen Tabelle `cw.ClientEntityTouches` und vom Änderungs-Feed für die Zeilen gelesen, die der Leser sieht. Tags, Bewertungen, Kommentare und Reaktionen der Bibliothek melden typisiert registrierte Entities (`Tags<T>(...)`) selbst. Eine Kopie, die zuletzt vor mehr als `Coworkee:ClientEntities:ChangeLogLifetime` (30 Tage) aktualisiert wurde, lädt neu. Migration anlegen. Siehe [Änderungen, die kein Datum sieht](../ui/client-entities.md#anderungen-die-kein-datum-sieht).

### Breaking Changes

- Apps brauchen eine Migration: neue Tabelle `cw.ClientEntityTouches`, neue Spalte `cw.OutgoingMails.SendingSince` (nullable) mit einem Index auf `Status`.
- Registrierte `IAttachmentScanner` prüfen auch Uploads in die Ablage (`EntityType` `StoredFile`); ein Scanner, der `EntityType` als Datensatztyp liest, behandelt das.
- Eine Client-Entity-Kopie, die zuletzt vor mehr als `Coworkee:ClientEntities:ChangeLogLifetime` (30 Tagen) aktualisiert wurde, lädt neu.

### Behoben

- MudBlazor-Tab-Badges schnitten Zahlen mit mehr als einer Stelle ab. `CoworkeeLayout` stellt sie jetzt in jeder App inline hinter den Tab-Text; Apps mit eigener Regel dafür (`.mud-tab .mud-tab-badge` in CoShipee) können sie entfernen.
- Vorlage: Die Berechtigungen `Catalog.Brands.Export`, `Catalog.Products.Export` und `Documents.Export` waren definiert, aber nirgends geprüft (Exporte brauchen die Ansehen-Berechtigung des Sets); neue Apps und die Rollen einer Spec kennen sie nicht mehr. Bestehende Apps können sie löschen. Startseite und `AppDescription` lauten *Modular business app for Blazor, built on Coworkee.*
- Texte: `Reports.Share` heißt *Share reports with roles, groups or the organisation*, die Berechtigungsgruppe von Social *Comments, tags, ratings and reactions*; die Einstellungen *Tägliche E-Mail mit ungelesenen Benachrichtigungen*, die Felder des Head-Skripts und die Gruppe *Konten* sind in jeder mitgelieferten Sprache übersetzt.
- Blazor-Exporte von `CoworkeeDataTable` schickten dem Server weder die Spaltentitel noch `ExportFileName`, und `ExportQueries.Of` fügte die Spalten ohne Maskierung zusammen. Der Export fragt jetzt mit den Titeln als Köpfen und `fileName=`; `ExportQueries.Of(format, query, columns, fileName)` nimmt `(Field, Header)`-Paare und maskiert sie mit `ExportColumns.Format`.
- Das Einstellungsformular zeigte Einstellungen mit eigener Berechtigung (das Head-Skript) jedem mit `Settings.Manage`; Speichern antwortete 403. Die Definitionen lassen eine solche Einstellung für jeden weg, dem ihre Berechtigung fehlt.
- Eine Mail blieb für immer in `Sending`, wenn der Sender zwischen Anbieter und Speichern des Ergebnisses stoppte. Der wiederkehrende Job `coworkee-mail-stuck-sending` lässt solche Mails jetzt nach `Coworkee:Mail:SendingTimeout` (30 Minuten) mit *Delivery unknown* fehlschlagen und sendet sie nie doppelt; `Coworkee:Mail:RetryStuckSending` reiht sie stattdessen neu ein (eine Mail kann dann zweimal ankommen). Neue Spalte `cw.OutgoingMails.SendingSince` und ein Index auf `Status`: Migration anlegen. Siehe [Versand und Mail-Log](../modules/mailing.md#zustellung-und-mail-log).
- Uploads in die Ablage (Seite Dateien, `POST /api/v1/files`) wurden nie auf Viren geprüft. Die registrierten `IAttachmentScanner` prüfen sie jetzt, bevor sie gespeichert werden (`FileUploads.EntityType`, der Ordner als `EntityId`); eine abgelehnte Datei antwortet 400. Eine App, deren Scanner `EntityType` oder `Slot` als Datensatztyp liest, behandelt `FileUploads.EntityType`.
- Ein `CacheScope.Global`-Eintrag trug das Tag der Organisation des Aufrufers, der ihn lud: Ein Command in einer anderen Organisation hat ihn nie invalidiert. Globale Einträge tragen jetzt ein globales Tag, das jedes `IInvalidatesCache`-Command leert; Einträge der anderen Bereiche bleiben je Organisation.

## 0.0.1.56 (2026-10-31)

### Sicherheit

- Das Löschen eines Benutzers (`DELETE /api/v1/identity/users/{id}`, *Konto löschen*) ließ personenbezogene Daten zurück, und dem Export fehlten Tabellen. Jetzt liefert jedes Modul seinen Teil, und die Bibliothek schließt jedes Löschen mit `PersonalDataReferences` ab; siehe [die Regeln des Löschens](../security/privacy.md#die-regeln-des-loschens):
    - Seine ID verschwindet aus `CreatedBy`, `ModifiedBy` und `DeletedBy` jeder Tabelle (auch der App), aus dem Audit-Verlauf (`ActorId`, `ImpersonatorId`, seine ID und Adresse in erfassten Werten), den Snapshots und der Outbox; `PersonalDataSubject.ErasedUserId` (die leere GUID) tritt an ihre Stelle. Die Werte der mit ihm gelöschten Datensätze (sein Benutzer, Zeilen mit seiner ID im Schlüssel, Datensätze, die er angelegt hat und die nicht mehr existieren, z. B. gelöschte Kommentare) werden `***`; der Verlauf selbst bleibt.
    - Berichte: Favoriten, Abos (der Abo-Job mailte gelöschten Benutzern weiter), Dashboard-Wahl und private Berichte werden exportiert und gelöscht; geteilte Berichte bleiben, Eigentümer ist der Platzhalter.
    - Import und Export: Jobs (samt Dateien) und geplante Exporte werden exportiert und gelöscht, ein laufender Export, dessen Job fehlt, stoppt, seine Adresse verschwindet aus den Empfängern der anderen Zeitpläne seiner Organisation.
    - Webhook-Endpunkte, die ihm gehörten, werden abgeschaltet (Zustellungen liefen als er). Workflow-Entscheidungen und -Historie behalten den Platzhalter ohne seine Kommentare; offene Freigaben, die nur noch auf ihn warten, sind sofort überfällig (Timeout-Zustand oder Eskalation), bereits eskalierte werden abgebrochen.
    - Seine Zugriffstokens (Datei- und Download-Links) werden gelöscht und sein zwischengespeicherter Sitzungsstempel auf jeder Instanz verworfen (seine Tokens galten bis zu einer Minute weiter). Schlüssel anderer, die er widerrufen hat, und von ihm gestartete Bereinigungen behalten den Platzhalter, Gruppen-Chats, die er angelegt hat, bleiben mit dem Platzhalter als Ersteller, seine Registrierungsunterlagen werden samt Inhalt gelöscht.
    - Benachrichtigungen, gefolgte Datensätze und Einstellungen zu seiner ID werden in jeder Organisation gelöscht, Mails nur in seiner Organisation (ein anderer Benutzer einer anderen Organisation mit derselben Adresse verlor sein Mail-Protokoll).
    - Der Export enthält zusätzlich `profile.claims`, `permissionGrants`, `resourcePermissions` und `selectedGroups`, im Chat `memberships`, `reactions` und `attachments`, `activity`-Einträge, die als anderer Benutzer angemeldet entstanden, und die Abschnitte `reports`, `dataTransfers`, `webhooks` und `workflows`.

### Hinzugefügt

- `PersonalDataSubject.ErasedUserId`: der Platzhalter, den eigene Contributors anstelle der ID eines gelöschten Benutzers schreiben. `tests/Coworkee.ArchitectureTests/PersonalDataCoverageTests` scheitert an einer Spalte der Bibliothek, die einen Benutzer nennt und keinen Contributor hat.

### Breaking Changes

- Der Abschnitt `chat` des Exports ist ein Objekt (`messages`, `memberships`, `reactions`, `attachments`) statt der Liste der Nachrichten.
- Das Löschen schreibt `PersonalDataSubject.ErasedUserId` auch in `CreatedBy`, `ModifiedBy` und `DeletedBy` der Tabellen der App; Code, der den Ersteller nachschlägt, findet dafür keinen Benutzer.

### Behoben

- Der Blob-Speicher im Dateisystem scheiterte beim Löschen eines Schlüssels ohne vorhandenes Verzeichnis, der S3-Speicher bei einem noch nicht angelegten Bucket; beide übergehen das jetzt wie jeden anderen fehlenden Blob (das Löschen eines Benutzers, dessen Chat-Datei schon fehlte, antwortete mit 500).

## 0.0.1.55 (2026-10-31)

### Hinzugefügt

- Gruppenbezogene Verwaltung: Mit `Coworkee:Identity:GroupScopedAdministration` (standardmäßig aus) erreichen Verwalter ohne `Identity.Groups.ScopeAll`, die keine Administratoren der Organisation sind, nur ihre Gruppen, deren Untergruppen und Mitglieder. Alles andere antwortet mit 404 und fehlt in Listen, Zählungen, Nachschlagen, den OData-Sets `Users`, `Groups`, `ApiKeys`, Exporten, Suche und KI-Werkzeugen; Benutzer, die auch zu einer Gruppe außerhalb der Reichweite gehören, ändert nur, wer alle ihre Gruppen erreicht (`403 identity.user_other_groups`), hinzugefügte Mitglieder dürfen zu keiner Gruppe außerhalb gehören, und Gruppen auf oberster Ebene, die Standardgruppe und Rollen brauchen die ganze Organisation (`403 identity.all_groups_required`). Die Standardgruppe zählt für niemanden. `AdminReach` (`Coworkee.Identity.Users`) wendet die Regeln in eigenen Requests an; `AccountGuard.CheckUserAsync` enthält sie. Siehe [gruppenbezogene Verwaltung](../security/permissions.md#gruppenbezogene-verwaltung).
- `CreateUserRequest.GroupIds`: die Gruppen, denen ein neuer Benutzer beitritt (braucht `Identity.Groups.ManageMembers`); der Dialog *Neuer Benutzer* bietet sie an, wer Mitglieder verwaltet. Ein gruppenbezogener Verwalter nennt mindestens eine seiner Gruppen.

### Breaking Changes

- `CreateUserRequest` hat einen neuen letzten Parameter `GroupIds`: Quellcode, der den Konstruktor aufruft, kompiliert unverändert, gegen den alten kompilierte Assemblies werden neu gebaut.

## 0.0.1.54 (2026-10-31)

### Sicherheit

- Benutzerverwalter konnten stärkere Konten übernehmen: Passwort und E-Mail-Adresse (auch als bestätigt) setzen, Zwei-Schritt-Verifizierung oder Passkeys zurücksetzen, externe Anmeldungen entfernen, Avatar oder Gruppen eines anderen Benutzers ändern prüfte nur die Organisation. Jetzt scheitert jeder Request, der das Konto eines anderen ändert oder steuert (auch Bearbeiten, Entsperren, Rollen, eigene Berechtigungen, Sprache, Einladungs- und Passwort-Mails, seine API-Schlüssel widerrufen, Gruppenmitgliedschaften), solange der Benutzer eine Berechtigung hat, die dem Aufrufer fehlt (`403 identity.user_more_permissions`), und nur Administratoren handeln an Administratoren (`403 identity.admin_role_restricted`). Siehe [andere Konten](../security/permissions.md#andere-konten-und-berechtigungen-weitergeben).
- Berechtigungen ließen sich weiter geben, als der Aufrufer sie hatte: Freigaben an Rollen, Benutzer und Gruppen, Benutzer- und Gruppenrollen, neue Benutzer mit Rollen, Gruppenmitgliedschaften, Rollen und Gruppen löschen und Ressourcenfreigaben brauchen jetzt jede beteiligte Berechtigung (`403 identity.grant_restricted`); die Administratorrolle braucht einen Administrator. Standardrollen und die Standardgruppe bleiben zuweisbar.
- Service-Clients: einen Client ändern, sein Secret erneuern oder ihn löschen braucht jetzt jede Berechtigung, die er hat (`403 auth.client_rights_restricted`), damit ein Client-Verwalter keinen stärkeren Client übernimmt.
- Erweiterte Attribute prüfen jetzt, dass der Aufrufer den Datensatz über das OData-Set der Entität sieht (seine Berechtigung und Zeilenfilter): `GET`/`PUT /api/v1/attributes/{type}/{id}` auf einen verborgenen Datensatz antwortet 404.
- Das Löschen eines Benutzers entfernt seine Benachrichtigungseinstellungen, gefolgten Datensätze und wartenden Benachrichtigungs-Mails; der Export personenbezogener Daten listet sie und den Digest-Status.

### Hinzugefügt

- Client-Entities: `ClientEntitySettings.Expand` und `[ClientEntity(Expand = "...")]` benennen die Navigationseigenschaften, die eine Kopie mitführt, egal welche Abfrage das Set zuerst erreicht; `ClientEntitySettings.ParallelPages` (Standard 1) legt fest, wie viele Seiten des Downloads gleichzeitig laden. Benenne das Expand eines Sets, dessen Liste `$expand` nutzt, während andere Seiten (ein Dashboard, eine Karte) es ebenfalls abfragen; ohne entschied die erste Abfrage eines Besuchs, und die Kopie wurde neu geladen, wann immer eine andere Seite zuerst kam.
- `IClientEntityStorage.DeleteAsync(prefix)` (Standard: entfernt nichts) und `IClientDataCache.ScopeChangedAsync()` (Standard: `ClearAsync()`). Ein eigener `IClientEntityStorage` sollte `DeleteAsync` umsetzen, damit die Seiten fertiger Downloads und die Kopien alter Gruppenauswahlen den Browser-Speicher verlassen.
- Der Änderungs-Feed der Client-Entities nimmt ein `skip` und liefert viele geänderte Ids dann in Seiten (`more`); seine Antworten tragen die Partition des Aufrufers, das Manifest einen `owner` (Benutzer, Mandant, Client).

### Breaking Changes

- Client-Entities laden über die letzte Id (`$filter=Id gt …&$orderby=Id&$top=…`) eine Seite nach der anderen statt zwei Seiten gleichzeitig mit wachsendem `$skip`, das die Datenbank für jede Seite alle früheren Zeilen erneut lesen ließ (Minuten pro Seite bei großen Tabellen mit Zeilenfilter), sodass Downloads abbrachen und von vorn begannen. Sie behalten ihren Stand zwischen Besuchen: Jede Runde des Downloads liegt in IndexedDB, ein Neuladen oder eine fehlgeschlagene Anfrage macht also dort weiter, wo er stand; eine vollständige Kopie holt danach nur Änderungen, auch nach mehr als `BatchSize × 10` Änderungen, die den Download nicht mehr bei null beginnen lassen. Eine wiederhergestellte Kopie antwortet, sobald ihre erste Aktualisierung da ist (inzwischen gelöschte oder nicht mehr sichtbare Zeilen sind dann fort); bis dahin fragt die Tabelle den Server.
- Eine neue Gruppenauswahl behält die Kopien der letzten drei Auswahlen im Browser-Speicher, statt jede Kopie zu verwerfen; der Wechsel zurück holt nur die Änderungen. Die Kopie eines anderen Benutzers oder Mandanten verlässt das Gerät, bevor etwas gelesen wird, auch ohne Abmelden; eine Kopie, für die der Server eine andere Partition meldet (Auswahl in einem anderen Tab geändert), wird sofort verworfen. Nach dem Update werden die abgelegten Kopien älterer Versionen einmal neu geladen.
- Abfragen mit `$select` oder `$search` starten keine Kopie eines Client-Entity-Sets.

### Geändert

- Einen Administrator als Nicht-Administrator abmelden oder sperren antwortet `identity.admin_role_restricted` statt `identity.admin_session_restricted`.
- Die von `AddExtendedAttributes<T>` gebaute `ExtendedAttributeRegistration` prüft die Sichtbarkeit über `ODataEntityAccess.VisibleIdsAsync<T>`; das Paket referenziert `Coworkee.OData`. Erweiterte Attribute setzen überlässt das Speichern der Pipeline.

### Behoben

- Eine Kopie, die gespeichert wurde, während ihre Spalten noch indiziert wurden, konnte uneinheitlich geschrieben werden und ließ sich nicht wiederherstellen, der nächste Besuch lud sie also neu. Kein Handlungsbedarf.

## 0.0.1.53 (2026-10-31)

### Hinzugefügt

- Das Head-Skript: `AddCoworkeeHeadScript(perOrganisation)` schaltet die Einstellungen `HeadScript.Enabled` und `HeadScript.Value` (HTML mit Script-Tags, z. B. ein Tag-Manager), die Berechtigung `Settings.HeadScript`, das anonyme `GET /api/v1/settings/head-script` und `PUT /api/v1/settings/head-script` ein; das Blazor-Layout fügt das Skript in die Seite ein. Aus, solange die App es nicht aufruft. Siehe [Einstellungen](../modules/settings.md#head-skript).
- `SettingDefinition.Permission` (`Add(..., permission: ...)`): eine Einstellung ändert sich nur mit dieser Berechtigung zusätzlich zur Regel ihres Bereichs, auch über `PUT /api/v1/settings/{scope}`.

### Behoben

- Zwei Module, die Berechtigungen in dieselbe Gruppe legen, zeigten diese Gruppe im Berechtigungsbaum doppelt. Kein Handlungsbedarf.

## 0.0.1.52 (2026-10-31)

### Hinzugefügt

- `ODataEntityOptions<T>.MaxNodeCount(int)`: eine Knotengrenze für eine Menge statt `Coworkee:OData:MaxNodeCount` (`AddODataEntity<T>(set, permission, o => o.MaxNodeCount(1000))`), für Clients, die nur an diese Menge lange Filter senden. Sie gilt für die Routen der Menge, `IODataQueries`, Exporte, Facettenfilter, Zeilenfilter im Code und `query_data`; `ODataLimits.Settings(services, entityType)` liest sie. Kein Handlungsbedarf. Siehe [OData](../web/odata.md).

### Behoben

- Ein gemailter Export (`POST /api/v1/data/{set}/export/mail`, `DataExports.MailAsync`) und ein gestreamter Export, dessen Client gegangen war, schrieben die Datei, verschickten die Mail aber nie: der Exportjob speicherte die Mail nicht, die das Mailing-Modul eingereiht hatte. Kein Handlungsbedarf.

## 0.0.1.50 (2026-10-31)

### Hinzugefügt

- `IODataQueries.QueryAsync<T>(route, entitySet, query, facets, facetContext, ct)` nimmt die Facettenauswahl einer Tabelle (`FacetContextDto`), damit ein Endpunkt, der einer `CoworkeeDataTable` über eine `DataSource` antwortet, jede Facettengruppe wie die OData-Route ohne ihre eigene Auswahl zählt. Die Überladung ohne sie bleibt. Siehe [OData](../web/odata.md).
- Spaltenüberschriften in Exporten: `columns=Feld:Überschrift` gibt einer CSV- oder Excel-Spalte ihre Überschrift (`columns=Number:Sendungsnr.,Total`); ein Backslash maskiert ein Komma oder einen Doppelpunkt in einer Überschrift, und `ExportColumns.Format`/`Parse` (`Coworkee.Contracts.Data`) schreiben und lesen den Wert. `columns=Feld` funktioniert wie bisher, JSON-Schlüssel bleiben die Feldnamen, und gemailte und geplante Exporte behalten die Überschriften mit ihrer Abfrage. Siehe [Import und Export](../web/import-export.md#export).
- `route=<Präfix>` in einer Export-Abfrage (`GET .../export`, der Stream, `MailExportRequest.Query`, `SaveExportScheduleRequest.Query`) liest `$filter`, `$orderby` und `columns` in den Namen dieser OData-Route (`AddCoworkeeODataRoute`), z. B. `route=rt/odata&$filter=creationTime gt 2026-01-01T00:00:00Z`; ohne sie in den Namen von `/odata`. Berechtigung, ausgeblendete und geschützte Eigenschaften, Zeilenfilter und Gruppen des Sets gelten wie auf der Route; eine unbekannte Route antwortet mit `400`.
- `fileName=<Name>` in einer Export-Abfrage benennt die Datei des Exports und des Streams (Job, Ready-Zeile, Download), wie `MailExportRequest.FileName` bei gemailten Exporten; die Endung des Formats wird angehängt.

### Geändert

- Ein gestreamter Export mit mehr Zeilen als `BackgroundExportRows` endet nicht mehr mit `queued`: Der Stream folgt seinem Export-Job mit `reading`- und `writing`-Zeilen (der Job speichert seinen Fortschritt jede Sekunde) und endet mit `ready` und dem einmaligen Link oder mit `failed` oder `cancelled`. Geht der Client inzwischen, wird die Datei dem Besitzer des Exports gemailt, sobald sie geschrieben ist. **Zu tun:** eine Migration für die neue Spalte `cw.DataTransferJobs.MailOwner` (`coworkee migrations add <Name>`). Ein Client, der `queued` als letzte Zeile nahm, liest bis `ready` weiter.

## 0.0.1.49 (2026-10-30)

### Hinzugefügt

- Berichte lassen sich mit Gruppen teilen (`ReportVisibility.Groups`, `SaveReportRequest.GroupIds`, `ReportDto.GroupIds`): die Mitglieder dieser Gruppen und der Gruppen darüber sehen den Bericht, über die aktiven Gruppen des Benutzers, eine Gruppenauswahl grenzt die Berichtsliste also ein. Der Besitzer teilt nur mit seinen Gruppen und denen darunter (`GET /api/v1/reports/groups`, `Reports.Share`); die Berichtseinstellungen bieten die Gruppen an. **Zu tun:** eine Migration für die neue Spalte `cw.Reports.GroupIds` (`coworkee migrations add <Name>`). Ein Client, der einen gelesenen Bericht speichert, gibt `GroupIds` mit, sonst wird ein mit Gruppen geteilter Bericht abgelehnt (keine Gruppen gewählt). Siehe [Berichte](../modules/reporting.md#freigabe-und-berechtigungen).
- `ReportWidget.AppData`: JSON, das eine App oder ein zweiter Client mit einem Widget aufbewahrt; Berichte lesen und ändern es nicht (höchstens 20.000 Zeichen je Widget).

## 0.0.1.48 (2026-10-30)

### Geändert

- Eine Facettenanfrage zählt das gefilterte Set einmal vor ihren Facetten (wenn `FacetRowLimit` oder `MaxFacetRows` an ist), und das Lesen im Speicher hat kein `TOP` mehr: ein `TOP` über mehr Zeilen, als passen, ließ SQL Server auf früh gefundene Zeilen planen und die ganze Tabelle lesen (28 s statt 4 s für 12.000 von 1,2 Millionen Zeilen). `MaxFacetRows` prüft mit dieser Zählung. Nichts zu tun.

## 0.0.1.47 (2026-10-30)

### Hinzugefügt

- `Coworkee:OData:MaxFacetRows` (`CoworkeeODataOptions.MaxFacetRows`, Standard 0 = aus; unter 0 verhindert den Start): ein gefiltertes Set mit mehr Zeilen bekommt keine Facetten, geprüft mit einer Zählung, die nach so vielen Zeilen aufhört. Für Listen, die die ganze Datenbank erreichen können, wo jede Facettengruppe alles lesen würde. Siehe [OData](../web/odata.md#wie-facetten-gezahlt-werden).

## 0.0.1.46 (2026-10-30)

### Hinzugefügt

- `Coworkee:OData:FacetRowLimit` (`CoworkeeODataOptions.FacetRowLimit`, Standard 50.000; 0 schaltet es ab, unter 0 verhindert den Start): Facetten eines gefilterten Sets mit höchstens so vielen Zeilen kommen aus einem Lesen der Member, die sie brauchen, und werden im Speicher gezählt (Listengruppen auf eigenen Eigenschaften der Zeile, Bereiche, berechnete Optionen) statt mit einer Abfrage je Gruppe. Gruppen über eine Navigation, `Guid`-, Datums- und Dezimalwerte in Listen, `double`/`float`-Bereiche, gewählte Gruppen und größere Sets bleiben Datenbankabfragen, alle Listengruppen in einer. Siehe [OData](../web/odata.md#wie-facetten-gezahlt-werden).

### Geändert

- `CoworkeeDataTable` lädt seine Facetten in einem eigenen Request (`$top=0`, ohne `$count`, ohne `$expand`): die Zeilen warten nicht mehr auf sie, und eine andere Seite oder Sortierung berechnet sie nicht neu; eine Änderung von Filter, Suche, Facette oder Gruppe und `ReloadAsync()` fragen sie neu an. Die Zeilen-Requests tragen kein `Facets` und keinen Facetten-Kontext mehr: ein `IODataClient` oder eine `ITableDataSource`, die Facetten mit den Zeilen beantwortet hat, bekommt sie in der eigenen Abfrage mit `Top = 0`. Siehe [Datentabellen](../ui/data-table.md#facetten).
- Der Server zählt die Datums-Voreinstellungen von Nextended (`FacetRangeDefinition.Presets`) nicht mehr, die nie in der Antwort ankamen, und zählt keine Facettengruppe, die der Benutzer nicht bekommt (verweigert oder abgelehnt).

### Behoben

- Eine Datumsbereich-Facette auf einer `DateTime`-Eigenschaft (`FacetType.DateRange`) ließ jeden Facetten-Request ihres Sets mit `500` scheitern.

## 0.0.1.45 (2026-10-30)

### Hinzugefügt

- `Coworkee:OData:MaxNodeCount`, `MaxAnyAllExpressionDepth`, `MaxExpansionDepth` und `MaxOrderByNodeCount` (`CoworkeeODataOptions`, Standard die Werte von OData: 100, 1, 2 und 5): die Abfragegrenzen von OData für die Entity-Sets jeder Route, in `IODataQueries`, Exporten, `query_data`, Facettenfiltern, Zeilenfiltern aus Code (`ODataEntityAccess.FilteredAsync`) und Berichten (samt berechneter Quellen; `ODataLimits.Check(options, services)` für eigenen Code), etwa für eine Suche, die `contains` über viele Felder mit `or` verknüpft; ein Wert unter 1 (unter 0 bei `MaxExpansionDepth`) verhindert den Start. Siehe [OData](../web/odata.md).
- `HybridCache.GetOrCreateInScopeAsync(services, actor, key, (services, ct) => ...)` (`SharedCacheLoad`): ein Laden in den Cache, das Scoped-Services liest, in einem eigenen Service-Scope als `actor`; `CurrentUserScope.Capture(user)` hält einen Benutzer über seine Anfrage hinaus fest. Siehe [Messaging](../fundamentals/messaging.md#caching).

### Geändert

- Der Handler einer `ICachedQuery` läuft in einem eigenen Service-Scope, als der aufrufende Benutzer, mit dem Abbruch-Token des Caches (abgebrochen erst, wenn jede wartende Anfrage abbricht): Scoped-Zustand, den die Anfrage vor der Query gesetzt hat, sieht er nicht. In einer offenen Transaktion des DbContext der App (`IUnitOfWork.InTransaction`, neu, Standard `false`) umgehen gecachte Queries und das geteilte Laden von Berechtigungen, Einstellungen, Features und Texten den Cache: Sie lesen durch den Kontext und die Transaktion des Aufrufers, sodass eine zuvor in der Transaktion geschriebene Berechtigung zählt, und nichts davon wird gecacht. Siehe [Messaging](../fundamentals/messaging.md#caching).
- Gecachte Queries halten einen Eintrag je Kultur (`CurrentCulture` und `CurrentUICulture`), sodass nicht mehr die Sprache des ersten Aufrufers allen antwortet, und bei `CacheScope.Tenant` teilen angemeldete Benutzer ohne Mandant nicht mehr die Einträge anonymer Aufrufer. Das Invalidieren per Tag erreicht beide wie bisher. Siehe [Messaging](../fundamentals/messaging.md#caching).

### Behoben

- Anfragen, die auf dasselbe kalte Laden in den Cache warteten (die Berechtigungen eines Benutzers oder Clients, Einstellungen, Features, Texte, Branding und Clients des Auth-Servers, gecachte Queries), scheiterten mit `500` („Connection is not open", ein verworfener Kontext, ein abgebrochener Task), wenn die Anfrage, die das Laden begann, zuerst endete, etwa weil der Browser sie beim Navigieren abbrach. Jedes geteilte Laden läuft jetzt in einem eigenen Scope.
- Eine gescheiterte gecachte Query erreichte die anderen darauf wartenden Anfragen als Erfolg mit leerem Wert; sie bekommen jetzt den Fehler.
- `SelectGroups` (`PUT /api/v1/identity/groups/mine/selection`) zweimal gleichzeitig für einen Benutzer: Dieselbe Auswahl scheiterte mit `500` am Primärschlüssel, verschiedene konnten gemischt gespeichert werden oder mit `500` scheitern. Sie laufen jetzt nacheinander: Beide gelingen, die spätere bleibt.
- Eine gecachte Query, deren Laden die Anfrage überdauerte, die es begann, rechnete mit allen Rechten des Benutzers statt mit den Scopes des API-Schlüssels, und Einträge mit `CacheScope.User` teilten sich die Sitzung eines Benutzers, seine API-Schlüssel und eine „Anmelden als"-Sitzung. `HttpCurrentUser` nimmt den Schlüssel und seine Scopes vom festgehaltenen Aufrufer, sobald die Anfrage fort ist (die Grenzen eines Schlüssels fallen nie weg), der Eintrag eines Benutzers gilt je Schlüssel oder Sitzung und je Impersonator, und die Gruppenauswahl gilt für eine festgehaltene Sitzung (`ICurrentUser.IsInteractive`, neu, Standard `false`).

## 0.0.1.44 (2026-10-29)

### Hinzugefügt

- Das Beenden von Sitzungen läuft durch `IRealtimePublisher`: Jede Instanz veröffentlicht `SessionRevoked` auf `user:{id}` mit dem `SessionRevokedPayload` (Grund, `KeptSessionId`) einmal je Sitzungsänderung, damit ein Decorator die Verbindungen eines eigenen Hubs der App beenden kann. `RealtimePublisher` schickt diesen Typ an keine Gruppe; `RealtimeHub`-Clients bekommen genau das, was sie vorher bekamen. Decorators, die jede Nachricht weiterleiten, sehen den neuen Typ. Siehe [Clients](../security/clients.md#uberall-abmelden-und-sperren).
- `CoworkeeApp.SpaClientUrl(resource)`: die öffentliche Adresse einer mit `AddSpaClient` hinzugefügten Single-Page-App (ihr Endpunkt im Lauf, der Parameter `{name}-{resource}-url` im Deployment), etwa für das eigene `APP_URL` der App; eine Ressource ohne `AddSpaClient` wirft. Siehe [Aspire](../hosting/aspire.md#single-page-apps).

### Geändert

- OData: Das Service-Dokument (`/odata`) und `$metadata` brauchen auf jeder Route (`/odata` und jede `AddCoworkeeODataRoute`) eine Anmeldung, anonyme Anfragen bekommen `401`; vorher nannten sie jedem jedes Set und jeden Eigenschaftsnamen des Modells. Beide werden jetzt auf jedem Host ausgeliefert (vorher nur, wo die Part-Erkennung von MVC die Assembly von OData fand). `Coworkee:OData:AnonymousMetadata` (`CoworkeeODataOptions.AnonymousMetadata`, Standard `false`) öffnet sie wieder. Clients, die `$metadata` anonym lesen, schicken ein Token oder setzen die Option. Siehe [OData](../web/odata.md).
- Die Maskierung in Logs und Traces von `AddCoworkee` und `AddCoworkeeBff` (`SecretPaths`) deckt auch Geheimnisse in Query-Strings ab: `access_token` (SignalR-WebSockets), `id_token`, `id_token_hint`, `refresh_token`, `token`, `code`, `code_verifier`, `client_secret`, `client_assertion` und `password` zeigen `***` in den Request-Zeilen von `Microsoft.AspNetCore.Hosting.Diagnostics`, in HttpClient- und YARP-Logs und in den URL-Tags der Activities. Siehe [Dateien](../modules/files.md#temporare-links).
- Die maschinelle Übersetzung fehlender Texte geht vom englischen Text eines Schlüssels aus, wenn der Schlüssel keiner ist (importierte Texte mit Schlüsseln `{Resource}::{key}` und einer `en`-Ressource), nicht vom Schlüssel selbst. Siehe [Lokalisierung](../modules/localization.md).

## 0.0.1.43 (2026-10-29)

### Hinzugefügt

- OData-Routen mit anderen Namen: `services.AddCoworkeeODataRoute("rt/odata", route => route.CamelCase().Alias<IAudited>(e => e.DateCreatedUtc, "creationTime"))` bildet eine zweite Route über dieselben Sets mit eigenem Modell ab (Namen in lower camel case, Aliase pro Typ, Basisklasse oder Interface; `FacetsOnWildcardPrefer(false)` baut Facetten nur für `"cn.facets"`). Jede Prüfung von `/odata` läuft dort genauso: Berechtigungen der Sets, Zeilenfilter, `Hide`/`HideUnless`, berechnete Eigenschaften, der Navigationsbereich, die Abfrageprüfungen, `$search` und Facetten, deren Felder, Wertpfade und Optionsfilter in den Namen der Route kommen. `ODataRoutes` listet die Routen; `ODataRouteProfile.AliasOf(type, property)` liefert den Alias für eigenes JSON. Siehe [OData](../web/odata.md#routen-mit-anderen-namen).
- `IODataQueries.QueryAsync<T>(route, entitySet, query, facets)` führt eine OData-Listenabfrage einer Route im Prozess für den aktuellen Benutzer aus, durch die Schritte der HTTP-Route: typisierte Zeilen (Member, die die Route nicht schreiben würde, auf ihrem Standardwert) oder umgeformte Zeilen mit den Namen der Route, die Anzahl und die Facetten; Abweisungen kommen als Fehler `Forbidden`, `Validation` oder `Unauthorized`. Siehe [OData](../web/odata.md#abfragen-im-code).
- `Coworkee:OData:ModelFromEntityFramework` (`CoworkeeODataOptions.ModelFromEntityFramework`, Standard `false`): Schlüssel und Eigenschaften des OData-Modells kommen aus dem EF-Modell des DbContexts jedes Sets, externe eingeschlossen. Typen, die die Sets erreichen, bekommen ihren EF-Primärschlüssel (eine Eigenschaft `{Type}Id` neben einer geerbten `Id` macht den Typ nicht mehr zum komplexen Typ), und Eigenschaften, die EF ohne öffentlichen Setter abbildet, sind im Modell registrierter Sets, jede beim Start protokolliert. Siehe [OData](../web/odata.md#das-modell-aus-ef).
- Single-Page-Apps im App-Host: `app.AddSpaClient(clientId, resource, endpointName, scopes, apiScopeAliases, allowImpersonation, redirectPath)` registriert einen öffentlichen Client mit PKCE an der Adresse der Ressource (in einem Deployment ein Parameter `{name}-{resource}-url`), API-Scope-Aliase mit der Audience der API und den Origin der Ressource in der CORS-Policy. Siehe [Aspire](../hosting/aspire.md#single-page-apps).
- CORS: `UseCoworkee` setzt auf Auth-Server und APIs eine Policy mit genau den Origins aus `Coworkee:Cors:Origins` (`CoworkeeCorsOptions`), ohne Credentials; Endpunkte schalten Credentials mit `.RequireCors(CoworkeeCors.WithCredentials)` ein, der Realtime-Hub tut das. Ohne Origins ist wie bisher nichts von anderen Origins erlaubt; `*` verhindert den Start. Siehe [Clients](../security/clients.md#aufrufe-von-anderen-origins-cors).
- `PUT /api/v1/identity/me/password` (`ChangeMyPassword`, `ChangePasswordRequest`): das eigene neue Passwort mit dem aktuellen, Passwortregeln und Historie, abgelehnt während einer Übernahme und mit API-Schlüsseln, begrenzt wie die Anmeldung; die anderen Sitzungen enden, die aufrufende behält ihre Tokens. Siehe [Clients](../security/clients.md#das-eigene-passwort-andern).
- Der Auth-Server meldet das Ende einer Übernahme (Zurück, Ablauf, Widerruf, Abmelden) über die Outbox (`ImpersonationEnded`); die API schickt `RealtimeEventTypes.ImpersonationEnded` (`ImpersonationEndedPayload`) auf das Topic der übernehmenden Anmeldung `session:{sid}` (`RealtimeTopics.Session`), dem nur Verbindungen mit dieser `sid` im Token folgen dürfen; `SessionGuard` meldet die übernommene Blazor-Sitzung neu an. Das ID-Token trägt jetzt `sid`, `BffUserDto.SessionId` gibt sie an den Client weiter. Siehe [Identität](../features/identity.md#als-anderer-benutzer-anmelden).
- `IPermissionChecker.UsersGrantedAsync` und `GET /api/v1/identity/users/granted` (`GetUsersGrantedQuery`, `Identity.Users.View` und `Identity.Roles.View`): Benutzer der Organisation, die eine Berechtigung über Rollen, eigene und Gruppen-Berechtigungen haben, optional in einem Teilbaum von Gruppen, seitenweise. Siehe [Berechtigungen](../security/permissions.md#wer-eine-berechtigung-hat).
- `Coworkee.Testing`: Die Test-Anmeldung nimmt weitere Claims nach dem dritten Teil ihres Headers (`Test {user};{tenant};;sid=abc`).

### Geändert

- OData-`$search` auf einem Set mit globaler Suche (`AddGlobalSearch<T>(s => s.Fields(...))`) sucht nur in diesen Feldern, nicht mehr in jeder Text-Eigenschaft; eine `ISearchable`-Entity behält ihre eigenen Felder. Ein Feld, das das Suchfeld der Tabelle finden soll, gehört dort hinein. Siehe [Globale Suche](../web/global-search.md).
- Der KI-Tool-Katalog nimmt Requests mit mehreren `[RequiresPermission]`-Attributen (das Tool braucht alle); vorher brach ein solcher Request Assistent und MCP mit einer `AmbiguousMatchException`.
- `SessionRevokedPayload` hat `KeptSessionId`: Nach einer Passwortänderung nennt es die Sitzung, die weiterläuft, `SessionGuard` dieser Sitzung ignoriert die Nachricht; Single-Page-Apps ignorieren ein `SessionRevoked` mit der `sid` ihres eigenen Tokens.
- Der BFF entfernt `Access-Control-*`-Header aus seinen Antworten, CORS-Header, die die API für Single-Page-Apps setzt, gelten also nie für die über den Web-Host weitergeleitete Cookie-Sitzung.
- PKCE nimmt nur noch `S256`-Challenges: Der Auth-Server nahm vorher auch `plain` (und eine Challenge ohne Methode); Clients, die `plain` schicken, bekommen `invalid_request`.
- Ein falsches aktuelles Passwort bei `POST /api/v1/identity/me/email` zählt wieder zur Sperre (der Fehlversuch wurde nicht gespeichert).
- `IPermissionChecker` hat das neue Mitglied `UsersGrantedAsync` mit einer Standardimplementierung (eine leere Seite). Neue Endpunkte: OpenAPI-Snapshots und SDKs neu erzeugen.

## 0.0.1.42 (2026-10-28)

- Benachrichtigungen: Ein Typ kann eine Mail-Vorlage nennen (`mailTemplate`, `NotificationType.MailTemplate`), die das neue `NotificationMessage.MailModel` neben `user` und `notification` rendert; das Modell wird als JSON mit der wartenden Mail gespeichert, verzögerte und zusammengefasste Mails rendern also das neueste. `resolveEmailDelay` (`NotificationType.ResolveEmailDelay`) nimmt die Mail-Verzögerung beim Veröffentlichen von der Organisation des Absenders (ein Feature, eine Einstellung); `emailDelay` bleibt der Standard. `NotificationMailModel.Sample(model)` ist das Beispiel für Vorschau und Testmail einer solchen Vorlage. Mail-Modelle dürfen Dictionaries oder JSON-Objekte sein. Ein Modell mit einem reservierten Namen auf oberster Ebene (`user`, `notification`, Variablen des Layouts, Scriban-Builtins) oder größer als 32 KB wird mit einer `ArgumentException` abgewiesen; eine Vorlage, die sich nicht rendern lässt, fällt auf die allgemeine Mail zurück, ein scheiternder Verzögerungs-Resolver auf `emailDelay`, ohne den Befehl scheitern zu lassen. Typen ohne Vorlage und Mails ohne Modell mailen wie bisher. Apps brauchen eine Migration. Siehe [Echtzeit](../modules/realtime.md#mail-vorlagen-pro-typ-und-verzogerung-pro-mandant).
### Hinzugefügt

- Datentabellen exportieren über den Fortschritts-Stream: Das Export-Menü von `CoworkeeDataTable` öffnet einen Dialog mit Phase, Zeilen und Prozent und *Abbrechen*, speichert die Datei über den einmaligen Link, übergibt einen wartenden Export an den Hintergrund-Hinweis und zeigt `429`, ungültige Abfragen, Zeitüberschreitungen und abgerissene Verbindungen als Fehler. `ExportProgressDialog.ShowAsync` für eigene Buttons, `FileDownloader.DownloadUrlAsync`. Jede Zeile des Export-Streams trägt die `jobId` (die erste sofort), Lese- und Schreibzeilen `rows` und `total` (`DataExportProgress.Rows`, `Total`). `POST /api/v1/data/jobs/{id}/cancel` (`IDataTransferApi.CancelJobAsync`) bricht einen laufenden oder wartenden Export des Benutzers ab: Status `Cancelled` (neuer Member von `DataTransferStatus`), keine Datei, keine Mail, sein Platz wird sofort frei, auch wenn eine andere Instanz ihn ausführt (sie liest die Job-Zeile alle zwei Sekunden); der Stream endet mit `cancelled`. *Abbrechen* im Dialog nutzt das. Siehe [Import und Export](../web/import-export.md#fortschritts-stream-und-einmaliger-download).
- `IPreparingInterceptor` (Coworkee.Infrastructure.Persistence): ein Interceptor, der vor allen anderen läuft, so dass Zeilen, die er beim Speichern ergänzt, auditiert und veröffentlicht werden; siehe [Persistenz](../fundamentals/persistence.md#audit).
- Gruppenbesitzer, eine Standardgruppe und Standardrollen: Besitzer im Reiter Mitglieder und mit `PUT /api/v1/identity/groups/{id}/owners`, die Standardgruppe im Reiter Allgemein und mit `GET`/`PUT /api/v1/identity/groups/default`, *Wird neuen Benutzern zugewiesen* auf der Rollenseite; jeder neue Benutzer (Administration, Registrierung, externe Registrierung und Single Sign-on, Seed, neue Mandanten, App-Importe über `UserManager`) bekommt die Standardrollen und tritt der Standardgruppe bei. Seed: `IdentitySeedOptions.DefaultGroup`, `SeedRole.IsDefault`. Siehe [Identität](../features/identity.md#besitzer-standardgruppe-und-standardrolle).
- OData: `Coworkee:OData:CaseInsensitive` (`CoworkeeODataOptions.CaseInsensitive`, Standard `true`) legt fest, ob Namen in OData-URIs unabhängig von der Schreibweise passen (`$filter=name eq 'x'`); bisher war das immer an. Siehe [OData](../web/odata.md).
- OData: `AddODataEntity<T>(..., o => o.Key(c => c.IsoCode))` registriert ein Set mit einer anderen Schlüsseleigenschaft beliebigen primitiven Typs; Einzelabfragen sind `/odata/Countries('DE')`. Datensatz-Anhänge, Social, Workflows, Entity-Historie und Webhook-Entity-Ereignisse weisen Entities ohne Guid-`Id` bei der Registrierung ab; Client-Entities überspringen solche Sets. Siehe [OData](../web/odata.md#schlussel-auer-id).
- OData: berechnete Eigenschaften (`ODataComputedProperty`) lassen sich auswählen (`$select=ReferenceNumberDisplay`) und kommen dann mit ihrem Wert zurück; ein Ausdruck über die eigenen Spalten der Zeile funktioniert auch auf Sets externer Datenbanken. Siehe [OData](../web/odata.md#berechnete-eigenschaften).
- Die tägliche Benachrichtigungs-Zusammenfassung lässt Benachrichtigungen aus, die schon als eigene Mail hinausgingen.
- Benachrichtigungen: Typen mit Kategorien und Einstellungen pro Benutzer (`AddNotificationTypes`, Umfang Off/All/Followed, in der App und per E-Mail, `cw.NotificationPreferences`), Entitäten verfolgen (`Followable<T>`, `cw.NotificationFollows`, `CoworkeeFollowButton`), `INotifier.PublishAsync(NotificationMessage)` für Empfänger, Verfolger und ein Publikum, E-Mails pro Benachrichtigung (Vorlage `Notifications.Notification`) mit Verzögerung und Entprellung (`cw.PendingNotificationMails`, Job `coworkee-notification-mails`), Erledigt-Status, Zahlen pro Kategorie und Suche im Eingang (Reiter *Eingang*, *Einstellungen*, *Gefolgt* auf `/notifications`), neue `ICoworkeeApi`-Member. Apps brauchen eine Migration. Siehe [Realtime](../modules/realtime.md#einstellungen-verfolgen-und-verzogerte-mails).
- Kommentare: `Status` (`None`, `Open`, `Closed`) und App-`Properties`, `PUT /api/v1/comments/{id}/status` mit der neuen Berechtigung `Social.Comments.SetStatus`, `SocialOptions.ValidateComments` (eine Prüfung vor jeder Änderung), das Domain-Event `CommentChanged` (nach dem Commit). `CoworkeeComments` zeigt den Status, bietet ein Status-Menü und nimmt `NewStatus` für neue Kommentare; `ISocialApi.SetCommentStatusAsync` und `AddCommentAsync(..., CommentRequest)`. `Comment` ist jetzt ein Aggregate Root; Apps brauchen eine Migration. Siehe [Social](../modules/social.md#status-app-werte-und-prufungen).
- Exporte: `GET /api/v1/data/{set}/export/stream` streamt Fortschrittszeilen (NDJSON) und endet mit einem einmaligen anonymen Download-Link (fünf Minuten); ein Client, der vorher geht, bekommt die Datei per Mail. `POST /api/v1/data/{set}/export/mail` mailt einen Export an den Nutzer und weitere Empfänger. Geplante Exporte (`cw.ExportSchedules`, Berechtigung `DataTransfer.ExportSchedules`, Job `coworkee-export-schedules`): *Export planen* im Export-Menü der Tabelle, Seite *Geplante Exporte*, `IDataTransferApi`-Member, Mail-Vorlage `Data.Export`, `IExportMailer`. `ReportSchedule` hat `Every` und `Week` (monatlich am letzten Freitag), auch für Berichtsabos (neue Spalten). Apps brauchen eine Migration. Siehe [Import und Export](../web/import-export.md#fortschritts-stream-und-einmaliger-download).
- Temporäre Dateilinks: `POST /api/v1/files/{id}/token` und `POST /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}/token` liefern ein Token, das die Datei fünf Minuten lang ohne Anmeldung öffnet (`/api/v1/files/token/{token}/{name}`, inline oder `?download=true`); *Temporären Link kopieren* auf der Seite *Dateien*, `IFilesApi.CreateTokenAsync`, `IAttachmentsApi.CreateTokenAsync`. `IAccessTokens` (Tabelle `cw.AccessTokens`, einmalig oder bis zum Ablauf, nur Hashes gespeichert) für eigene anonyme Links. Apps brauchen eine Migration. Siehe [Dateien](../modules/files.md#temporare-links).
- `CodeEditor.Highlight`: ein regulärer Ausdruck, dessen Treffer hervorgehoben werden; der Mail-Inhaltseditor hebt `{{ ... }}` hervor.
- Mail-Inhaltseditor: Platzhalter sind Chips mit ihrem Namen, die visuelle Werkzeugleiste hat die Mail-Formatierungen und *Platzhalter einfügen*, Strg+Leertaste öffnet die Platzhalterliste in beiden Modi, `{{` wirkt im Visuell-Modus wie `{`. Siehe [Mailing](../modules/mailing.md).

### Geändert

- OData-Facetten, deren Wert über eine Navigation zu einem Set mit Zeilenfiltern gelesen wird (`ValuePath = "Buyer.OrganizationId"`), werden über die Ziele aufgebaut und gezählt, die der Benutzer sehen darf; eine Zeile, deren Ziel ausgeblendet ist, hat dort keinen Wert (so wie `$expand` `null` zeigt) und fällt aus dieser Gruppe heraus. Bisher fielen solche Facetten weg. Facetten über den Schlüssel des Ziels (`it.Bin.Id`) folgen jetzt derselben Regel und zählen ausgeblendete Ziele nicht mehr. Ein Ziel-Set, das der Benutzer nicht lesen darf oder dessen Zeilenfilter mehr als `Where` tun, lässt die Facette weiter wegfallen. Eine Facette fällt außerdem weg, wenn ihr Beschriftungspfad oder ein Wertpfad auf eine andere Eigenschaft der Zeile als ihre eigene einen Member liest, der dem Benutzer gesperrt ist, oder ein Beschriftungspfad sich nicht prüfen lässt (ein Ausdruck). Siehe [OData](../web/odata.md#navigationen-folgen-ihrem-ziel).
- Ein Zeilenfilter, der außerhalb seines Sets scheitert, wird einmal pro Typ und Prozess protokolliert statt bei jeder Anfrage.
- Das Export-Menü von `CoworkeeDataTable` nutzt `IDataTransferApi.StreamExportAsync` statt `ExportAsync`; Komponententests, die dafür `ExportAsync` stubben, stubben `StreamExportAsync`. `IDataTransferApi` hat das neue Member `CancelJobAsync`: handgeschriebene Implementierungen und Test-Fakes ergänzen es.
- Benachrichtigungen: `cw.PendingNotificationMails` bekommt `MailModel`; fügen Sie eine Migration hinzu. Verzögerte Benachrichtigungsmails werden in der Organisation gerendert, die sie gesendet hat (ihre Vorlagenversionen), und tragen sie im Mail-Protokoll, wie sofortige. Das Mail-Layout verlinkt `unsubscribe_url` nur, wenn sie eine absolute http(s)-Adresse ist.
- Wer *In der Registrierung angeboten* (`RoleRequest.SelectableForRegistration`) oder *Wird neuen Benutzern zugewiesen* einschaltet, braucht `Identity.Users.Manage` und jede Berechtigung der Rolle; `Roles.Manage` allein bekommt 403 (`identity.role_offer_more_permissions`). Dasselbe gilt, wenn eine Gruppe Standardgruppe wird, die Standardgruppe Rollen bekommt oder eine Rolle oder Gruppe, die neue Benutzer bekommen, Berechtigungen hinzubekommt (`Groups.Manage` oder `Permissions.Manage` allein).
- `IGroupScope` hat zwei neue Member, `DefaultGroupIdAsync` und `OwnersAsync`; eigene Implementierungen und Test-Fakes ergänzen sie, ebenso die neuen `ICoworkeeApi`-Member `SetGroupOwnersAsync`, `GetDefaultGroupIdAsync` und `SetDefaultGroupAsync`. `RoleRequest` und `GroupDto` haben neue optionale Parameter (`IsDefault`, `OwnerIds`); `RoleRequest.SelectableForRegistration` ist jetzt ein `bool?`: Ein Kennzeichen, das null bleibt, behält seinen Wert, so dass die Rollenseite nur den geänderten Schalter schickt. Eine Migration ist nötig: `cw.Groups.IsDefault`, `cw.GroupMembers.IsOwner` und `cw.Roles.IsDefault` sind neue Spalten, und der gefilterte eindeutige Index `IX_Groups_TenantId_IsDefault` erlaubt eine Standardgruppe je Mandant. Indexfilter eigener Model-Contributors dürfen Wahrheitswerte als `= TRUE` schreiben; auf SQL Server werden sie zu `= 1`.
- `CodeCompletion.InsertText` ist jetzt der ganze Text samt Auslöser (`{{ name }}` statt ` name }}`): Die Auswahl ersetzt, was vom `CompletionTrigger` getippt ist, und die schließenden Klammern, die Monaco ergänzt hat, und Strg+Leertaste fügt überall einen vollständigen Text ein. Neues Flag `Snippet` für Monaco-Snippets (`{{ if $1 }}`). Eigene Vorschläge für `CodeEditor` brauchen den Auslöser im Text.
- Mail-Inhaltseditor: Inhalte, deren Markup der visuelle Editor ändern würde (andere Styles als `color`, `background-color` und `text-align`, Tags über Textformatierung hinaus, Kommentare), öffnen sich im Quelltext, eine gestaltete Schaltfläche geht beim Speichern also nicht mehr verloren. Die mitgelieferten Vorlagen mit Schaltfläche öffnen sich im Quelltext.

### Behoben

- Der BFF sendet `X-Content-Type-Options: nosniff` auch bei Antworten, die der Reverse Proxy von der API weiterreicht, nur einmal (sie trugen es doppelt); eine eigene `Referrer-Policy` einer Antwort bleibt erhalten.
- OData: ein Member mit Werttyp, über eine Navigation zu einem Set gelesen, das der Benutzer nicht lesen darf (`$filter=Main/Id ne null`), antwortete `500`; er ist jetzt `null` wie der Rest dieses Ziels.
- Gruppenseite: Der Reiter Rollen zeigte keine Rollen, und wer eine wählte, entfernte die übrigen Rollen der Gruppe; *Alle Mitglieder verschieben nach…* erschien nie. Das OData-Set `Groups` lieferte `Members` und `Roles` als leere Listen. Es enthält jetzt die echten `Roles` und keine `Members` mehr, das Users-Set seine echten `Groups`. `GroupRow` (Coworkee.Client.Blazor) hat kein `Members` mehr, `GroupMemberRow` entfällt; Mitglieder zählt man auf `Users` mit `Groups/any(m: m/GroupId eq {id})`.
- Der visuelle Mail-Editor zeigte eine leere Werkzeugleiste: `RichTextEditor` übergab `Tools="null"`, was MudExRichTextEditor 9.5.5 als „keine Werkzeuge“ liest. Er übergibt `Tools` jetzt nur, wenn gesetzt.
- Quelltext-Modus des Mail-Editors: `{{` tippen und einen Platzhalter wählen ergab `{{ name }}}}`, weil Monaco die Klammern schon geschlossen hatte.
- Sicherheit, OData: Zeilenfilter und Set-Berechtigungen gelten jetzt auch für Navigationen. `$expand` zeigt nur die Zeilen, die das Ziel-Set dem Benutzer auflistet (eine ausgeblendete einzelne Navigation ist `null`), `$filter` mit `any`/`all`/`$count` und `$orderby` über eine Navigation sehen nur sichtbare Zeilen, auch in Exporten, `query_data`, Facettenfiltern, `ODataEntityAccess.FilteredAsync` und der globalen Suche. `$expand` in ein Set ohne dessen Berechtigung antwortet `403`, in einen Typ, dessen `IODataEntityFilter<T>` mehr als `Where` tut (`OrderBy`, `Take`, eine neue Abfrage), `400`. Solche Filter sollten einfache `Where`-Aufrufe werden, wenn ihr Typ über Navigationen erreicht wird. `ODataNavigationScope` wendet die Regeln auf eigene Abfragen an. Siehe [OData](../web/odata.md#navigationen-folgen-ihrem-ziel).
- Sicherheit, Berichte: Felder über eine Navigation (`Customer/Name`) gruppieren und aggregieren nur über die Zeilen, die das Ziel-Set dem Benutzer zeigt; ein ausgeblendetes Ziel zählt als leer. Bisher galt nur die Berechtigung des Sets. Tabellen-Widgets und Abo-Tabellen lesen sie genauso.
- OData: `Hide` und `HideUnless` wirken für Member, die eine Basisklasse deklariert, auch wenn das EDM den Basistyp zwischen Sets teilt (eine Navigation zeigt auf die Basis): der Member bleibt im Modell und wird nur auf dem ausblendenden Set abgewiesen (`403`), mit einer Warnung beim Start. Geschützte Eigenschaften werden nach dem eigenen Typ der Zeile geprüft, so dass ein `HideUnless` auf einer geerbten Eigenschaft in Listen und expandierten Zeilen hält. Siehe [OData](../web/odata.md#eigenschaften-ausblenden).
- OData-Antworten mit `400` tragen ODatas eigene Meldung in `detail`; andere Abfragefehler (EF kann die Abfrage nicht übersetzen, was Zeilenfilter zitieren kann) kommen ohne Detail und werden protokolliert.
- Sicherheit, OData: die Prüfungen geschützter Eigenschaften, der `$expand`-Berechtigungen und der Navigationsfilter lesen die Optionen so, wie OData sie parst; ein Schlüssel mit Leerzeichen (`?+$filter=`, `%20$expand=`) umging sie alle. Parameter-Aliase (`@a=Size`) und `$apply` über Navigationen antworten `400`. `[AutoExpand]`-Navigationen folgen ihrem Ziel (ein ausgeblendetes oder verbotenes Ziel ist `null` oder leer).
- Sicherheit, OData: Facetten zählen auf den eingeschränkten Zeilen (ein `$filter` über eine Navigation zählte ausgeblendete Zeilen mit), und eine Facettenbeschriftung über eine Navigation (`LabelPath = "it.Customer.Name"`) zeigt den Schlüssel für Zeilen, die der Benutzer nicht sehen darf.
- Sicherheit, OData: berechnete Eigenschaften mit `Permission` werden auch hinter Navigationen abgewiesen (`$expand=Bins($select=Volume)`, `$filter=Featured/Volume gt 0`) und in expandierten Zeilen weggelassen; `Hide` auf einer Navigation einer geteilten Basis hält auf Zeilen, die über die Basis erreicht werden.
- OData: zwei gefilterte Referenzebenen (`Invoice/Shipment/Customer`) und eine Sammlung unter einer ausgeblendeten Referenz lassen sich übersetzen; ein Zeilenfilter, der auf der In-Memory-Abfrage scheitert, aus der der Scope ihn liest, blendet nur seinen eigenen Typ aus, und geprüft werden nur die Navigationsziele, die eine Abfrage erreicht. `ODataNavigationScope.For(services, type)` mit `ApplyAsync` ersetzt `ForAsync` und `Apply`; Berichte prüfen jedes Ziel einmal pro Abfrage.
- OData: `/odata/<Set>/$count` antwortete `500`; die Seitengröße des Modells (`[Page]`) gilt auf Entity-Sets wieder.
- Globale Suche: Felder über eine Navigation (`t => t.Bin!.Name`) werden in der Abfrage mit den Regeln der Navigation gelesen; ein ausgeblendetes Ziel lässt das Feld leer. Bisher las der Titel sie aus der geladenen Zeile, in der Navigationen nicht geladen sind.
- Berichte auf SQLite gruppieren `DateTimeOffset`-Felder eines Coworkee-DbContext nach Zeiträumen (Jahr, Quartal, Monat, Woche, Tag, in UTC); bisher wurden sie abgelehnt. Der DbContext speichert sie als Zahlen; die Zeiträume werden daraus berechnet.
- Sicherheit, OData: die Prüfungen geschützter, ausgeblendeter und berechneter Eigenschaften laufen auf der gebundenen Abfrage statt auf ihrem Text: `Featured/ Size` (ein Leerzeichen nach `/`) und `$compute=Owner/ Code as C` umgingen sie, und Literale mit einem Eigenschaftsnamen (`'a/Note'`) wurden abgewiesen. Export, Berichtsfilter, Facettenfilter und `query_data` nutzen dieselbe Prüfung. `$search` (Listen und Exporte) sucht nur in Eigenschaften, die der Benutzer lesen darf. Facetten, deren Wert über eine Navigation gelesen wird, fallen weg. `$apply` über Navigationen wird nur zu Zeilen mit Zeilenfiltern oder Berechtigungen abgewiesen.
- Sicherheit, OData: Aggregate über Entity-Sets in `$apply` (`aggregate(Employees(Salary with max as M))`) lasen geschützte Eigenschaften an den Prüfungen vorbei; jetzt wird jeder Member geprüft, den ein geparster Knoten hält, und eine Abfrage, die die Prüfung nicht parsen kann, antwortet `400`. `ISearchable`-Suchfelder über eine Navigation folgen den Regeln des Ziels. Facetten über eine Navigation fallen nur weg, wenn das Ziel einschränkt oder der Wert gesperrt ist; Schlüssel und Ziele ohne Regeln bleiben. Ein Member einer geteilten Basis, der auf einem Set ausgeblendet ist, bleibt auf den anderen lesbar.
- Sicherheit, OData: `ISearchable`-Suchfelder werden an jedem Member geprüft, den sie lesen (Verkettungen, Methodenaufrufe), und über Navigationen zu gefilterten Zielen weggelassen; eine Facette über den Schlüssel des Ziels braucht den eigenen, gemappten und lesbaren Fremdschlüssel der Zeile auf den EF-Schlüssel, sonst folgt sie den Regeln des Ziels; Facetten über eine Sammlung werden beim Start abgewiesen; ein Abfrageknoten, den die Prüfung nicht lesen kann, antwortet `400`. Berichte auf SQLite weisen Zeiträume des `DateTimeOffset` eines externen Kontexts sauber ab.
- `AddODataImport` mit Id (Aktualisieren, Upsert) weist ein Set, dessen Schlüssel keine Guid ist, bei der Registrierung ab und aktualisiert Zeilen von Sets mit einem Guid-Schlüssel außer `Id`. `AddExtendedAttributes` weist eine Entity ohne Guid-`Id` ab.
- Sicherheit, OData: Abfrageoptionen ohne `$` (`filter=`, `orderby=`) werden nicht mehr gelesen; sie umgingen die Prüfung geschützter Eigenschaften. Clients senden `$filter`.

### Sicherheit

- Exporte: jede Statusänderung eines Export-Jobs gilt nur aus ihrem erwarteten Status (laufend zu wartend, wartend zu laufend, laufend zu fertig oder fehlgeschlagen, laufend oder wartend zu abgebrochen), auch in der Aufräumung liegengebliebener Exporte, die Jobs einzeln scheitern lässt. Ein Abbruch oder die Aufräumung, die eintreffen, während ein gestreamter Export an die Warteschlange übergeben wird oder endet, gewinnen: Der Stream endet mit `cancelled` oder `failed` statt mit einem Fehler, und nichts wird eingereiht, behalten oder gemailt. Der Export-Job mailt erst, nachdem sein Status fertig gespeichert ist; eine gescheiterte Mail lässt ihn fertig mit einer Meldung (bisher wurde der Job fehlgeschlagen).
- Die Exportgrenze pro Benutzer gilt für gestreamte, Hintergrund- und gemailte Exporte und wird unter einer Sperre pro Benutzer geprüft. Liegengebliebene Exporte zählen ab `StartedAt` (neue Spalte von `cw.DataTransferJobs`, deren `Status` jetzt ein Concurrency-Token ist) plus einem Puffer; ein Export-Job führt nur wartende Jobs aus und behält einen Fehlschlag, den die Aufräumung inzwischen schrieb. Benachrichtigungsmails gehen nur an aktive Adressen; verzögerte behalten den neuesten Text, wenn die Outbox eine ältere wiederholt. Apps brauchen eine Migration.
- Anonyme Token-Links (temporäre Datei- und Anhang-Links, Export-Downloads) sind pro Adresse in der Rate begrenzt (Policy `tokens`, 120 pro Minute), und ihre Tokens sind in den Logs von ASP.NET Core, HttpClient und YARP (samt Scopes) und in den Activities ein- und ausgehender sowie weitergeleiteter Anfragen maskiert (`***`), in API und BFF; `Coworkee.Core.Diagnostics.SecretPaths` für eigene Hosts und Logs. Coworkee.Bff verweist jetzt auf Coworkee.Core. Abgelaufene Tokens löscht das Aufbewahrungsziel `access-tokens`.
- Exporte: gestreamte Exporte haben eine Grenze pro Benutzer (`Coworkee:OData:MaxConcurrentExports`, 429), übergeben Exporte über `BackgroundExportRows` an den Export-Job und brechen nach `Coworkee:OData:ExportTimeout` ab; liegengebliebene laufende Exporte schlagen fehl. Geplante Exporte senden nichts mehr, sobald der Besitzer deaktiviert ist oder `DataTransfer.ExportSchedules` oder die Berechtigung des Sets verloren hat, und Exporte ausgewählter Gruppen schlagen fehl, wenn keine davon mehr zugänglich ist, statt alle zu listen.
- Benachrichtigungen erreichen Verfolger nur, solange sie die Entität noch sehen (jeder Verfolger wird gegen das `Followable<TEntity>`-Set geprüft); Verfolger von `Followable(string)`-Typen nur über ein `Audience`. Wartende Benachrichtigungsmails werden über die Outbox geschrieben, nachdem der sendende Befehl festgeschrieben ist, sind pro Benutzer, Typ und Entität eindeutig, werden nach Version übernommen und lassen den Befehl nie scheitern. Der Job `coworkee-stale-exports` lässt Exporte scheitern, die länger als `ExportTimeout` hängen; ohne Retention-Modul werden abgelaufene Zugriffstokens gelöscht, sobald ein anderes Token eingelöst wird.
- Kommentare: Einen Status zu ändern, auch als Autor oder beim Wiederöffnen, braucht `Social.Comments.SetStatus`; Autoren geben einen Status nur beim Schreiben an.

## 0.0.1.41 (2026-10-27)

### Hinzugefügt

- Gruppenbaum und Geltungsbereich: Gruppen haben eine übergeordnete Gruppe und einen `Code`-Pfad (anlegen unter einer übergeordneten, verschieben mit `PUT /api/v1/identity/groups/{id}/parent`, Löschen entfernt den Teilbaum), Mitglieder lassen sich hinzufügen, entfernen und verschieben, `IGroupScope` (`Coworkee.Application.Groups`) liefert Filtern die zugänglichen, ausgewählten und aktiven Gruppen, `<GroupScopePicker />` lässt Benutzer Listen auf einzelne Gruppen einschränken, `AddGroupDetailTab` ergänzt Reiter auf der Gruppenseite, Gruppenimport über den Pfad der übergeordneten Gruppe. Neue Berechtigungen `Identity.Groups.ManageMembers` (in `Manage` enthalten) und `Identity.Groups.ScopeAll`; siehe [Identität](../features/identity.md#gruppenbaum-und-geltungsbereich).
- Externe Datenbanken: mit `AddCoworkeeExternalDbContext<TContext>()` lesen OData-Sets, Zeilenfilter, Suche, Export, Berichte und Client-Entities Entities eines zweiten, einfachen `DbContext`, und die Unit of Work speichert ihn; Client-Entities nehmen `ChangedAt`-Datumsspalten für Entities ohne `IAuditable`. Siehe [Persistenz](../fundamentals/persistence.md#externe-datenbanken).
- Users-OData-Set: `Groups`-Mitgliedschaften, Filter `Groups/any(m: m/GroupId eq {id})`.
- Gruppenseite: Schaltflächen für Import (`Groups.Manage`) und Export. Das Set `Groups` hat ein berechnetes `ParentPath` („Kunde A/Hamburg“), und der Export schreibt `Name`, `Description` und `ParentPath` in Baumreihenfolge, so dass sich die Datei wieder importieren lässt, auch in einen anderen Mandanten.
- Berechnete OData-Eigenschaften mit `Exported = true` sind Spalten des Exports; `ComputedQueryRoot` (aus Workflows verschoben) und `ODataComputedProperty.Inline` helfen, Unterabfragen darin zu schreiben.
- Als anderer Benutzer anmelden: Berechtigung `Identity.Users.Impersonate`, *Anmelden als* in der Benutzerliste und auf der Benutzerseite, *Zurück zu meinem Konto* im Benutzermenü. `POST /api/v1/identity/users/{id}/impersonation` stellt ein Ticket für eine Minute aus, `/bff/impersonate` und `/bff/stop-impersonation` wechseln die Anmeldung über die Auth-Server-Seiten `/Account/Impersonate` und `/Account/StopImpersonation`. Tokens tragen `impersonator` und `impersonator_name`, `/bff/user` liefert `ImpersonatorId` und `ImpersonatorName`. `[NotWhileImpersonating]` lehnt einen Request während einer Übernahme ab; siehe [Identität](../features/identity.md#als-anderer-benutzer-anmelden).
- `AuthClientOptions.AllowImpersonation` (`Coworkee:Auth:Clients:<n>:AllowImpersonation`, standardmäßig aus): Nur solche Clients bedienen jemanden, der als anderer Benutzer angemeldet ist, die anderen antworten mit `access_denied`. `AddWeb` setzt es für den Web-Client; setze es für eigene BFF-Clients, die *Anmelden als* unterstützen sollen.
- `AuthServerOptions.MaxImpersonationDuration` (`Coworkee:Auth:MaxImpersonationDuration`, 8 Stunden): Eine Übernahme endet bei der nächsten Autorisierung oder dem nächsten Refresh danach. Sie endet auch, wenn sich der Aufrufer überall abmeldet, sein Passwort ändert, gesperrt wird oder die Regeln nicht mehr gelten.
- `AuditQuery.ImpersonatorId` (`GET /api/v1/audit?impersonatorId=...`); `ImpersonatedUser`, `JobEnvelope` und `IntegrationMessage` haben eine optionale `ImpersonatorId`.

### Geändert

- Apps brauchen eine Migration (`dotnet ef migrations add GroupTree`): `cw.Groups` bekommt `ParentId` und `Code`, der Name ist pro übergeordneter Gruppe statt pro Mandant eindeutig, neue Tabelle `cw.GroupSelections`. Der Migrationshost vergibt den vorhandenen Gruppen ihre Codes.
- `SetGroupMembers` braucht `Identity.Groups.ManageMembers` statt `Manage`; Rollen mit `Manage` funktionieren weiter, es enthält die neue Berechtigung.
- `ICoworkeeApi` hat neue Gruppen-Mitglieder (`GetGroupChildrenAsync`, `SearchGroupTreeAsync`, `MoveGroupAsync`, `AddGroupMembersAsync`, `RemoveGroupMembersAsync`, `MoveGroupMembersAsync`, `GetMyGroupsAsync`, `SelectGroupsAsync`): eigene Implementierungen und Test-Fakes kompilieren erst wieder, wenn sie sie ergänzen.
- `PUT /api/v1/identity/groups/{id}` mit einer anderen `ParentId` als der aktuellen übergeordneten Gruppe antwortet mit 400; verschoben wird eine Gruppe mit `PUT /api/v1/identity/groups/{id}/parent`. Fehlt `ParentId`, bleibt die übergeordnete Gruppe.
- `IUnitOfWork` liefert eine Hülle, die die externen Contexts und dann den Context der App speichert, nicht mehr den DbContext selbst; Code, der es in einen DbContext umgewandelt hat, lässt sich stattdessen den Context geben.
- Aspire 13.6.4 (App-Host-SDK, `Aspire.Hosting.*`, `Aspire.Hosting.Testing`), CommunityToolkit-Aspire-Pakete 13.6.1, Nextended 10.1.48; `coworkee update` hebt die festgelegten Pakete an.
- Apps brauchen eine Migration (`dotnet ef migrations add Impersonation`): `cw.AuditEntries` und `cw.OutboxMessages` bekommen die Spalte `ImpersonatorId` (nullable).
- `ICoworkeeApi` hat das neue Mitglied `StartImpersonationAsync`, `ICurrentUser` das Standardmitglied `ImpersonatorId` (null): Eigene Implementierungen von `ICoworkeeApi` und Test-Fakes kompilieren erst wieder, wenn sie es ergänzen; eigene `ICurrentUser`-Implementierungen, die Claims lesen, sollten den Claim `impersonator` liefern.
- Ist jemand als anderer Benutzer angemeldet, antworten die Konto- und die Zustimmungsseite des Auth-Servers mit 403, und das Ändern der eigenen E-Mail-Adresse, das Anlegen von API-Schlüsseln, der Export der persönlichen Daten, das Löschen des eigenen Kontos, die Wahl der aktiven Rolle sowie das Anlegen und Ändern von Webhooks und Bericht-Abonnements werden abgelehnt (`auth.impersonating`).
- `IsLocalPath` des BFF (`/bff/login`, `/bff/impersonate`, `/bff/stop-impersonation`) lehnt Rücksprungadressen mit Steuerzeichen oder Backslashes ab.
- `[Realtime]` sendet weiterhin an alle mit der Ansichts-Berechtigung; sind Gruppen Kunden in einem Mandanten, sehen Clients anderer Einheiten Datensatz-IDs und geänderte Eigenschaftsnamen. Themen pro Gruppe folgen.

## 0.0.1.40 (2026-10-25)

### Behoben

- Kibana: Die Anmeldung endete mit 500 auf `/oauth2/callback` („id token issued by a different provider"); oauth2-proxy erwartet den Issuer mit dem abschließenden Schrägstrich, den der Auth-Server in `iss` schreibt.

## 0.0.1.39 (2026-10-25)

### Hinzugefügt

- Open WebUI: `app.AddOpenWebUI(ollama)` fügt einen Chat über die Modelle von Ollama hinzu, mit Anmeldung am Auth-Server wie die anderen Tools; Template-Option `openWebUI` (`--open-web-ui`, mit `--ai-provider ollama`), eine Karte im Studio und Teil der Vorlage *Everything*; Deploy-Tool `openwebui`.

### Geändert

- Grafana, WebDataStudio und AspireUI melden sich am Auth-Server der App an, mit oder ohne Keycloak, wie der Proxy von Kibana: je ein Client `{app}-{tool}`, nur Administratoren der Systemorganisation, als Admins des Tools. Die lokale Administrator-Anmeldung bleibt. Clients im Keycloak-Realm bekommen sie nicht mehr.
- Auth-Server: Benutzerinfo-Endpunkt `/connect/userinfo` (sub, email, name, role, tenant). `Coworkee:Auth:DynamicBackchannel` nennt An- und Abmeldung nach dem Issuer und Token, Benutzerinfo und Schlüssel nach der gefragten Adresse; so erreichen Tools in Containern ihn über das Container-Netz, der Browser über die Host-Adresse. Der App-Host setzt es mit dem Issuer in einem lokalen Lauf.
- Grafana 13.2.4 (Nextended 10.1.47); Datenquellen und Volumes von 11.5 funktionieren weiter. **Handlungsbedarf:** Ein App-Host, der `Nextended.Aspire.Hosting.AspireUI` pinnt (Option `aspireUI`), hebt den Pin auf 10.1.47, sonst scheitert das Restore mit NU1605.
- Studio: Karten von Optionen, die gerade keine Rolle spielen, bleiben sichtbar, deaktiviert, mit dem Grund als Tooltip; Kibana steht direkt nach der Suche und gehört zur Vorlage *Everything*.

### Behoben

- Auth-Server: Clients mit `response_mode=form_post` (der OpenID-Connect-Handler von ASP.NET Core, WebDataStudio) bekamen nach der Anmeldung eine leere Seite; die Content Security Policy blockierte das Script, das die Antwort weiterschickt. Sie erlaubt genau dieses Script jetzt über seinen Hash.
- Kibana: Die Anmeldung eines lokalen Laufs schickt den Browser an die Host-Adressen von Auth-Server und Proxy; sie ging an `aspire.dev.internal`, das nur Container kennen. Das Dashboard verlinkt `kibana-server` nicht mehr, darüber kam jeder ohne Proxy herein.
- AspireUI: Ein lokaler Lauf gibt ihm wie ein Deployment das Volume `{app}-aspireui-data`. Über das geteilte `aspireui-data-aspireui` setzte die zuletzt gestartete App die Keycloak-Anmeldung aller anderen (404 auf `/realms/<andere App>/.well-known/openid-configuration`). Das alte Volume bleibt; löschen mit `docker volume rm aspireui-data-aspireui`, sobald es nichts mehr nutzt.

## 0.0.1.38 (2026-10-25)

### Neu

- Themes: sechs neue eingebaute Themes, 21 insgesamt, die sich auch darin unterscheiden, wo das Logo sitzt: GitHub (dunkler Header mit Logo, kein Logo im Menü), LinkHub (Pillen-Schaltflächen per eigenem CSS, Logo nur im Menü), Terminal (gar kein Logo), Slate (dunkle Seitenleiste mit Logo, schlichter Header), Ember und Mint (Logo nur im Header). Eingebaute Themes können jetzt eigenes CSS mitbringen, App-Themes übernehmen es von ihrer Basis. CLI/Template `--theme`, Studio-Karten. Siehe [Eingebaute Themes](../modules/theming.md#eingebaute-themes).
- Kibana: `options.UseKibana()` stellt Kibana neben den Elasticsearch-Container (Template- und CLI-Option `kibana`, Studio-Karte *Kibana*, Deploy-Tool `kibana`). Davor meldet oauth2-proxy am Auth-Server der App an, mit Keycloak, wenn es an ist; Kibanas eigenes Single Sign-on bräuchte eine kostenpflichtige Elastic-Lizenz. Neu ist `AuthClientOptions.SystemAdministratorsOnly`: Bei so einem Client lässt der Auth-Server nur Administratoren der System-Organisation herein. Siehe [Kibana](../hosting/aspire.md#kibana).
- Backups: ein heruntergeladenes Zip wieder hochladen (*Backup hochladen* auf `/admin/backups` und in der AirWorks-Backup-App, `POST /api/v1/backups/upload?name=`, `UploadBackupCommand`); es steht in der Liste wie ein hier erstelltes Backup und wird genauso wiederhergestellt. Siehe [Datenbank-Backups](../modules/backups.md).

### Korrekturen

- Berichtsliste: Favoritenstern und Menü einer Berichtskachel stehen auf einer Linie.

## 0.0.1.37 (2026-10-20)

### Breaking Changes

- **Migration nötig** in Apps mit `Coworkee.Reporting` (das Template hat es standardmäßig): die neuen Tabellen `cw.ReportSubscriptions` (Berichtsabos) und `cw.OutgoingMailAttachments` (Mailing, Dateien eingereihter Mails). `CoworkeeReportingModule` hängt jetzt von `CoworkeeMailingModule` ab.
- `DateRanges` ist von `Coworkee.Client.Blazor.Reporting.State` nach `Coworkee.Contracts.Reporting` gezogen (der Server nutzt es auch); wo es direkt aufgerufen wird, das `using` ergänzen.
- **MudBlazor.Extensions 9.11.6**: Apps, die MudBlazor.Extensions selbst festlegen, gehen auf 9.11.6.

### Neu

- Berichte: Abos per Mail. *Per Mail abonnieren* an einem Bericht schickt ihn täglich, wöchentlich oder monatlich zu einer Uhrzeit einer Zeitzone, auf Wunsch mit eigenem Zeitraum und eigenen Facetten; die Mail (`Reports.Subscription`, alle Sprachen) in der Sprache des Abonnenten (sonst der Standardsprache der Organisation) zeigt Kennzahlen mit ihren Schwellenwert-Farben und die ersten Zeilen der übrigen Widgets (bei Zeitreihen die neuesten Zeiträume), eine Excel-Arbeitsmappe enthält alle Zeilen, ein Link beendet das Abo. Der Job `coworkee-report-subscriptions` führt jedes als der Abonnent aus, seine Berechtigungen und Zeilenfilter gelten. *Berichte › Abos* listet sie; die neue Berechtigung `Reports.Subscriptions` zeigt die der Organisation. Mailing: Anhänge (`MailAttachment`, `IMailSender.QueueWithAttachmentsAsync`, `MailEnvelope.Files`) für alle vier Anbieter; eigene `IMailTransport`s, die `Files` nicht beachten, funktionieren weiter ohne sie. Siehe [Abos per Mail](../modules/reporting.md#abos-per-mail).
- Berichte: Berichte mit KI erstellen und ändern. *Mit KI erstellen* in der Berichtsliste und *KI bitten, diesen Bericht zu ändern* im Designer schicken einen Prompt an `POST /api/v1/reports/generate` (`GenerateReportDefinitionQuery`, `Reports.Manage`, braucht ein KI-Modell): der Server baut die Anweisungen aus den Quellen, die der Benutzer lesen darf, prüft die Antwort wie beim Speichern und fragt mit den Fehlern erneut (höchstens zweimal); die Definition öffnet sich ungespeichert im Designer (`reports/new` für einen neuen, Rückgängig für eine Änderung). Neues Assistenten-/MCP-Werkzeug `generate_report`; `create_report` und `update_report` werden dem Assistenten jetzt angeboten (sie laufen nach der Bestätigung des Benutzers). Siehe [Einen Bericht mit KI erstellen](../modules/reporting.md#einen-bericht-mit-ki-erstellen).
- Berichte: Schwellenwerte. `WidgetOptions.Thresholds` (`ThresholdStop`: Startwert, Theme-Farbe `success`/`warning`/`error`/`info` oder `#rrggbb`, Bezeichnung) färben Werte und Tachos von Kennzahlen, Pivot-Zellen, die Tabellenspalte `ThresholdColumn` und mit `ColorBarsByThreshold` Balken; jedes Band zeigt zusätzlich ein Symbol und seine Bezeichnung. Der Designer hat einen Bänder-Editor mit *Bänder aus dem Ziel*. Siehe [Schwellenwerte](../modules/reporting.md#schwellenwerte).
- Berichte: Umschalter für Betrachter. `WidgetOptions.Metrics` (`MetricView`: Bezeichnung, Aggregate, Zahlenformat, zusätzlicher Filter) und `WidgetOptions.Buckets` (`BucketView`: Bezeichnung, Gruppierungsfeld, Datumsstufe, Datumsfeld) bieten Alternativen, die Betrachter im Kopf von Kennzahlen, Diagrammen, Pivots und Tabellen wählen; der Bericht bleibt unverändert, Exporte nutzen die Wahl, und die Wahl bleibt je Benutzer in der neuen Benutzereinstellung `Reports.Views` erhalten. Beim Speichern wird jede Alternative geprüft. Siehe [Umschalter für Betrachter](../modules/reporting.md#umschalter-fur-betrachter).
- AirWorks: Vollbild-App-Starter. `Coworkee:AirWorks:Launcher` des AirWorks-Hosts (`menu`, Standard, oder `overlay`) erreicht den Desktop als `launcher` von `/bff/user`; das Template schreibt es in die `appsettings.json` des Hosts (Option `airworksLauncher`, CLI `--airworks-launcher`, Studio-Karte *AirWorks-App-Starter*). Der Starter listet die Apps der Administration unter *Administration* und andere Apps unter ihrer `launcherGroup` (neu an `CoworkeeApp`, `entityApp` und `embedApp`, das auch `shortcut` nimmt; `group` bleibt der Bereich der Administration), mit Kontextmenü (*Öffnen*, *Zum Desktop hinzufügen*) und Fokusfalle. Bestehende AirWorks-Clients setzen `@fgilde/airworks` in `ClientApp/package.json` auf Commit 9657ff3 (AirWorks 0.6.0), um ihn zu nutzen. Siehe [App-Starter](../web/airworks.md#app-starter).

## 0.0.1.36 (2026-10-20)

### Breaking Changes

- **MudBlazor.Extensions 9.11.5**: Apps, die MudBlazor.Extensions selbst festlegen, gehen auf 9.11.5.

### Korrekturen

- Navigation: der hinter den Filter-Chips getippte Filtertext bleibt beim Öffnen einer Seite im Filterfeld stehen; bisher wurde das Feld geleert, während der Filter weiter galt. Die Korrektur kommt mit MudBlazor.Extensions 9.11.5.

## 0.0.1.35 (2026-10-20)

### Breaking Changes

- Anhänge an Datensätzen: `IRecordAttachments.PutAsync`, `DeleteAsync` und `DeleteAllAsync` speichern nicht mehr selbst, sie gehören zur Unit of Work des Aufrufers (die Pipeline speichert nach einem Command, anderer Code ruft `IUnitOfWork.SaveChangesAsync`). Blobs zu nie committeten Zeilen werden am Ende des Scopes gelöscht, Blobs entfernter Zeilen nach dem Commit. App-Code, der sie außerhalb eines Commands aufrief, speichert jetzt selbst; lesende Aufrufe (`OpenAsync`, `ListAsync`) sehen nur gespeicherte Zeilen. Die HTTP-Endpunkte speichern wie bisher. Siehe [Anhänge an Datensätzen](../modules/attachments.md#im-app-code).
- **Migration nötig** in Apps mit `Coworkee.Social`: die neue Tabelle `cw.Reactions` (Emoji-Reaktionen).
- `Error.Validation(field, message).Message` ist die übergebene Meldung statt *One or more validation errors occurred.*; ebenso der `title` der 400-Problem-Details. `code` (`validation`) und `errors` bleiben gleich; die Überladung mit dem Dictionary behält den allgemeinen Text.
- **Migration nötig** in Apps mit `Coworkee.Workflows`: die neue Spalte `RequestedBy` von `cw.WorkflowApprovals` (wer den Übergang in die Genehmigung ausgelöst hat). Die Eskalation einer Genehmigung mit `NotByRequester()` nimmt die antragstellende Person nicht mehr als Genehmigende auf, wenn sie in der Eskalationsrolle ist; vor der Migration gestartete Genehmigungen haben keine gespeicherte antragstellende Person und werden nicht gefiltert.

### Korrekturen

- `coworkee entity add`/`module add`: generierte Listenseiten zeigen bool-Spalten als übersetztes *Ja*/*Nein*, Enum-Spalten mit ihrer übersetzten Bezeichnung (`EnumLabels`), `DateTimeOffset`-Spalten in Ortszeit und `DateOnly`-Spalten als kurzes Datum in der Kultur des Benutzers, statt *True*, Membernamen und `+00:00`-Offsets. Bestehende generierte Seiten können dieselben `CellTemplate`s übernehmen.
- Lokalisierung: 57 Texte der Bibliothek, die in jeder Sprache englisch erschienen, gibt es jetzt in allen 22 Sprachen: der Einrichtungsassistent (Beschriftungen, Schritte, Hinweise, Meldungen), die Beschreibungen der Seiten Berichte, Chat und Berichtsdaten, *Noch keine Berichte*, *Chat mit {0}*, die Berechtigungsmatrix und die Ressourcenberechtigungen (*Berechtigungen durchsuchen*, *Benutzer oder Gruppe*, ...), Versionsverlauf, Audit-Zeitleiste, Theme-Auswahl, *Meine Einstellungen* und die Schalter der Navigation. Der Test der literalen Schlüssel prüft auch `l[...]`, beide Texte von `L[a ? "…" : "…"]` und die Texte, die an `PageHeader` und `CoworkeeDataTable` gehen.
- Reporting: Berichtsnamen und -beschreibungen, Widget-Titel und Wertbeschriftungen zeigen ihre Übersetzung, wenn die App einen Text dafür hat (geseedete Berichte lassen sich lokalisieren; der gespeicherte Text bleibt der Schlüssel, `CoworkeeLocalizer.Stored`); ein Widget aus einer Vorlage speichert den Schlüssel der Vorlage statt des übersetzten Titels. Die Summe im Donut und die Ziellinie sind übersetzt, und Kategorien der x-Achse drehen sich um 45°, statt abgeschnitten zu werden ("2…", "Back…"). Siehe [Reporting](../modules/reporting.md#einen-bericht-auf-einer-quelle-anlegen-seed).
- `CoworkeeDataTable`: Spaltenköpfe behalten ihre Beschriftung auf einer Zeile, eine breite Tabelle scrollt also seitlich, statt ihre letzten Spalten ("Kostenstell", "Stat") unter die fixierte Aktionsspalte zu quetschen.
- Layout: der App-Titel in der App-Leiste bleibt einzeilig und endet auf schmalen Bildschirmen mit Auslassungspunkten, statt umzubrechen.
- `CoworkeeWorkflow`: das Fälligkeitsdatum einer Genehmigung behält seinen Abstand zum Wartetext ("…Personen. Fällig 25.10.").
- Aspire: `AddMigrations` verdrahtet die Module, die das Migrationsprojekt referenziert, wie bei jedem Dienst (Speicher, Mail, Redis, Suche, Übersetzung, Einträge in `app.Modules`); Dateien eines Seeds landeten vorher im lokalen Ordner des Migrations-Hosts und öffneten sich in der App mit 404. App-Hosts, die `CoworkeeModules.Storage` von Hand in die Migrationen verdrahtet haben, können diese Zeile streichen.
- Dialoge: ein Seitenblatt oder Dialog der Bibliothek, geöffnet aus einem Dialog, den die App mit dem einfachen MudBlazor-`ShowAsync` zeigt (etwa die Dateivorschau von `RecordAttachment`), blieb unsichtbar; MudBlazor.Extensions wandte seine Optionen auf den äußeren Dialog an. Das Layout markiert jetzt die schon offenen Dialoge, wenn ein neuer hinzukommt.
- Reporting: Diagramme über eine berechnete Quelle (`AddReportSource`) mit mehreren Zeilen pro Kategorie und Serie schlagen nicht mehr fehl (die Gruppierung im Speicher machte aus jeder Zeile eine eigene Gruppe, das Diagramm warf dann wegen doppelter Schlüssel); Diagrammserien addieren doppelte Kategorien.
- Datensatz-Anhänge: Mit `CreateScope()` erzeugte Scopes (Startcode, das Elsa-Modul, ältere Dienste) lassen sich mit eingeschaltetem Anhangsmodul wieder freigeben (`AttachmentBlobs` ist auch `IDisposable`).
- Sicherheit, Social: Kommentare, Tags, Bewertungen, Reaktionen und ihre Echtzeit-Topics eines mit Entitätsklasse registrierten Typs (`Comments<T>`, ...) verlangen jetzt, dass der Benutzer die Zeile über das OData-Set des Typs sieht (Berechtigung des Sets, Organisation, Soft Delete, Zeilenfilter `IODataEntityFilter<T>`); vorher reichten die Berechtigung und eine vorhandene Id. Tag-Zähler und `GET /api/v1/tags/{entityType}/entities` zählen nur sichtbare Zeilen. Typen ohne OData-Set behalten die Id-Prüfung; `Authorize(...)` ergänzt weiterhin Prüfungen, Hooks, die nur den Zeilenfilter wiederholten, können entfallen. Siehe [Social](../modules/social.md).
- Workflows: Für eine Entität, die der Command in derselben Unit of Work hinzugefügt hat, lädt `WorkflowEngine.LoadAsync` die `Include(...)`-Referenzen über ihren Fremdschlüssel, wenn nur die ID gesetzt war; `Describe`, Guards und Aktionen sehen dort kein `null` mehr.
- `CoworkeeDataTable`: die fixierte Aktionsspalte bleibt auf Zeilen unter dem Mauszeiger und gestreiften Zeilen deckend (die durchscheinende Zeilenfarbe liegt über der Oberfläche), langer Zellentext scheint nicht mehr unter den Knöpfen durch, im hellen wie im dunklen Modus.
- `coworkee entity add`/`module add`: Navigationseinträge, Seitentitel und Berechtigungsgruppen zeigen Namen aus mehreren Wörtern als Wörter („Benefit enrollments“, „Time off: Benefit enrollments“) statt des PascalCase-Plurals; Dialogtitel und Berechtigungsnamen taten das schon.
- `coworkee entity add`/`module add`: erzeugte Seiten geben `PageHeader` und `CreateText` Textschlüssel statt übersetzter Texte, die ein zweites Mal übersetzt wurden („People“ → „Personal“ → „Persönlich“). Regel: `PageHeader` und `CoworkeeDataTable.CreateText` übersetzen, Aufrufer übergeben Schlüssel. Erzeugte Seiten bestehender Apps entfernen das `@L[...]` um diese Werte.
- `coworkee entity add`/`module add`: Referenz-Facetten bekommen `LabelPath = "it.{Navigation}.{Anzeige}"`, damit eine Navigation mit dem Namen eines Dynamic-LINQ-Schlüsselworts (`Parent`, `It`, `Root`, ...) die OData-Menge nicht mehr mit 500 antworten lässt, wenn Facetten angefragt werden. Handgeschriebene Facetten auf so einer Navigation ergänzen das `it.` selbst. Siehe [OData](../web/odata.md#facetten).
- `ResourceCalendar`: ein Monat passt in die verfügbare Breite (schmalere Tagesspalten und Ressourcenspalte) und blendet am rechten Rand aus, wenn er scrollt; Zeilen wachsen mit einer zweizeiligen Ressourcenzelle, statt sie abzuschneiden; eine Zeile mit `UserId` zeigt Avatar mit Anwesenheit plus `Title` und `Subtitle` statt der Benutzerkarte ohne Untertitel.
- Sicherheit, Workflows: Zustand, Historie, Kommentare, Übergänge, Entscheidungen und das Echtzeit-Topic eines Workflows verlangen jetzt, dass der Benutzer die Zeile über ihr OData-Set sieht (Berechtigung des Sets, Organisation, Zeilenfilter `IODataEntityFilter<T>`); vorher reichten `Workflows.View` und eine Id. Genehmigende der offenen Genehmigung der Zeile sehen und entscheiden sie weiterhin. `WorkflowEngine.LoadAsync` nimmt ein optionales `WorkflowAccess` (Standard `See`). Siehe [Workflows](../modules/workflows.md#berechtigungen).
- Vorlage: `App.razor` bindet das Scoped-CSS-Bundle ein, damit `.razor.css`-Dateien des Web-Clients ohne Weiteres greifen (das Logo der Startseite nutzt eine). Bestehende Apps, deren Web-Client `.razor.css`-Dateien hat, ergänzen `<link href="@Assets["MyApp.Web.styles.css"]" rel="stylesheet" />` (mit dem Namen ihres Web-Projekts) nach dem Stylesheet von MudBlazor.Extensions.
- API-Tests einer App mit `--event-bus rabbitMq` starten ohne Broker: neue Einstellung `Coworkee:EventBus:RabbitMq:Enabled` (Standard `true`); die Fixture der Vorlage setzt sie auf `false`, die Events erreichen die Handler im Prozess. Bestehende Apps ergänzen `builder.UseSetting("Coworkee:EventBus:RabbitMq:Enabled", "false");` in ihrer `ApiFactory`. Siehe [Testen](../testing.md).
- `coworkee spec validate` lehnt eine Entität ab, deren Plural dem Namen gleicht (der erzeugte Feature-Namespace verdeckte den Entitätstyp, die App baute nicht).

### Neu

- Anhänge an Datensätzen: Echtzeit-Topic `attachments:{entityType}:{entityId}` (`AttachmentTopics.Record`) bei jedem hinzugefügten, ersetzten oder gelöschten Anhang, für Benutzer, die einen Slot des Datensatzes lesen dürfen; `RecordAttachment` folgt ihm und lädt neu. Abschnitt `attachments` im Export personenbezogener Daten (die Uploads des Benutzers, nur Metadaten; das Löschen behält die Dateien wie beim Abschnitt `files`). Siehe [Anhänge an Datensätzen](../modules/attachments.md#echtzeit-und-personenbezogene-daten).
- Workflows: `State(...).Approval(ctx => ..., rejected, a => a.ApprovedTo(...))` wählt den genehmigten (und mit einer zweiten Funktion den abgelehnten) Zustand bei der Entscheidung aus der Entität, etwa eine zweite Genehmigung für große Beträge hinter einem einzigen Einreichen-Übergang; die möglichen Zustände stehen in `ApprovedTo`/`RejectedTo` und werden beim Start und bei jeder Entscheidung geprüft. `ApprovalStep.ApprovedState`/`RejectedState` sind bei solchen Genehmigungen `null`; `ApprovedTargets`/`RejectedTargets` listen die Zustände. Siehe [Workflows](../modules/workflows.md#genehmigungen).
- Blazor: `CoworkeeDetailPanel<TKey>`, die Details eines Board- oder Listeneintrags in einer Schublade rechts (auf Smartphones bildschirmfüllend), gebunden an einen Query-Parameter (`?item={id}`, `QueryParameter`): Links, Neuladen und die Zurück-Taste öffnen und schließen ihn; Escape und die Schließen-Schaltfläche schließen ihn; die Fragmente `Title`, `Actions` und `ChildContent` bekommen den Schlüssel, dazu `Width`, `KeyChanged`, `Open(key)`. Siehe [Detailbereich](../ui/detail-panel.md).
- Anhänge an Datensätzen (`Coworkee.Files`, Modul `CoworkeeAttachmentsModule`, **Migration nötig** für die Tabelle `cw.RecordAttachments`): `services.AddRecordAttachments<LeaveRequest>("LeaveRequests", a => a.Slot("certificate", maxBytes, "application/pdf", "image/*").MultiSlot("documents").WriteRequires(permission))`; Endpunkte `/api/v1/attachments/{type}/{id}/{slot}` (Liste, inline oder Download, Upload, Löschen), deren Lesen der Zeilensichtbarkeit des OData-Sets des Typs folgt, Schreiben zusätzlich der Schreibberechtigung und den `Authorize`-Prüfungen; `IRecordAttachments` (`PutAsync`/`OpenAsync`/`DeleteAsync`/`DeleteAllAsync`/`ListAsync`) für App-Code, Hook `IAttachmentScanner` (Virenscan), Aufbewahrungsziel `orphaned-attachments`. Client: `IAttachmentsApi` und die Komponente `RecordAttachment` (ein Slot: Upload mit `MudExUploadEdit`, Ansicht mit `MudExFileDisplay`, Löschen). `ODataEntityAccess.VisibleIdsAsync<T>`: die Ids, die der aktuelle Benutzer sieht. Siehe [Anhänge an Datensätzen](../modules/attachments.md).
- Anonyme Datensätze: `IAnonymous` (oder die Basis `AnonymousEntity` mit zufälligen IDs per `Guid.NewGuid()`) für Zeilen, die nicht auf ihren Autor zeigen dürfen: kein `CreatedBy`/`ModifiedBy`/`DeletedBy`, kein Audit-Eintrag, Snapshots ohne `CreatedBy`, Outbox-, Webhook- und Elsa-Trigger-Nachrichten ohne Benutzer und Trace-ID, `CreatedAt`/`ModifiedAt`/`DeletedAt` auf den UTC-Tag gekürzt (`IAnonymous.TimestampPrecision`, `record.Truncate(time)` für eigene Zeitstempel). Siehe [Audit](../modules/auditing.md#anonyme-datensatze).
- OData: `services.AddODataChildFilter<TalkItem, Talk>(i => i.Talk)` lässt Kind-Zeilen den Zeilenfiltern ihres Elternteils folgen (sichtbar, wenn `ODataEntityAccess.VisibleAsync<Talk>` das Elternteil enthält; Unterabfrage auf den Fremdschlüssel), statt eines eigenen Filters, der den des Elternteils wiederholt. Siehe [OData](../web/odata.md#kind-zeilen-folgen-ihrem-elternteil).
- Blazor: kleine Diagramme ohne das Reporting-Modul in `Coworkee.Client.Blazor.Components.Charts`: `CoworkeeBarChart` (horizontal oder `Vertical`, Werte, Farben, `ShowPercent`, `Max`), `CoworkeeDonut` (Segmente, Label in der Mitte, Legende) und `CoworkeeSparkline`; reines HTML/SVG in den Theme-Farben (Dark Mode), Texte für Screenreader lesbar. Siehe [Kleine Diagramme](../ui/charts.md).
- iCalendar-Dateien: `IcsCalendar`/`IcsEvent`/`IcsTime` in `Coworkee.Application.Calendar` (ganztägig, UTC- oder `TZID`-Zeiten, Ort, URL, Status, Kategorien, Organisator, Teilnehmende; Maskierung nach RFC 5545 und UTF-8-sicherer Umbruch nach 75 Oktetts) und `Results.Ics(calendar, fileName?)` in `Coworkee.AspNetCore.Http` (`text/calendar; charset=utf-8`). Siehe [Kalender-Feeds](../web/calendar-feeds.md) für Abo-Adressen mit Token und Caching-Header.
- Berichte: eigene Datenquellen. `services.AddReportSource<HeadcountRow>("HeadcountByMonth", "Mitarbeitende pro Monat", permission, async (context, ct) => rows)` registriert Zeilen eines einfachen Typs (ein `IQueryable` der Datenbank oder eine Liste, im Speicher aggregiert), die Berichte nach den Entitätsmengen listen (`ReportSourceDto.Computed`, Summen-Symbol im Designer) und wie eine Menge aggregieren: OData-Filter gegen den Zeilentyp geparst, Gruppierung mit Datums-Buckets, alle Funktionen; `ReportSourceContext` liefert die Dienste der Anfrage und den Zeitraum aus dem Filter des Widgets (`DateFrom`/`DateTo`). Tabellen lesen ihre Zeilen über `POST /api/v1/reports/rows` (`IReportsApi.RowsAsync`, neues Interface-Mitglied); Datentabellen-Widget und Facetten gibt es dafür nicht, Drill-down nur, wenn `ReportingOptions.DrillDown` eine Seite nennt. Siehe [Berichte](../modules/reporting.md#eigene-datenquellen).
- AirWorks (`@coworkee/airworks`): Berichtsansicht und Designer können berechnete Berichtsquellen: Tabellen darauf lesen `POST /api/v1/reports/rows`, Datentabellen lassen sie aus (der Designer bietet dort nur Entitätsmengen an), die Quellenauswahl markiert sie mit ∑, der Zeitraum eines reinen Datumsfelds filtert nach Tagen. `@coworkee/client` hat `ReportSourceDto.computed`, `ReportRowsRequest` und `ReportRowsResult`.
- Social: Emoji-Reaktionen. `AddCoworkeeSocial(s => s.Reactions<Product>("Products").CommentReactions())`, Berechtigungen `Social.Reactions.View`/`.Create`, `GET/POST /api/v1/reactions/{entityType}/{entityId}` (umschalten mit `{ "emoji" }`), Realtime-Topic `reactions:{entityType}:{entityId}`, Komponente `<CoworkeeReactions EntityType="Products" EntityId="id" />` (Anzahl, eigene gefüllt, beim Überfahren, wer reagiert hat, Auswahl aus `SocialReactions.Defaults`); mit `CommentReactions()` bekommt jeder Kommentar von `CoworkeeComments` dieselbe Zeile (`CommentDto.Reactions`, `CommentThreadDto.ShowReactions/CanReact`). Export und Löschung personenbezogener Daten umfassen Reaktionen. `ISocialApi` hat `GetReactionsAsync`/`ToggleReactionAsync`. Siehe [Kommentare, Tags, Bewertungen und Reaktionen](../modules/social.md#reaktionen).
- Workflows: `WorkflowEngine.LoadAsync` findet eine Entität, die die aktuelle Unit of Work hinzugefügt und noch nicht gespeichert hat, im Change Tracker; so legt ein Command einen Datensatz an und führt seinen ersten Übergang in einem `SaveChanges` aus (kein vorzeitiges Speichern; ein abgelehnter Übergang speichert nichts). Siehe [Workflows](../modules/workflows.md).
- Hintergrundjobs: `TenantJobRunner.ForEachTenantAsync((services, tenantId, ct) => ..., ct)` führt Arbeit einmal pro aktiver Organisation als deren System und in einem eigenen Scope aus, protokolliert und liefert fehlgeschlagene Organisationen und macht mit den anderen weiter; `ForTenantsAsync(ids, ...)` für die Organisationen, die eine Abfrage gefunden hat. `ITenantDirectory.GetActiveTenantIdsAsync`. Der Job `workflow-deadlines` nutzt ihn (ein Fehler in einer Organisation stoppt den Lauf nicht mehr). Siehe [Hintergrundjobs](../modules/background-jobs.md).
- Client: `ClientUser.From(principal)` (`IsAuthenticated`, `UserId`, `TenantId`, `Email`, `DisplayName`) und das scoped `CurrentUserInfo` (`GetAsync()`, `Changed`), registriert von `AddCoworkeeClient`; die Komponenten der Bibliothek nutzen es statt `sub` selbst zu parsen, und der Client-Principal trägt den Claim `tenant_id`. Siehe [Client](../ui/client.md#aktueller-benutzer).
- Berechtigungen: berechnete Berechtigungen vergeben eine definierte Berechtigung aus Daten (`services.AddComputedPermission(HrPermissions.LeadsPeople, (c, ct) => db.Employees.AnyAsync(e => e.LeaderUserId == c.UserId, ct))` oder `IComputedPermission`), einmal pro Request und Benutzer nach den Rollenrechten geprüft; sie zählen für `[RequiresPermission]`, `IPermissionChecker`, OData, MCP und die Berechtigungsliste des Clients (Navigation, `PermissionGate`, Policies). `CoworkeeNavItem(..., Visible: sp => ...)` blendet einen Eintrag über einen Callback im Client aus. Siehe [Berechtigungen](../security/permissions.md#berechnete-berechtigungen).
- `ODataPicker`/`OptionalODataPicker`: `TextProperty="FirstName,LastName"` zeigt mehrere Eigenschaften mit Leerzeichen verbunden, fragt sie per `$select` ab, sortiert nach ihnen und findet eine Zeile, wenn jedes Wort der Suche in einer davon vorkommt; mit einer Eigenschaft trifft eine Suche aus mehreren Wörtern jetzt auch, wenn die Wörter nicht nebeneinander stehen. Siehe [Datentabellen](../ui/data-table.md#bearbeitungsdialoge).
- `ResourceCalendar`: `CalendarResource.WorkDays` ersetzt die Arbeitstage für eine Zeile (Teilzeit), und weitere Attribute (`id`, `data-testid`, ...) landen auf dem Wurzelelement. Siehe [Ressourcenkalender](../ui/resource-calendar.md).
- Workflows: `EntityWorkflow<T>.Include(e => e.Employee)` lädt eine Navigation mit der Entität, sodass `Describe`, Guards und Aktionen sie nutzen können (`Describe(l => $"Urlaub von {l.Employee.Name}")`). Siehe [Workflows](../modules/workflows.md).
- OData-Sets: `AddODataEntity<T>(set, permission, o => o.Hide(...).HideUnless(e => e.Salary, permission))` zeigt eine Eigenschaft nur Benutzern mit der Berechtigung; Listen, Einzelabrufe, `$filter`/`$orderby`/`$select`/`$expand`, Facetten, Exporte, Berichte, die globale Suche, die Daten-Tools des Assistenten, die Entity-Historie und Webhooks halten sich daran. `ODataEntityRegistration.ProtectedProperties`, `ODataEntityAccess.DeniedPropertiesAsync`. Siehe [OData](../web/odata.md#eigenschaften-hinter-einer-berechtigung).
- `ISystemDispatcher.SendAsync(request, permissions, ct)` führt einen Request als System in der Organisation des Aufrufers aus, mit genau den genannten Berechtigungen und in einem eigenen Scope (Audit: *system*); darunter `CurrentUserScope.BeginSystem(tenantId, permissions)` und `SystemActor`. `AnonymousCurrentUser` und `TestCurrentUser` reichen jetzt `ClientId`/`ClientPermissions` des Umgebungs-Benutzers weiter. Siehe [Berechtigungen](../security/permissions.md#als-system-handeln).
- `CoworkeeDataTable`: `RowHref` (`Func<T, string?>`) und `OnRowClick` (`EventCallback<T>`) öffnen eine Zeile per Klick (nicht auf ihre Buttons oder Checkbox) oder über ihren Öffnen-Button in der Aktionsspalte (Tastatur, echter Link bei `RowHref`). Siehe [Datentabellen](../ui/data-table.md#zeilen-links).
- `ResourceCalendar` (Blazor): Ressourcen über Tagen mit Balken, halben Tagen, Spuren, Feiertagen und Ziehen zur Tagesauswahl. Siehe [Ressourcenkalender](../ui/resource-calendar.md).
- Workflows: `ApprovalStep.UsersFrom(context => ...)` ermittelt Genehmigende beim Start der Genehmigung aus der Entität, etwa die Führungskraft der antragstellenden Person.

### Korrekturen

- Eine gespeicherte geheime Einstellung, die der aktuelle Data-Protection-Schlüsselring nicht entschlüsseln kann (etwa nach einem Wechsel des Schlüsselrings), gilt mit einer Warnung im Log als nicht gesetzt, statt jedes Lesen der Einstellungen scheitern zu lassen (`/api/v1/ai/status` antwortete auf jeder Seite mit 500). Das Secret einfach neu speichern. `SettingProtector` bekommt einen `ILogger<SettingProtector>`.

## 0.0.1.34 (2026-10-18)

### Breaking Changes

- **Migration nötig**: Passkeys liegen in der neuen Tabelle `cw.UserPasskeys` (Schema-Version 3 von ASP.NET Core Identity: Schlüssel `CredentialId`, `Data` als JSON, Cascade von `cw.Users`). Eigene `ICoworkeeApi`-Implementierungen ergänzen `ResetUserPasskeysAsync`.
- **Migration nötig** in Apps, die das neue Modul `Coworkee.Retention` aufnehmen: die Tabelle `cw.RetentionRuns`. Apps ohne das Modul brauchen nichts.
- `SettingWriter` und `SettingProtector` aus `Coworkee.Settings` sind jetzt öffentlich (für Module, die eigene Einstellungen schreiben).

### Neu

- Passkeys (WebAuthn) am Auth-Server: *Mit Passkey anmelden* und das Autofill des Browsers auf der Anmeldeseite, die Kontoseite *Passkeys* zum Hinzufügen (höchstens 20), Umbenennen und Entfernen, *Passkeys (n)* im Sicherheitsreiter des Profils, *Passkeys: n* mit *Alle entfernen* im Anmeldebereich der Benutzerverwaltung (`POST /api/v1/identity/users/{id}/passkeys/reset`), `PasskeyCount` in `ProfileDto` und `UserDetailDto`, Passkeys im Export der persönlichen Daten. Eine Anmeldung per Passkey überspringt die Bestätigung in zwei Schritten. Die Einstellung `Account.Passkeys.Enabled` (Standard an) und der Login-Modus *External* schalten sie ab; `Coworkee:Auth:Passkeys` bindet `IdentityPasskeyOptions` (`ServerDomain` hinter einem Proxy ohne Forwarded Headers). Siehe [Passkeys](../security/passkeys.md).
- Der Audit-Trail schreibt binäre Schlüssel als base64url in `EntityId` statt `System.Byte[]`.
- `Coworkee.Retention`: Tage pro Datenart (Audit-Trail, Snapshots, verarbeitete Outbox und Inbox, weich gelöschte Datensätze, KI-Werkzeugaufrufe und Unterhaltungen, Webhook-Zustellungen, Mail-Log, Benachrichtigungen, Import- und Export-Jobs, gelöschte Dateien mit ihren Blobs, Backups, OpenIddict-Tokens), der nächtliche Job `coworkee-retention` (`Coworkee:Retention:Cron`, Standard `41 2 * * *`), die Admin-Seite *Aufbewahrung* (`/admin/retention`, Permission `Retention.Manage`, nur in der Systemorganisation) mit Live-Zählung und *Jetzt löschen*, Endpoints `/api/v1/retention` und ein Abschnitt im Systemstatus. Jede Datenart, die bisher für immer blieb, bleibt so, bis jemand Tage einstellt; nur das Webhook-Protokoll behält seine 30 Tage. Module und Apps melden eigene Datenarten mit `IRetentionTarget` und `services.AddRetentionTarget<T>()` an; `ExecuteDeleteInBatchesAsync` löscht in Batches zu 1000. Template-, CLI- und Studio-Option `retention` (an); neue Apps behalten verarbeitete Nachrichten und Tokens 14 Tage, Import- und Export-Jobs 30. Siehe [Aufbewahrung](../modules/retention.md).
- Webhooks: `WebhookOptions.LogRetentionDays` ist der Standard von `Retention.webhook-deliveries.Days`; mit dem Retention-Modul tut die alte tägliche Bereinigung des Webhook-Protokolls nichts.
- `CoworkeeMigrationsOptions.AfterSeed` führt die eigenen Datenschritte der App nach Migration und Seed aus, bevor Keycloak abgeglichen wird.

## 0.0.1.33 (2026-10-17)

### Breaking Changes

- **Migration nötig**: ein gefilterter eindeutiger Index `IX_Themes_Name` auf `cw.Themes` (eingebaute Themes, `TenantId` null) und die Spalte `cw.ChatAttachments.ThumbnailKey`. Der Index verhindert, dass zwei App-Instanzen die eingebauten Themes auf SQL Server und SQLite doppelt anlegen (Postgres lehnte das schon ab); der Seed räumt solche Doppel nicht mehr auf. Meldet die Migration einen doppelten Schlüssel, lösch zuerst die überzählige eingebaute Zeile.
- **Wiederherstellen aus dem Verlauf prüft seine Vorschau**: `EntityHistoryPreviewDto.Version` und `EntityHistoryRestoreRequest.Version` sind neu; `POST /api/v1/history/{set}/{id}/restore` antwortet `409`, wenn die Version fehlt oder sich der Datensatz seit der Vorschau geändert hat. Verlaufsdialog, Rückgängig im Audit-Log und das AirWorks-Datensatzfenster zeigen dann die neue Vorschau. Eigene `IEntityHistoryApi`-Implementierungen und direkte API-Aufrufe geben die Version weiter; OpenAPI-Snapshots und SDKs neu erzeugen. Siehe [Auditing](../modules/auditing.md#verlauf-eines-datensatzes-und-wiederherstellen).
- **`Coworkee.Chat` hängt von `Coworkee.BackgroundJobs` ab** und bringt SkiaSharp (MIT) mit seinen nativen Linux-Bibliotheken für die Vorschaubilder.

### Neu

- `coworkee update` fügt einzelne Zeilen selbst ein (Regelart `insertions` in `upgrade-rules.json`: nach der ersten Zeile, die zu einem Muster passt, mit deren Einrückung, übersprungen, wo die Zeile schon steht; `--dry-run` listet sie nur). Der Schritt von 0.0.1.32 (`builder.ConfigureContainer(new DefaultServiceProviderFactory());` in `src/*.Migrations/Program.cs`) passiert jetzt automatisch.
- Neue Apps haben eine `AGENTS.md` mit den Regeln für Coding-Agenten (Aufbau, Pflichtmuster, Fallstricke, Migrationen, Tests, CLI und MCP) und eine `CLAUDE.md`, die sie einbindet. Bestehende Apps übernehmen sie aus einer neuen App mit denselben Optionen.
- AirWorks: Der Theme- und der Mail-Vorlagen-Editor der Verwaltung sind die Seiten der Web-App in einem Fenster, wenn die BFF die Web-App kennt (`embedOr`), die TypeScript-Editoren bleiben der Ersatz; *Workflow-Designer* öffnet Elsa Studio in einem Browser-Tab (`Workflows.Elsa.Manage`); das Datensatzfenster hat *In der Web-App öffnen* (die Seite des Treffers der globalen Suche). Neuer Textschlüssel `Open in the web app`.
- `Coworkee:Auth:FrameAncestors`: Origins, die die Kontoseiten des Auth-Servers einrahmen dürfen (Standard: keine), damit ein AirWorks-Fenster die Anmeldeseite einer eingebetteten Webseite zeigen kann. Nur auf derselben Site; siehe [AirWorks](../web/airworks.md#seiten-der-web-app-embedapp).
- `app.UseCoworkeeSecurityHeaders()` (`Coworkee.Bff`) schickt eine Content-Security-Policy für den Blazor-WebAssembly-Client (frame-ancestors aus `Coworkee:Bff:FrameAncestors`, MudEx-Dateivorschauen aus blob- und data-URLs, Hot Reload in Development), `nosniff` und eine Referrer-Policy; weitere Quellen pro Direktive oder eine eigene Policy über `Coworkee:Bff:SecurityHeaders`. Der Web-Host der Vorlage nutzt es; bestehende Apps ergänzen es vor `UseStaticFiles` und entfernen eine selbst geschriebene Policy. Apps mit der Cloud-Auswahl des Files-Moduls ergänzen deren Hosts. Siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app).
- `Coworkee:Bff:MaxRequestBodySize` begrenzt, was der Web-Host an die API weiterleitet; ohne den Wert haben seine weitergeleiteten Routen keine Grenze und die API prüft ihre eigene. Ein selbst geschriebenes `ConfigureKestrel(k => k.Limits.MaxRequestBodySize = ...)` im Web- oder AirWorks-Host ist unnötig und kann weg.
- `builder.AddCoworkeeMigrations<TDbContext>(...)` und `host.RunCoworkeeMigrationsAsync()` (`Coworkee.Identity.Setup`) sind der Migrations-Host: migrieren mit Wiederholungen (`Migrations:Attempts`), die Entwicklungsbenutzer oder den ersten Administrator eines Deployments seeden, die Entwicklungsbenutzer im Stand halten, Keycloak abgleichen, dazu die Container-Korrektur von 0.0.1.32. Die Vorlage nutzt es; bestehende Apps ersetzen damit ihre selbst geschriebene `src/*.Migrations/Program.cs`, damit spätere Korrekturen mit dem Paket kommen (`coworkee update` weist darauf hin). Siehe [Migrationen und Seed](../fundamentals/persistence.md#migrationen-und-seed).
- Chat-Bilder bekommen ein kleines WebP, das der Server erzeugt (höchstens 480 px, aufrecht gedreht, `GET /api/v1/chat/attachments/{id}/thumbnail`, `ChatAttachmentDto.HasThumbnail`); die Nachrichtenliste zeigt es, ein Klick öffnet die ganze Datei.
- Jede Chat-Datei öffnet sich im MudEx-Datei-Viewer (`MudExFileDisplay`), auch ein Upload vor dem Senden. Die Regel für eigene Seiten steht unter [Dateien](../modules/files.md#dateien-anzeigen).
- Die Policy von `UseCoworkeeSecurityHeaders` erlaubt die CDNs, von denen der Datei-Viewer seine Viewer lädt (`Coworkee:Bff:SecurityHeaders:FileViewerCdns`: jsDelivr, esm.sh, unpkg), in `script-src`, `style-src` und `connect-src`, damit Word, Excel, Karten und die anderen Viewer ohne weiteres Zutun gehen; leere die Liste für eine Policy ohne Fremd-Skript. Siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app).
- In einen Chat hochgeladene, aber nie gesendete Dateien werden nach `Coworkee:Chat:UnsentAttachmentLifetime` gelöscht (Standard 24 Stunden, ein stündlicher Job).

### Korrekturen

- Die SDK-Seite beschrieb ein `sdk/openapi.json` mit Snapshot-Test und einen Client in `sdk/typescript`, die das Template nie hatte; sie zeigt beides jetzt als Rezept für Apps, die es brauchen.
- `npm run build` von `@coworkee/client` und `@coworkee/airworks` leert zuerst `dist`, damit Pakete keine Dateien entfernter Quellen mehr mitnehmen.
- Die eingebauten Themes Coworkee, Forest und Sunset erreichen WCAG AA beim Button-Text im hellen Modus (etwas dunklere Primär- oder Sekundärfarbe); der Kontrasttest prüft jedes eingebaute Theme.
- Der Datei-Viewer gibt eine private Datei nie an den Online-Office-Viewer von Microsoft.
- Dateien, die der Web-Host weiterleitet, behalten ihre eigene Sandbox-Policy: `UseCoworkeeSecurityHeaders` setzt die App-Policy nur bei Antworten ohne eigene (vorher trugen weitergeleitete Dateien beide).
- Die Inhalts-Endpunkte von Dateien, öffentlichen Dateien, Chat-Dateien und Vorschaubildern beantworten `HEAD`, das der Bild-Viewer zuerst schickt (bisher 405).


## 0.0.1.32 (2026-10-17)

### Korrekturen

- Die Migrationen eines lokalen Laufs stürzten seit 0.0.1.31 beim Start ab: Sie laufen als Development, und dessen Prüfung der Dienste scheitert an den MVC-Diensten von OData in einem Host ohne Web-Umgebung. Die Vorlage baut den Container der Migrationen mit den Produktions-Standards; bestehende Apps ergänzen `builder.ConfigureContainer(new DefaultServiceProviderFactory());` nach `Host.CreateApplicationBuilder(args)` in `src/*.Migrations/Program.cs` (`coworkee update` weist darauf hin).

## 0.0.1.31 (2026-10-17)

### Breaking Changes

- **Migration nötig** (Apps mit Chat): Direkt- und Gruppenchats bringen die Tabellen `cw.ChatConversations`, `cw.ChatMembers`, `cw.ChatReactions`, `cw.ChatAttachments` und neue Spalten von `cw.ChatMessages`. Frühere Direktnachrichten wandern beim nächsten Start in Unterhaltungen; Gelesenes bleibt gelesen.
- **`Coworkee.Chat` hängt von `Coworkee.Storage` ab** (Anhänge) und referenziert `Coworkee.Notifications` (Benachrichtigungen bei Erwähnungen, wenn das Modul da ist).
- **Chat-Verträge**: `ChatMessageDto.ToUserId` ist nullable (leer in Gruppen), das DTO hat neue Eigenschaften (`ConversationId`, `Html`, `Source`, `EditedAt`, `Deleted`, `ReplyTo`, `Reactions`, `Attachments`, `HasEntityMentions`); `ChatReadDto` hat `ConversationId`. `IChatApi` hat die Mitglieder für Unterhaltungen dazubekommen; eigene Implementierungen ergänzen sie. Neue Endpunkte unter `/api/v1/chat/chats`, `/messages` und `/attachments`: OpenAPI-Snapshots und SDKs neu erzeugen. Die Klartext-Endpunkte pro Person bleiben.
- **`UserAvatar` öffnet ein Menü mit *Chat* und *Profil*** für andere Personen, wenn der Benutzer chatten darf (`OfferChat`, Standard `true`); setze `OfferChat="false"`, wo der Avatar in etwas sitzt, das auf Klicks reagiert. Neue Bibliotheksseite `person` unter `/people/{id}`.

### Neu

- Acht weitere eingebaute Themes, jeweils mit heller und dunkler Palette, eigener Schrift, Radius und Optionen: Octo, Code, Arctic, Vampire, Solar, Atom, Paper und Aubergine (CLI/Spec `theme`, Template, Studio-Galerie). Ihr Text erfüllt den Kontrast nach WCAG AA. Siehe [Theming](../modules/theming.md#eingebaute-themes).
- Das Setup-Token ist bei einem lokalen Lauf leicht zu finden: Der AppHost gibt allen Diensten dasselbe Token und zeigt es, solange das System nicht eingerichtet ist, in seiner Konsole (`coworkee run`), im Log der API und im Aspire-Dashboard (Link *Setup* mit Token an der Web-Ressource, Eigenschaft *Setup token* an der API). Coworkee Studio zeigt es mit Kopier-Knopf in der Lauf-Karte und unter *Meine Apps*; `coworkee deploy` nennt `<APP>_SETUP_TOKEN`, wenn kein Administrator gesetzt ist. `/setup?token=...` füllt das Token ein. Siehe [Setup-Assistent oder Seed](../security/authentication.md#setup-assistent-oder-seed).
- `@coworkee/airworks`: *Eingang* (`coworkee.inbox`, Genehmigungen und Benachrichtigungen) ersetzt `notificationsApp`; *Datensätze* mit einem Datensatzfenster (`coworkee.record`: Felder, Verlauf mit Rückgängig und Wiederherstellen, Workflow); das Profil ist der erste Tab der *Einstellungen* (`profileApp` entfällt, `renderProfile` bleibt); die API-Dokumentation liegt in der Administration (*Überwachung*). Apps, die `notificationsApp`, `profileApp` oder `apiDocsApp` einzeln registriert haben, nehmen `defaultApps` oder die neuen Namen.
- Seiten der Web-App in AirWorks-Fenstern: `embedApp`, `openWebPage`; `CoworkeeLayout` zeigt mit `?embed=1` nur die Seite. `BffOptions.WebAppUrl` (als `appUrl` von `/bff/user`) und `BffOptions.FrameAncestors` (diese Origins dürfen die Seiten einrahmen; das `X-Frame-Options` des Antiforgery entfällt dann); `AddAirWorks` setzt beides unter Aspire.
- Badges auf den Kacheln von Eingang und Chat mit `setBadge` von AirWorks (AirWorks 0.5; ältere Versionen zeigen keine).
- Chat: Gruppenchats (Name, Personen hinzufügen und entfernen, austreten), formatierte Nachrichten mit dem Rich-Text-Editor (Enter sendet), `@`-Erwähnungen von Personen (Link auf die Person, Benachrichtigung für Mitglieder des Chats) und `#`-Erwähnungen von Datensätzen aus der globalen Suche (nur für Leser sichtbar, deren Suche sie findet, sonst *eingeschränkt*), Antworten, Emoji-Reaktionen, eigene Nachrichten bearbeiten und löschen, Dateien und Bilder per Button, Drag-and-drop oder Einfügen mit Upload-Fortschritt (nur für Mitglieder, Einstellung `Chat.MaxAttachmentMb`, Erweiterung `IChatAttachmentScanner`), Lesebestätigungen pro Leser, Tipp-Anzeige und Suche im Chat. Der Server bereinigt jede Nachricht. Siehe [Chat](../modules/chat.md).
- Mini-Chats: ein Dock unten rechts mit bis zu drei einklappbaren Chatfenstern (ungelesene Nachrichten im minimierten Zustand, *Im Chat öffnen*, pro Benutzer über ein Neuladen hinweg gemerkt, auf dem Handy bildschirmfüllend). Sie öffnen sich von der Chatseite, der Befehlspalette (**Chatten mit…**, `@name`), jedem Avatar, der Personenseite, der Snackbar einer neuen Nachricht und Erwähnungs-Benachrichtigungen. `ChatDock` öffnet sie aus eigenen Komponenten.
- `RichTextEditor` nimmt `Tools` (Werkzeugleiste) und `Placeholder`.

### Korrekturen

- Eine neue App zeigte lokal ihre Setup-Seite, statt mit den Entwicklungsbenutzern anzumelden: Das Migrationsprojekt hat kein Launch-Profil und lief als Production, also fiel `DemoSeed` weg. `AddMigrations` gibt den Migrationen eines lokalen Laufs die Umgebung des AppHosts mit (`DOTNET_ENVIRONMENT`).
- Die Setup-Seite eines bereits eingerichteten Systems führt zur App; ein offener Setup-Tab wechselt zur App, sobald er wieder den Fokus bekommt oder ein anderer Tab das Setup abschließt.
- Eingebaute Themes standen doppelt in der Liste, wenn Anfragen sie gleichzeitig anlegten (SQL Server und SQLite lassen im eindeutigen Index leere Mandanten mehrfach zu). Das Anlegen läuft pro Prozess nur einmal gleichzeitig und entfernt solche Kopien (die Kopie, die eine Organisation nutzt, bleibt).

## 0.0.1.30 (2026-10-16)

### Neu

- Das Audit-Log macht Änderungen von Entity-Sets mit `AddEntityHistory` rückgängig: pro Eintrag *Diese Änderung rückgängig machen*, *Stand vor dieser Änderung wiederherstellen*, *Datensatz wiederherstellen* (Soft Delete) und *Verlauf des Datensatzes öffnen*, über die Vorschau und das Wiederherstellen des Verlaufs. `EntityHistoryRestoreRequest` hat einen `Mode` (`After`, `Before`, `Undo`), die Vorschau markiert Felder, die ein späterer Eintrag geändert hat (`ChangedLater`), und `GET /api/v1/history` listet die lesbaren Sets. `IEntityHistoryApi` hat `GetSetsAsync` (eigene Implementierungen ergänzen es).

## 0.0.1.29 (2026-10-16)

### Neu

- Workflow-Zustand als Filter auf dem Server: Jede OData-Menge, deren Entität einen Workflow hat, bekommt die virtuellen Eigenschaften `WorkflowState` und `WorkflowAwaitsMe` für `$filter` und `$orderby` (eine nach Mandant gefilterte Unterabfrage oder die `MirrorTo`-Spalte) und eine Facette `WorkflowState` mit den Zuständen der Definition und *Wartet auf meine Genehmigung*; beide brauchen `Workflows.View`. `CoworkeeWorkflowColumn` für `CoworkeeDataTable` filtert, sortiert und gruppiert danach; `WorkflowState<T>.WithColor(...)` färbt einen Zustand. Ersetze `TemplateColumn` + `CoworkeeWorkflowActions` durch `<CoworkeeWorkflowColumn T="..." EntityType="..." />`.
- OData-Mengen können berechnete Eigenschaften anderer Module tragen (`IODataComputedPropertySource`, `ODataComputedProperty`): in `$filter`/`$orderby` gebunden, nie serialisiert, optional mit Facette. Die OData-Route konfiguriert jetzt die Bibliothek selbst statt Nextendeds `AddODataAuto`.

### Korrekturen

- `SyncDevelopmentUsersAsync()` läuft für die Migrationen eines lokalen Aspire-Laufs: Das Migrationsprojekt hat kein Startprofil und lief als Production, dort fand der Abgleich nie statt. `AddMigrations` setzt in lokalen Entwicklungsläufen `Coworkee:Identity:SyncDevelopmentUsers`; der Abgleich läuft in Development oder mit dieser Einstellung.
- `SyncDevelopmentUsersAsync()` gibt Seed-Benutzern auch die seitdem im Seed ergänzten Rollen und Seed-Rollen die ergänzten Berechtigungen (nur in Development, entfernt wird nichts); so bekommt eine früher eingerichtete Datenbank z. B. eine neue Rolle eines Demo-Benutzers und neue Workflow-Berechtigungen einer Demo-Rolle.

## 0.0.1.28 (2026-10-16)

### Breaking Changes

- **Migration nötig** (Apps mit Reporting): neue Tabelle `cw.DashboardReports`.
- **`IReportsApi`** hat `GetDashboardAsync` und `SetDashboardAsync` bekommen; eigene Implementierungen ergänzen sie. Neue Endpunkte unter `/api/v1/reports/dashboard`: OpenAPI-Snapshots und SDKs neu erzeugen.
- **`AddCommandPaletteEntitySet` und `CommandPaletteEntitySet<T>` sind entfernt**: Die Befehlspalette findet Datensätze über die neue globale Suche des Servers. Registriere das Set neben seinem OData-Set, z. B. `services.AddGlobalSearch<Product>(s => s.Fields(p => p.Name, p => p.Barcode).Page("/catalog/products"))` (`coworkee update` zeigt auf die alten Aufrufe).
- Neue Endpunkte `/api/v1/search`, `/api/v1/search/stream` und `/api/v1/search/providers`: OpenAPI-Snapshots und SDKs neu erzeugen.
- **`ICoworkeeApi`** hat `GetMailTemplateHistoryAsync` bekommen; eigene Implementierungen ergänzen es.
- **MudBlazor.Extensions 9.11.4 und MudExRichTextEditor 9.5.5**: Apps, die MudBlazor.Extensions selbst festlegen, gehen auf 9.11.4.

### Neu

- Ein Bericht als Dashboard: jeder Benutzer kann einen Bericht zu seinem Dashboard machen, Inhaber der neuen Berechtigung `Reports.Dashboard` zum Standard der Organisation; die Wahl des Benutzers gewinnt. `ReportDashboard` zeigt es live an und fällt auf das eigene Dashboard der App zurück. Die Dashboard-Seite des Templates nutzt es, führt *Dashboard* vor *Berichte* auf, und die Einrichtung mit Beispielen macht *Catalog overview* zum Dashboard der Organisation. Siehe [Ein Bericht als Dashboard](../modules/reporting.md#ein-bericht-als-dashboard).
- **Globale Suche**: eine Suche über Benutzer, Rollen, Gruppen, Dateien, Berichte, Chats und die eigenen Sets der App (`AddGlobalSearch<T>` für OData-Sets, `IGlobalSearchProvider` für alles andere, `AddGlobalSearchIndex` für einen Elasticsearch-Alias). Anfang vor Teil, `"exakt"`, Typfilter wie `users:max` und Ids; Bewertungen über Provider hinweg vergleichbar, ein Timeout pro Provider, dieselben Berechtigungen, Organisation und Zeilenregeln wie die OData-Listen. Die Befehlspalette zeigt die Treffer Gruppe für Gruppe, sobald sie da sind, `/search?q=` listet alle mit einem Filter pro Typ, `GET /api/v1/search/stream` streamt JSON-Zeilen durch das BFF, und das MCP-Tool `global_search` gibt sie an KI-Clients. Siehe [Globale Suche](../web/global-search.md).
- Die Dateiseite öffnet die Vorschau von `?file={id}`.
- Beispiele der Vorlage: Marken, Produkte und Dokumente sind in der globalen Suche.
- `coworkee module add` und `coworkee entity add` tragen erzeugte Entitäten mit Texteigenschaften in die globale Suche ein (`AddGlobalSearch<T>` mit diesen Feldern und der Listenseite).
- **Einstellung Rich-Text-Editor**: `Editors.RichTextEditor` (TipTap, der Standard, oder Quill) wählt den Editor für jeden Rich-Text-Editor der Bibliothek; `RichTextEditor` bringt dieselbe Wahl auf eigene Seiten. Mail-Platzhalter funktionieren in beiden als Erwähnungen. Siehe [Mailing](../modules/mailing.md#vorlage-bearbeiten).
- **Mail-Vorlageneditor**: Der Editor füllt das Fenster, ein Vorschau-Panel folgt jeder Änderung (Desktop- oder Telefonbreite, helles oder dunkles Mailprogramm, Zeile im Posteingang), Versionsverlauf mit Zeilenvergleich und Wiederherstellen (`GET /api/v1/mail/templates/{name}/{culture}/history`), Schutz vor dem Verlassen mit ungespeicherten Änderungen, Sprach-Chips neben dem Titel und eine durchsuchbare Platzhalterliste.
- **Workflow-Designer**: `Coworkee.Workflows.Elsa.Studio` hostet Elsa Studio als eigene App, die sich am Auth-Server anmeldet (Berechtigung `Workflows.Elsa.Manage`) und mit der Elsa-API der API arbeitet; `app.AddElsaStudio<T>()` (oder `AddProjects()` für `*_ElsaStudio`) verdrahtet Client, API-Adresse und den Link zum Designer, `coworkee deploy --without elsastudio` lässt ihn weg. Template-Option `elsaStudio` (`--elsa-studio`). Siehe [Elsa Studio](../modules/workflows-elsa.md#elsa-studio).

### Korrekturen

- Dialoge und Seitenleisten der Bibliothek (Import-Assistent, Kampagnen-Assistent, Theme, Logo, Code-Editor, API-Schlüssel, Workflow-Kommentar) tragen die Startklasse von MudBlazor.Extensions und erscheinen damit erst an ihrer endgültigen Position, statt zuerst kurz in der Mitte aufzublitzen. Eigene Dialoge, die du mit `ShowExAsync` oder `ShowSideSheetAsync` öffnest, setzen `Class="@MudExCss.Classes.Dialog.Initial"` an ihrem `MudDialog`.
- Der Eingang für Genehmigungen zeigt Titel, Details und Frist einer Genehmigung in eigenen Zeilen.
- Apps mit `Coworkee.Workflows.Elsa` behalten die Eigenschaftsnamen ihrer Validierungsfehler (`Brand.Name`); die Elsa-API (FastEndpoints) hatte FluentValidation für jeden Validator auf camelCase umgestellt (`brand.Name`).
- Die Endpunkte von Elsa (`/api/elsa/...`) landen nicht mehr im OpenAPI-Dokument der App: OpenAPI-Snapshots und SDKs von Apps mit `Coworkee.Workflows.Elsa` neu erzeugen.


## 0.0.1.27 (2026-10-16)

### Korrekturen

- Links auf Adressen des Servers (z. B. *Anmelden* am Ende der Einrichtung, `/bff/login`) laden wieder vom Server; seit die Seiten der Bibliothek eine Sammelroute haben, zeigte die App dafür *Not found.*. In Apps ist nichts zu ändern.

## 0.0.1.26 (2026-10-16)

### Breaking Changes

- **`ICoworkeeApi`** hat `GetSystemStatusAsync` dazubekommen; eigene Implementierungen ergänzen es.
- **Seiten der Bibliothek unter eigenem Präfix**: die Admin-Seiten der Bibliothek liegen jetzt unter `/cw/admin/...` statt `/admin/...` (`CoworkeeClientOptions.PagePrefix`, `""` behält die alten Adressen); alte Adressen leiten weiter. Die Seiten der Bibliothek haben keine `@page`-Routen mehr, eine Sammelseite (`/{*Path}`) zeigt sie: eine App mit eigener Sammelseite bekommt eine mehrdeutige Route. Apps ersetzen oder schalten Seiten per Schlüssel ab (`options.Pages`), siehe [Komponenten ersetzen](../ui/customizing.md#seiten-der-bibliothek).
- **Deployments nehmen die Tools des App-Hosts mit**: Ein veröffentlichter App-Host deployt jetzt auch Keycloak, Grafana, WebDataStudio, LibreTranslate und AspireUI. Apps aus einem älteren Template übernehmen drei Dinge aus einem neuen: in `Migrations/Program.cs` den Seed aus `InitialAdmin.From(configuration)` (mit `DemoSeed.ConfigureDeployment`) und `ReconcileKeycloakRealmAsync()`, in `ServiceDefaults/Extensions.cs` den Grafana-Exporter pro Signal mit `GRAFANA_OTLP_PROTOCOL` und in `AppHost.cs` `app.Deploys(...)` für Ollama und `aspireUi.WithCoworkee(app)` für AspireUI. `KeycloakRealm` liegt jetzt in `Coworkee.Contracts.Identity`.
- **Migration nötig**: neue Tabellen `cw.PushSubscriptions` (Notifications), `cw.DataTransferJobs` und `cw.ImportProfiles` (OData, also jede App). Workflows und Webhooks bringen eigene Tabellen mit, wenn eine App sie aufnimmt.
- **`ICoworkeeApi`** hat `AddMailTemplateLanguageAsync`, `GetPushSettingsAsync`, `SavePushSubscriptionAsync` und `DeletePushSubscriptionAsync` dazubekommen; eigene Implementierungen ergänzen sie.
- **`Notification`** erbt jetzt von `AggregateRoot` (sie löst `NotificationCreated` aus, solange Push eingerichtet ist). Das Schema ändert sich dadurch nicht.
- **`IODataClient.ExportAsync` und `ImportAsync` entfernt**: Nutze `IDataTransferApi` (Export der aktuellen Ansicht in drei Formaten, der Import-Assistent). Eigene `IODataClient`-Fakes streichen die beiden Methoden.
- **`ODataImportRegistration`** hat `Create`, `Update` und `Delete` statt `Send`; `AddODataImport` nimmt für Ändern und Rückgängig `(Guid? id, row) => command` und optional einen Lösch-Command.
- **`CoworkeeODataModule` hängt von `CoworkeeBackgroundJobsModule` ab**: Importe und große Exporte laufen als Jobs. Apps aus dem Template haben es bereits (Mailing); Test-Hosts setzen `Coworkee:Jobs:ConnectionStringName` und legen ihre Tabellen vor `UseCoworkee()` an.
- Der *Import*-Button von `CoworkeeDataTable` öffnet den Import-Assistenten, statt sofort eine Excel-Datei hochzuladen; Excel-, CSV- und JSON-Exporte von OData-Sets kommen mit den sichtbaren Spalten vom Server.
- Smartphone-Layout: Apps ergänzen `viewport-fit=cover` im Viewport-Tag von `App.razor` (`coworkee update` erledigt das).
- Neue Endpunkte (Push, Sprachen von Mail-Vorlagen, Import und Export, Verlauf, Workflows, Webhooks): OpenAPI-Snapshots und SDKs neu erzeugen.

`coworkee update` kennt all das (Upgrade-Regeln von 0.0.1.26).

### Neu

- Template-Beispiele: die Befehlspalette bietet *Neues Produkt* (öffnet den Dialog über `/catalog/products?new=true`) und findet Produkte nach Name oder Barcode.
- **Webhooks: Secret erneuern**: ein neues Geheimnis, einmal angezeigt; das alte signiert für `Coworkee:Webhooks:SecretGracePeriod` (24 h) mit, siehe [Webhooks](../modules/webhooks.md). Zwei neue Spalten in `cw.WebhookSubscriptions` (Apps mit Webhooks brauchen eine Migration).
- **Workflow-Chips in Tabellen** laden die Zustände einer Seite in einer Anfrage (`POST /api/v1/workflows/{entityType}/states`, `IWorkflowApi.GetStatesAsync`) statt einer pro Zeile; eigene `IWorkflowApi`-Implementierungen ergänzen die Methode.
- **Schieberegler in Spaltenfiltern**: *zwischen* auf Zahlen- und Datumsspalten regelt zwischen kleinstem und größtem Wert, den der Server meldet; eine Spalte mit Datums- oder Zahlenbereich-Facette (etwa das Bestelldatum der Demo) zeigt deren Histogramm und Regler statt einer Checkbox pro Bucket.
- **Systemstatus**-Seite für die Systemorganisation (`/cw/admin/system-status`): Versionen, Datenbank und ausstehende Migrationen, Outbox, Hintergrundjobs mit den letzten Fehlern, Mail, Echtzeit, Redis, Dateien, Übersetzung und KI; Module und Apps steuern Karten über `ISystemStatusContributor` bei, siehe [Admin-Oberfläche](../features/blazor-ui.md#systemstatus).
- **Workflows und Genehmigungen** (`Coworkee.Workflows`, optional): Zustände und abgesicherte Übergänge pro Entitätstyp, Genehmigungen durch Rollen oder Benutzer mit Frist, Erinnerung und Eskalation, eine Historie, die Komponenten `CoworkeeWorkflow`, `CoworkeeWorkflowActions` und `CoworkeeWorkflowTimeline` und die Seite *Genehmigungen*, siehe [Workflows und Genehmigungen](../modules/workflows.md).
- **Elsa-Workflows** (`Coworkee.Workflows.Elsa`, optional): Elsa Workflows 3 in der API mit Coworkee-Aktivitäten und -Triggern, siehe [Elsa-Workflows](../modules/workflows-elsa.md).
- **Webhooks** (`Coworkee.Webhooks`, optional): Endpunkte pro Organisation bekommen signierte Ereignisse (im Stil von Standard Webhooks) zu Änderungen freigeschalteter Entity-Sets, Workflow-Übergängen und eigenen Ereignissen der App, beschränkt auf das, was der Besitzer des Endpunkts lesen darf; Wiederholungen mit Backoff, Abschalten nach wiederholten Fehlern, Zustellprotokoll, Testereignisse und erneute Zustellung unter `/admin/webhooks`, Schutz vor SSRF. Siehe [Webhooks](../modules/webhooks.md).
- **Import-Assistent** pro Entity-Set: CSV, Excel und JSON, erkannte Kodierung, Trennzeichen und Kopfzeile, Spaltenzuordnung mit Vorschlägen und gespeicherten Zuordnungen, Umwandlung in der Sprache der Datei, Vorschau mit der Validierung der Commands, Anlegen, Ändern per Schlüssel oder beides, Probelauf, Hintergrundjob mit Live-Fortschritt, Datei der fehlerhaften Zeilen und Rückgängig für den letzten Import, siehe [Import und Export](../web/import-export.md). **Admin-Seite** *Import und Export* (`/admin/data-transfer`, Berechtigung `DataTransfer.Use`; gib sie den Rollen, die sie sehen sollen). **Exporte** der aktuellen Ansicht als Excel, CSV oder JSON (`format`, `columns`); mehr als `Coworkee:OData:BackgroundExportRows` Zeilen (10 000) laufen als Job mit Download-Hinweis.
- **Verlauf eines Datensatzes und Wiederherstellen** (`AddEntityHistory`, `History="true"` an `CoworkeeDataTable`, `CoworkeeEntityHistory`): Zeitleiste mit Wort-Diff, Wiederherstellen eines Stands oder eines einzelnen Felds mit Vorschau, gelöschte Datensätze von `ISoftDelete`-Sets kommen zurück, siehe [Audit](../modules/auditing.md#verlauf-eines-datensatzes-und-wiederherstellen).
- **Befehlspalette** (Strg+K): Seiten, Datensätze, Aktionen und der Assistent als Rückfall, erweiterbar mit `AddCommandPaletteProvider`, siehe [Befehlspalette](../ui/command-palette.md).
- **Smartphone-Layout** der Blazor-Shell und der Anmeldeseiten: Überlaufmenü in der App-Leiste, Navigation als Overlay, Bearbeitungsblätter im Vollbild, Facetten-Menüs als Sheets von unten, fixierte Zeilenaktionen, 44-px-Touchziele und Safe Areas, siehe [Smartphones, installierbare App und Push](../ui/phones-and-pwa.md).
- **Installierbare App**: `<Coworkee.Bff.Pwa.CoworkeePwa />` im Head von `App.razor` verlinkt das Web-Manifest in den Farben des Themes; `Coworkee.Bff` liefert Manifest, Service Worker (er speichert nur die Offline-Seite), Icon und Offline-Seite; Update- und Installationshinweise in der App.
- **Web-Push** für die Benachrichtigungen: `options.UsePush()` in Aspire oder `Coworkee:Notifications:Push:PublicKey`/`PrivateKey`; Benutzer schalten es pro Gerät auf der Benachrichtigungsseite ein.
- **Sprachen von Mail-Vorlagen**: *Sprache hinzufügen* unter Administration > Mail-Vorlagen legt eine Variante für eine später eingeschaltete Sprache an, kopiert oder maschinell übersetzt (nur Texte, Tags und Platzhalter bleiben), und entfernt sie wieder, siehe [Mailing](../modules/mailing.md#sprachen-einer-vorlage). Eine Mail in einer Sprache ohne Variante nutzt vor Englisch die Standardsprache (Organisation, System, Sprachen-Seite; `IDefaultLanguage`); die maschinelle Übersetzung steht anderen Modulen als `IMachineTranslator` zur Verfügung.
- **Deployment**: Der App-Host veröffentlicht für Docker Compose, Azure Container Apps oder Kubernetes (öffentliche Adressen, Token-Zertifikate, Setup-Token, der erste Administrator und der Mailserver als Parameter, stabile Volumes, feste Ports); die Tools des App-Hosts (Keycloak mit seinem Realm, Grafana mit den Dashboards der App, WebDataStudio, LibreTranslate, Ollama, AspireUI) kommen mit Volumes und öffentlichen Adressen mit, jedes lässt sich weglassen (`DeployTool`, `coworkee deploy --without`), Mailpit nur mit `--with mailpit`; `coworkee deploy compose|azure|k8s` fragt nach Administrator und Mailserver und listet am Ende jede Adresse und die Anmeldung; Coworkee Studio bietet nach dem Erstellen einer App *Deployen* an; Token-Zertifikate können als Base64 aus einem Secret kommen. Nur Dienste, die Jobs verarbeiten, legen das Hangfire-Schema an. Siehe [Deployment](../hosting/deployment.md).
- **CLI**: `coworkee add`/`remove` schalten Template-Optionen in einer bestehenden App ein oder aus (in deine Dateien zusammengeführt, Konflikte als `.rej`, Optionen in `.coworkee/app.json`), `coworkee update` wendet die Upgrade-Regeln der Versionen dazwischen an, `coworkee db reset|seed|backup|restore`, `coworkee entity import --from db|openapi|csv`, sechs Startvorlagen (`coworkee specs list|show`, `coworkee new --template-spec`), Optionen `--workflows`, `--elsa`, `--webhooks` und `--pwa` (standardmäßig an). MCP-Werkzeuge `add_option` und `import_entities`. Siehe [Kommandozeile](../getting-started/cli.md) und [Startvorlagen](../getting-started/gallery.md).
- **Studio**: eine bestehende App öffnen und ändern, *Meine Apps* (starten, stoppen, Links), *Mit einer Vorlage starten*, Entity-Diagramm (ziehen, Referenzen zeichnen, automatisch anordnen, PNG-Export) und Entity-Import mit Vorschau.
- **Template**: Die Beispielprodukte werden weich gelöscht und zeigen mit Audit ihren Verlauf und kommen zurück; das Dashboard funktioniert mit SQLite (dort kam 500); Demo-Benutzer werden nur in Development angelegt, Migrationen warten auf die Datenbank.
- **`coworkee doctor`** vergleicht in einer App Versionen: dotnet-ef mit EF Core, Aspire-CLI mit dem Aspire-SDK des App-Hosts, coworkee mit `CoworkeeVersion`, und findet belegte Ports der Startprofile, jeweils mit Lösung.
- **Entwicklungsbenutzer bleiben aktuell**: `SyncDevelopmentUsersAsync()` (nur in Development) legt Seed-Benutzer und -Rollen an, die einer früher eingerichteten Datenbank fehlen, und setzt das Passwort der Seed-Benutzer wieder auf das geseedete; der Migrations-Host des Templates ruft es nach `SeedCoworkeeIdentityAsync()` auf, so kommen Änderungen an `DemoUsers.cs` in einer bestehenden Datenbank an.

## 0.0.1.25 (2026-10-15)

Nur Korrekturen: Das Skript des Ladebildschirms ist eine eigene Datei, damit eine strikte CSP es ausführt, und App-Seiten gehen mit `Cache-Control: no-cache, no-store` raus. In Apps ist nichts zu ändern.

## 0.0.1.24 (2026-10-15)

### Breaking Changes

- **`ClientEntityIndicator` entfernt**: Jede Datentabelle einer gespiegelten Menge zeigt den `ClientEntitySwitch` in ihrer Werkzeugleiste (hinzugefügt von `AddCoworkeeClientEntities`). Entferne die Zeilen `<ClientEntityIndicator>` und einen eigenen *Vergleichen*-Knopf aus deinen Seiten.
- **`ODataPicker.Margin`** (und `OptionalODataPicker.Margin`) ist jetzt `Margin?`: Ohne Wert folgt der Picker der Dichte des Themes. Code, der den Wert als `Margin` liest, ergänzt `?? Margin.Dense`.
- **`CliOption`** (Coworkee.Cli.Spec) hat den Konstruktorparameter `DependsOn` dazubekommen, `OptionDependency` die Eigenschaft `Or`: quellkompatibel, aber binär inkompatibel für Werkzeuge, die gegen ein älteres Coworkee.Cli.Spec kompiliert sind.
- **`LoadingScreenDto`** hat den positionalen Parameter `SignedIn` dazubekommen; OpenAPI-Snapshots und SDKs neu erzeugen.
- **Enums in jedem `MudExObjectEdit`** werden mit dem `EnumEditor` dargestellt (lokalisierte Beschriftungen aus `EnumLabels`, `[Flags]` als Mehrfachauswahl der Einzelbit-Mitglieder), nullbare Enums mit dem leerbaren `NullableEnumEditor`. Ein `RenderWith` der Meta gewinnt weiterhin.
- **`--sign-in-media` mit dem Layout `Card`** wird ignoriert (nicht übergeben, nicht kopiert), außer `--loading-screen SignInMedia` zeigt das Medium hinter dem Ladebildschirm.

### Neu

- **Ladebildschirm** in den Farben des Themes mit dem echten Download-Fortschritt, einer freundlichen Fehlermeldung, wenn der Start scheitert, sowie Farbmodus, Theme und Sprache des Benutzers, siehe [Theming](../modules/theming.md#ladebildschirm). **Jede App ergänzt eine Zeile** als erste Zeile von `<body>` in `MyApp.Web/App.razor`: `<Coworkee.Bff.CoworkeeLoadingScreen Logo="coworkee-icon.svg" />`. Der Hintergrund (`Animated`, `SignInMedia`, `Plain`) wird auf der Karte *Anmeldeseite* gewählt, in Aspire mit `options.SignIn.LoadingScreen`, in der CLI mit `--loading-screen`. Die Seite geht jetzt mit `Cache-Control: no-cache, no-store` hinaus; das Logo kommt von `/bff/loading-screen/logo`, das Skript von `/bff/loading-screen/script.js` (kein Inline-Skript, Apps mit strenger Content-Security-Policy laufen weiter).
- **Öffentliche Dateien**: Manager machen eine Datei öffentlich (`PUT /api/v1/files/{id}/public`, Leiste des Dateimanagers, Vorschau); jeder lädt sie über `GET /api/v1/files/public/{id}/{name}`, etwa als Medium der Anmeldeseite oder des Ladebildschirms, gewählt mit *Aus Dateien wählen*. **Das Modell hat `StoredFile.IsPublic` dazubekommen: Apps mit dem Files-Modul fügen eine Migration hinzu.**
- **Seitenmodus von Datentabellen**: `CoworkeeDataTable.PageMode` (`Pager`, `EndlessScroll`) und die Einstellung `DataTable.DefaultPageMode` (global und pro Benutzer), siehe [Datentabelle](../ui/data-table.md).
- **Client-Entity-Schalter** in der Werkzeugleiste gespiegelter Tabellen: Suche im Browser oder auf dem Server, Synchronisierungsstand als Ring, *Vergleichen und das Schnellere wählen* nimmt die schnellere Seite; die Wahl bleibt pro Benutzer erhalten.
- `ImageDataUrlEdit` lädt mit `MudExUploadEdit` hoch; Enums erhalten überall den `EnumEditor` (siehe Breaking Changes).
- Die Texte der MudBlazor.Extensions-Komponenten, die die Bibliothek zeigt (Upload-Feld, Stil- und Cron-Editor, Dateimanager, Dateivorschau), werden in allen Sprachen mitgeliefert; ihre gespeicherten maschinellen Übersetzungen werden beim nächsten Start ersetzt.
- CLI und Studio: Optionen, die eine andere brauchen (`--airworks-packages` ohne `--airworks`, `--ai-provider`, `--ai-model` und `--ai-endpoint` ohne `--ai`, `--backup` außerhalb von Postgres, `--sign-in-media` mit dem Layout `Card`, außer der Ladebildschirm zeigt es, `--sign-in-media-side` ohne Medium), gehen nicht mehr an das Template; die CLI warnt (`coworkee spec validate` ebenso) und das Studio blendet ihre Karten aus. Anmeldemedien eines `Card`-Layouts werden deshalb nicht mehr in die App kopiert. Neu: `coworkee spec show` und eine Spezifikation aus dem Studio, die jedes Bibliotheksmodul mit `true`/`false` nennt; `coworkee options` gibt `Needs:` und die Webseiten der mitgebrachten Produkte aus, die Studio-Karten zeigen Symbole und Öffnen-Knöpfe, siehe [CLI](../getting-started/cli.md#optionen).

## 0.0.1.23 und älter

### Breaking Changes

- **`IMailSender`**: Die Schnittstelle verlangt jetzt `QueueAsync(to, template, model, culture, campaignId, cancellationToken)` mit sechs Parametern. Die Überladung mit fünf Parametern ist eine Default-Methode, die `null` als Kampagne übergibt. Eigene Implementierungen (Testdoubles, Wrapper) implementieren die Methode mit sechs Parametern; Aufrufer bleiben unverändert.
- **`IMailTemplateRenderer`**: hat `RenderContentAsync(content, layout, model, cancellationToken)` dazubekommen, das mit einem bereits aufgelösten Layout rendert (der Kampagnen-Job löst damit Vorlage und Layout einmal pro Lauf auf). Eigene Implementierungen ergänzen die Methode; Aufrufer bleiben unverändert.
- **Positionale Records haben Parameter dazubekommen**: `MailTemplateSummaryDto` (`IsCustom`, `Description`), `MailTemplateDto` (`IsCustom`) und `OutgoingMailDto` (`CampaignId`). Code, der sie positional erzeugt oder dekonstruiert, und generierte Clients brauchen die neuen Parameter. OpenAPI-Snapshots und SDKs neu erzeugen.
- **Entfernt mit der Übernahme von MudEx 9.11.3**: `ChipListEditor`, `CronEditor`, `CronSchedule` und `SettingsFormRules.WrapInColumns`. String-Listen werden als `MudExTagField<string>` dargestellt, `[Cron]` als `MudExCronEdit`; verwende diese direkt.

### Neu

- AirWorks-Client: Chat, Berichte mit Designer, Assistent, die Administrations-Apps (`adminApps`) und Realtime, siehe [AirWorks-Client](../web/airworks.md). Erzeugte Apps nehmen `@coworkee/client` und `@coworkee/airworks` aus den Tarballs im Template; jedes Release veröffentlicht sie zusätzlich auf npm (`--airworks-packages npm`). `coworkee new --template-source` trägt den lokalen Paketordner in die `nuget.config` der App ein. Apps aus der ersten AirWorks-Version: `...adminApps` in `ClientApp/src/main.ts` ergänzen und für die Dateivorschau das MudEx-Hosting des Templates übernehmen (`mudex-webcomponents`, `vite.config.ts`, `.dat`-Content-Type in `Program.cs`).
- Mail-Kampagnen mit Empfänger-Voreinstellungen, gespeicherten Abfragen und manueller Auswahl, geplantem Versand und einer Bestätigungsseite für die Abmeldung, siehe [Mailing](../modules/mailing.md).
- Eigene Mail-Vorlagen mit visuellem und Quelltext-Editor sowie eine `CodeEditor`-Komponente auf Basis von Monaco.
- Änderungen am Entitätsmodell für Kampagnen, Empfängerlisten und eigene Vorlagen: Füge deiner App eine Migration hinzu.
