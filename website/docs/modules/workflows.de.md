# Workflows und Genehmigungen

`Coworkee.Workflows` gibt Entities eine kleine Zustandsmaschine. Du deklarierst Zustände und Übergänge im Code, mit Bedingungen an jedem Übergang und Aktionen beim Betreten oder Verlassen eines Zustands. Rollen oder Benutzer können genehmigen, mit Frist, Erinnerung und Eskalation. Eine vollständige Historie zeigt, wer was wann und warum getan hat. Das Modul ist optional, und du schaltest es pro Entity-Typ frei. Für Abläufe, die Administratoren selbst in einem Designer bauen, ergänzt du [Elsa-Workflows](workflows-elsa.md).

```csharp
[DependsOn(typeof(CoworkeeWorkflowsModule))]
public sealed class MyAppCatalogModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeWorkflows(workflows => workflows.Entity<Product>("Products", product =>
        {
            product.Initial("Draft").Describe(p => p.Name).Link(id => $"/catalog/products?id={id}").MirrorTo(p => p.Status);
            product.Transition("Submit", "Draft", "In review").RequiresPermission(CatalogPermissions.Products.Edit).When(p => p.Rate > 0);
            product.Transition("Withdraw", "In review", "Draft").RequiresPermission(CatalogPermissions.Products.Edit);
            product.Transition("Reopen", ["Approved", "Rejected"], "Draft").RequiresRole("Product Manager").RequiresComment();
            product.State("In review").Approval("Approved", "Rejected", approval => approval
                .Role("Manager").All()
                .DueIn(TimeSpan.FromDays(3))
                .RemindAfter(TimeSpan.FromDays(1))
                .EscalateTo("Administrator"));
            product.State("Approved").Set(p => p.ReleasedAt = DateTimeOffset.UtcNow).NotifyRole("Sales");
        }));
}
```

Mehrere Module dürfen `AddCoworkeeWorkflows` aufrufen. Die Entity wird über den `DbContext` geladen, deshalb gelten die Mandantenfilter, und die Id eines anderen Mandanten wird nicht gefunden.

## Datenbank

Das Modul bringt diese Tabellen mit. Lege nach dem Hinzufügen eine Migration in der App an.

- `cw.WorkflowItems`, `cw.WorkflowSteps`
- `cw.WorkflowApprovals` (mit `RequestedBy`, wer den Übergang in die Genehmigung ausgeführt hat), `cw.WorkflowApprovers`
- `cw.WorkflowSwitches` (welche [Elsa-Workflows](workflows-elsa.md#workflows-ein-und-ausschalten) ausgeschaltet sind)

## Zustände und Übergänge

- **`Initial`** nennt den Zustand, in dem eine neue Entity beginnt. Der Zustand wird in der eigenen Tabelle des Moduls gespeichert, die Entity-Klasse ändert sich also nicht. `MirrorTo(p => p.Status)` schreibt den Namen des Zustands zusätzlich in eine Eigenschaft der Entity, für Spalten, Filter und Facetten.
- **`Describe(...)`** benennt die Entity in Benachrichtigungen und im Posteingang. Die Entity wird ohne Navigationen geladen; `Include(l => l.Employee)` lädt eine mit, für Namen, Bedingungen und Aktionen: `leave.Include(l => l.Employee).Describe(l => $"Urlaub von {l.Employee.Name}")`.
- **`Transition(name, from, to)`** deklariert einen Schritt, den ein Benutzer ausführen kann; `from` dürfen mehrere Zustände sein.
- **Bedingungen**: `RequiresPermission`, `RequiresRole` (eine der Rollen, direkt oder über eine Gruppe), `When(entity => ...)` und `When(async context => ...)`. Jede Bedingung muss erfüllt sein, zusätzlich zur Berechtigung `Workflows.Transition`. `RequiresComment()` macht den Kommentar zur Pflicht.
- **Aktionen**: `Then(context => ...)` am Übergang, `OnEnter` und `OnExit` am Zustand, `Set(entity => ...)` zum Setzen von Feldern, `NotifyRole(role)` für eine Nachricht an die Mitglieder einer Rolle. Aktionen bekommen die verfolgte Entity; was sie ändern, wird zusammen mit dem Übergang gespeichert. `context.NotifyAsync(...)` und `context.UsersInRoleAsync(...)` decken die üblichen Fälle ab.

Dem Benutzer werden nur Übergänge angeboten, deren Bedingungen erfüllt sind, und der Server prüft sie beim Ausführen noch einmal.

In einem eigenen Command führst du einen Übergang mit `WorkflowEngine.LoadAsync(entityType, id, ct)` und `RunAsync(subject, transition, comment, ct)` aus. `LoadAsync` hat einen optionalen Parameter `WorkflowAccess`:

- `See` (Standard): nur Benutzer, die die Zeile über ihr OData-Set sehen
- `SeeOrDecide`: auch die Genehmigenden ihrer offenen Genehmigung
- `System`: keine Prüfung, für Jobs

Ein Command kann einen Datensatz anlegen und seinen ersten Übergang in einer Unit of Work ausführen, denn eine gerade hinzugefügte Entity (noch nicht gespeichert) wird im Change Tracker gefunden. Datensatz, Workflow-Zeile, Historie und Genehmigung werden zusammen gespeichert, ein abgelehnter Übergang speichert nichts davon. Weitere Übergänge in derselben Unit of Work (`LoadAsync` erneut, dann `RunAsync`) verwenden die Workflow-Zeile, die der erste hinzugefügt hat.

Für eine solche neue Entity entfällt die Sichtbarkeitsprüfung ihres OData-Sets, denn der Command, der sie hinzugefügt hat, hat schon entschieden. Ihre `Include(...)`-Referenzen werden über den Fremdschlüssel geladen, wenn der Command nur die Id gesetzt hat (`CategoryId`, nicht `Category`). Tiefere Pfade und Collections bleiben, wie der Command sie gesetzt hat.

```csharp
db.Add(leave);
var subject = await workflows.LoadAsync(LeaveStates.EntityType, leave.Id, ct);
var submitted = await workflows.RunAsync(subject.Value, LeaveStates.Submit, null, ct);
```

## Genehmigungen

Ein Zustand mit `Approval(approved, rejected, ...)` fordert beim Betreten eine Genehmigung an:

- **Genehmigende**: Du nennst sie mit `Role(...)` (die Mitglieder zu dem Zeitpunkt, an dem die Genehmigung startet), `User(...)` und `UsersFrom(context => ...)`. Letzteres ermittelt die Genehmigenden beim Start aus der Entity, etwa die Führungskraft der antragstellenden Person oder ersatzweise eine Rolle über `context.UsersInRoleAsync`.
    - Standardmäßig reicht eine Entscheidung; `All()` wartet auf alle. Eine Ablehnung entscheidet immer.
    - `NotByRequester()` schließt die Person, die den Übergang ausgeführt hat, von den Genehmigenden aus (Vier-Augen-Prinzip), auch wenn die Eskalationsrolle hinzukommt.
    - Eine Rolle, die ein Workflow nennt, lässt sich nicht umbenennen oder löschen ([Rollen umbenennen](../security/permissions.md#rollen-umbenennen-und-ihre-benutzer-verschieben)).
- **Frist**: `DueIn(...)` legt sie fest. `RemindAfter(...)` schickt eine Erinnerung an alle, die noch nicht entschieden haben. Mit `EscalateTo(role)` kommen bei Fristablauf die Mitglieder dieser Rolle dazu, und eine Person davon entscheidet allein. `OnTimeout(state)` lässt die Genehmigung stattdessen verfallen und schaltet den Workflow weiter.
- **Aus den Einstellungen oder der Entity**: `Options(context => ...)` wählt Frist, Erinnerung und Vier-Augen-Prinzip pro Entity, wenn die Genehmigung startet (und das Vier-Augen-Prinzip noch einmal bei Fristablauf), etwa aus den Einstellungen der App für die Gruppe der Entity. Für einen Wert, den es offen lässt (null), gelten `DueIn`, `RemindAfter` und `NotByRequester`. `EscalateToUsersFrom(context => ...)` findet die Benutzer, die bei Fristablauf dazukommen (eine Bereitschaftsliste aus den Einstellungen), zusammen mit `EscalateTo`:

    ```csharp
    booking.State("Awaiting approval").Approval("Approved", "Rejected", approval => approval
        .UsersFrom(context => policies.ApproversAsync(context))
        .Options(async context => await policies.ApprovalOptionsAsync(context))      // new(Deadline: TimeSpan.FromHours(8), FourEyes: true)
        .EscalateToUsersFrom(context => policies.EscalationAsync(context)));
    ```
- Nach der Entscheidung wechselt der Workflow von selbst in den genehmigten oder abgelehnten Zustand. Wer den Zustand über einen Übergang verlässt (z. B. *Withdraw*), bricht die offene Genehmigung ab.
- **Genehmigungsziel aus der Entity**: Der genehmigte (und optional der abgelehnte) Zustand kann bei der Entscheidung gewählt werden. Ein einziger Übergang zum Einreichen deckt dann auch eine zweite Stufe für große Beträge ab:

    ```csharp
    e.Transition("Submit", "Draft", "Review");
    e.State("Review").Approval(ctx => ctx.Entity.Amount > 1000 ? "Finance review" : "Approved", "Rejected",
        a => a.Role("Manager").ApprovedTo("Finance review", "Approved"));
    e.State("Finance review").Approval("Approved", "Rejected", a => a.Role("Finance"));
    ```

    `ApprovedTo(...)`/`RejectedTo(...)` zählen jeden Zustand auf, den die Wahl liefern darf, damit Filter, Facetten und der Designer jeden Zustand kennen. Ohne sie startet der Workflow nicht, und eine Entscheidung, die einen nicht aufgeführten Zustand wählt, schlägt fehl. Der Kontext enthält die Entity, den Kommentar der Entscheidung und wer entschieden hat. Historie, Posteingang, Domain-Events und Elsa-Trigger sehen den gewählten Zustand wie einen festen.

Um Erinnerungen und Fristen kümmert sich der wiederkehrende Job `workflow-deadlines` (alle fünf Minuten; `Coworkee:Workflows:DeadlineCron` ändert das). Er läuft über `TenantJobRunner` einmal je aktivem Mandanten. Ein Fehler in einem Mandanten wird deshalb protokolliert, und die anderen laufen weiter.

Genehmigende bekommen Benachrichtigungen, wenn eine Genehmigung startet, wenn sie überfällig ist und als Erinnerung. Sie haben den Benachrichtigungstyp `workflow` (*Workflow-Nachrichten und Genehmigungen*, Kategorie *Workflows*). Jeder Benutzer legt in seinen Benachrichtigungseinstellungen fest, wie er sie bekommt: in der App (Standard), zusätzlich per Mail oder gar nicht. Im Code heißt der Typ `WorkflowNotifications.Type`.

## Historie, Audit und Realtime

Jeder Übergang, jede Entscheidung, Erinnerung, Eskalation und jeder Verfall ist eine Zeile der Historie mit Benutzer, Zeit und Kommentar. Zustandswechsel und Genehmigungen stehen außerdem wie jede andere Änderung im [Audit-Log](auditing.md). Jede Änderung wird über das Realtime-Topic `workflow:{entityType}:{entityId}` (`WorkflowTopics.Entity`) gesendet. Die Genehmigungen eines Benutzers werden über sein eigenes Topic gesendet, deshalb aktualisiert sich der Posteingang live.

Der [Export personenbezogener Daten](../security/privacy.md) hat einen Abschnitt `workflows` (Schritte, Entscheidungen und angeforderte Genehmigungen des Benutzers). Wird ein Benutzer gelöscht, bleiben Historie und Entscheidungen erhalten, mit dem Platzhalter für gelöschte Benutzer und ohne die Kommentare des Benutzers. Aus offenen Genehmigungen wird der Benutzer entfernt. Wartet eine Genehmigung danach auf niemanden mehr, ist sie sofort überfällig: Der Fristen-Job setzt sie in ihren `OnTimeout`-Zustand oder holt die Rolle aus `EscalateTo` dazu. Wurde sie bereits eskaliert, wird sie abgebrochen.

## Erweitern

Handler der Domain-Events `WorkflowTransitioned`, `ApprovalStarted` und `ApprovalDecided` (`IDomainEventHandler<T>`) laufen nach dem Commit über die Outbox, etwa um eine Mail zu schicken, ein anderes System aufzurufen oder einen [Elsa-Workflow](workflows-elsa.md) zu starten. Die Commands sind gewöhnliche Requests (`RunTransitionCommand`, `DecideApprovalCommand`), deshalb können auch der [KI-Assistent und MCP-Clients](ai.md) sie nutzen, mit den Berechtigungen des Benutzers.

## Im Client

```razor
<CoworkeeWorkflow EntityType="Products" EntityId="product.Id" OnChanged="_ => ReloadAsync()" />
```

`CoworkeeWorkflow` zeigt:

- den Zustand und eine Schaltfläche für jeden Übergang, den der Benutzer ausführen darf
- die offene Genehmigung mit den Genehmigenden und ihren Entscheidungen (*Genehmigen* und *Ablehnen* für die eigene)
- die Historie als Zeitleiste; `ShowHistory="false"` lässt sie weg, `CoworkeeWorkflowTimeline` zeigt sie allein

In einer Datentabelle zeigt `CoworkeeWorkflowColumn` den Zustand als Chip und dieselben Aktionen in einem Menü. Die Zustände aller Zeilen einer Seite werden gemeinsam geladen (eine Anfrage pro Entity-Typ):

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <CoworkeeWorkflowColumn T="ProductDto" EntityType="Products" Title="@L["Approval"]" />
    </Columns>
</CoworkeeDataTable>
```

`CoworkeeWorkflowColumn` verhält sich wie eine Eigenschaftsspalte. Du kannst nach ihr sortieren und gruppieren (die Gruppen kommen aus den geladenen Zuständen), und ihr Filter zeigt die Zustände des Workflows mit ihren Anzahlen und dazu *Wartet auf meine Genehmigung*. Nach einem Übergang lädt sie die Tabelle neu, damit Filter und Anzahlen stimmen (`ReloadOnChange="false"` schaltet das aus). Die Id einer Zeile ist ihre Eigenschaft `Id`; mit `EntityId="row => row.Key"` wählst du eine andere. Für eine eigene `TemplateColumn` verwendest du `CoworkeeWorkflowActions`.

### Nach Zustand filtern, sortieren und facettieren

Jedes OData-Set, dessen Entity-Typ einen Workflow hat, bekommt zwei virtuelle Eigenschaften. Sie sind keine Spalten der Entity und stehen nie in der Antwort, aber du kannst sie in `$filter` und `$orderby` verwenden, und die Datenbank wertet sie aus:

| Eigenschaft | |
|---|---|
| `WorkflowState` | der Zustand; eine Unterabfrage auf `cw.WorkflowItems` (Zeilen ohne Eintrag stehen im Anfangszustand) oder mit `MirrorTo` die gespiegelte Spalte |
| `WorkflowAwaitsMe` | `true`, wenn eine offene Genehmigung auf die Entscheidung des aktuellen Benutzers wartet |

```http
GET /odata/Products?$filter=WorkflowState eq 'In review'&$orderby=WorkflowState,Name
GET /odata/Products?$filter=WorkflowAwaitsMe eq true
```

Die Unterabfrage läuft durch die Abfragefilter des `DbContext` der App, ein Zustand eines anderen Mandanten passt also nie. Sind Facetten eingeschaltet, enthält die Antwort die Facette `WorkflowState`: jeden Zustand, den der Workflow nennt (Anfangszustand, deklarierte Zustände, Anfang und Ziel von Übergängen und Genehmigungen), mit seiner Anzahl, danach *Wartet auf meine Genehmigung*. `WithColor` gibt einem Zustand eine CSS-Farbe für Farbfelder:

```csharp
product.State("Approved").WithColor("var(--mud-palette-success)");
```

Beide Eigenschaften brauchen `Workflows.View`. Ohne die Berechtigung wird eine Abfrage, die sie nennt, abgelehnt (403), und die Facette fehlt. Hat ein Entity-Typ mehrere Workflows, wird der verwendet, dessen Entity-Typ wie das Set heißt.

!!! note "Client-Entities"
    In den Browser gespiegelte Zeilen (Client-Entities) werden lokal abgefragt, und dort gibt es `WorkflowState` nicht. Spiegle für solche Sets den Zustand in eine String-Eigenschaft (`MirrorTo(o => o.ApprovalState)`), gib ihr mit `[ProvideFacet]` eine Facette und nenne sie in der Spalte: `<CoworkeeWorkflowColumn ... MirrorProperty="ApprovalState" />`. Die Spalte filtert, sortiert und gruppiert dann nach dieser Eigenschaft, im Browser wie auf dem Server. Ein gespiegelter Workflow hat keine Facette `WorkflowState` (die Facette der Eigenschaft ersetzt sie); `$filter=WorkflowState ...` funktioniert weiter und liest die gespiegelte Spalte.

Übergänge mit Pflichtkommentar und jede Ablehnung fragen den Kommentar in einem kleinen Dialog ab. Die Seite **Genehmigungen** (`/workflows/approvals`) zeigt alles, was auf die Entscheidung des Benutzers wartet, Ältestes zuerst, mit Frist. Benutzer mit `Workflows.View` finden sie in der Navigation. Namen von Zuständen und Übergängen laufen durch den Localizer, nimm sie also in die Texte der App auf.

## Berechtigungen

| Berechtigung | |
|---|---|
| `Workflows.View` | Zustände, Historien und den eigenen Genehmigungs-Posteingang sehen; über Genehmigungen entscheiden, für die man eingetragen ist |
| `Workflows.Transition` | überhaupt Übergänge ausführen; jeder Übergang kann mehr verlangen |

Außerdem bekommen Benutzer den Workflow einer Zeile nur, wenn sie die Zeile so sehen, wie ihr [OData-Set](../web/odata.md) sie zeigt. Dazu gehören die Berechtigung des Sets, der Mandant, Soft Delete und jeder Zeilenfilter `IODataEntityFilter<T>`. Alle anderen bekommen 404 auf Zustand, Historie, Kommentare, Übergänge und das Realtime-Topic, als gäbe es die Zeile nicht.

Es gibt eine Ausnahme: Die Genehmigenden der offenen Genehmigung sehen Zustand und Historie der Zeile und können entscheiden, auch wenn sie die Zeile nicht in ihrer Liste sehen, denn sie müssen sehen, worüber sie entscheiden. Übergänge können sie so nicht ausführen, und mit der Entscheidung endet die Ausnahme. Der Genehmigungs-Posteingang zeigt immer die eigenen offenen Genehmigungen.

## Grenzen

| | |
|---|---|
| Namen | Entity-Typ, Zustand und Übergang 100 Zeichen |
| Kommentar | 2.000 Zeichen, bei Übergängen und Entscheidungen |
| Zustände in einer Anfrage | 200 Ids |

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/workflows/{entityType}/{entityId}` | Zustand, die Übergänge, die der Benutzer ausführen darf, die offene Genehmigung und die Historie |
| `POST /api/v1/workflows/{entityType}/states` | Zustände von bis zu 200 Zeilen `{ "ids": [...] }` in einer Anfrage, ohne Historie; Zeilen, die der Benutzer nicht sehen darf, fehlen |
| `POST /api/v1/workflows/{entityType}/{entityId}/{transition}` | Übergang ausführen mit `{ "comment" }` |
| `GET /api/v1/workflows/approvals` | die offenen Genehmigungen, die auf den Benutzer warten |
| `POST /api/v1/workflows/approvals/{id}` | entscheiden mit `{ "approve": true, "comment" }` |

## In einer neuen App

`coworkee new MyApp --workflows` (oder die Karte *Workflows und Genehmigungen* im Studio) fügt das Modul hinzu. Mit den Beispielen bekommen Produkte eine kurze Fassung des Workflows von oben: Produktmanager reichen ein, und ein Administrator genehmigt innerhalb von drei Tagen. Die Produkttabelle hat eine Spalte *Freigabe*, nach der du filtern, sortieren und gruppieren kannst.

Du kannst Workflows auch in einer [App-Spezifikation](../getting-started/cli.md#workflows) deklarieren. Mit `workflow` an einer Entity schreibt die CLI die Deklaration, registriert sie und setzt die Zustandsspalte in die Liste. Das geht für eine neue App (`coworkee new --spec`) und für eine bestehende (`coworkee add --spec`, `coworkee entity add`). In Coworkee Studio bearbeitest du ihn auf der Seite *Entities*. Die Abläufe jeder [Startvorlage](../getting-started/gallery.md) sind so deklariert.
