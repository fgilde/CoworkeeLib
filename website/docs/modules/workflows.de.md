# Workflows und Genehmigungen

`Coworkee.Workflows` gibt Entitäten eine kleine Zustandsmaschine: Zustände und Übergänge im Code deklariert, Bedingungen an jedem Übergang, Aktionen beim Betreten oder Verlassen eines Zustands, Genehmigungen durch Rollen oder Benutzer mit Frist, Erinnerung und Eskalation sowie eine vollständige Historie, wer was wann und warum getan hat. Das Modul ist optional und wird pro Entitätstyp freigeschaltet. Für Abläufe, die Administratoren selbst in einem Designer bauen, kommt [Elsa-Workflows](workflows-elsa.md) obendrauf.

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

`AddCoworkeeWorkflows` darf von mehreren Modulen aufgerufen werden. Die Entität wird über den `DbContext` geladen, Mandantenfilter gelten also; die Id eines anderen Mandanten wird schlicht nicht gefunden.

## Datenbank

Das Modul bringt die Tabellen `cw.WorkflowItems`, `cw.WorkflowSteps`, `cw.WorkflowApprovals` (mit `RequestedBy`, wer den Übergang in die Genehmigung ausgeführt hat), `cw.WorkflowApprovers` und `cw.WorkflowSwitches` (welche [Elsa-Workflows](workflows-elsa.md#workflows-ein-und-ausschalten) abgeschaltet sind) mit; leg nach dem Hinzufügen eine Migration in der App an.

## Zustände und Übergänge

- **`Initial`** nennt den Zustand, in dem eine neue Entität beginnt. Der Zustand liegt in der eigenen Tabelle des Moduls, die Entitätsklasse ändert sich also nicht. `MirrorTo(p => p.Status)` schreibt den Namen des Zustands zusätzlich in eine Eigenschaft der Entität, für Spalten, Filter und Facetten.
- **`Describe(...)`** benennt die Entität in Benachrichtigungen und im Posteingang. Die Entität wird ohne Navigationen geladen; `Include(l => l.Employee)` lädt eine mit, für Titel, Guards und Aktionen: `leave.Include(l => l.Employee).Describe(l => $"Urlaub von {l.Employee.Name}")`.
- **`Transition(name, from, to)`** deklariert einen Schritt, den ein Benutzer ausführen kann; `from` dürfen mehrere Zustände sein.
- **Bedingungen**: `RequiresPermission`, `RequiresRole` (eine der Rollen, direkt oder über eine Gruppe), `When(entity => ...)` und `When(async context => ...)`. Jede Bedingung muss erfüllt sein, zusätzlich zur Berechtigung `Workflows.Transition`. `RequiresComment()` macht den Kommentar zur Pflicht.
- **Aktionen**: `Then(context => ...)` am Übergang, `OnEnter` und `OnExit` am Zustand, `Set(entity => ...)` zum Setzen von Feldern, `NotifyRole(role)` für eine Nachricht an die Mitglieder einer Rolle. Aktionen bekommen die verfolgte Entität; was sie ändern, wird zusammen mit dem Übergang gespeichert. `context.NotifyAsync(...)` und `context.UsersInRoleAsync(...)` decken die üblichen Fälle ab.

Angeboten werden nur Übergänge, deren Bedingungen erfüllt sind, und der Server prüft sie beim Ausführen noch einmal.

Aus einem eigenen Command führen `WorkflowEngine.LoadAsync(entityType, id, ct)` und `RunAsync(subject, transition, comment, ct)` einen Übergang aus. `LoadAsync` nimmt optional ein `WorkflowAccess`: `See` (Standard: nur Benutzer, die die Zeile über ihr OData-Set sehen), `SeeOrDecide` (auch die Genehmigenden ihrer offenen Genehmigung) oder `System` (keine Prüfung, für Jobs). Eine Entität, die der Command gerade hinzugefügt hat (noch nicht gespeichert), wird im Change Tracker gefunden, so legt ein Command einen Datensatz an und führt seinen ersten Übergang in einer Unit of Work aus: Datensatz, Workflow-Zeile, Historie und Genehmigung werden zusammen gespeichert, ein abgelehnter Übergang speichert nichts davon. Weitere Übergänge in derselben Unit of Work (`LoadAsync` erneut, dann `RunAsync`) nehmen die Workflow-Zeile, die der erste hinzugefügt hat. Eine solche neue Entität überspringt die Sichtbarkeitsprüfung ihres OData-Sets, denn der Command, der sie hinzugefügt hat, hat schon entschieden. Ihre `Include(...)`-Referenzen werden über den Fremdschlüssel geladen, wenn der Command nur die ID gesetzt hat (`CategoryId`, nicht `Category`); tiefere Pfade und Collections bleiben, wie der Command sie gesetzt hat.

```csharp
db.Add(leave);
var subject = await workflows.LoadAsync(LeaveStates.EntityType, leave.Id, ct);
var submitted = await workflows.RunAsync(subject.Value, LeaveStates.Submit, null, ct);
```

## Genehmigungen

Ein Zustand mit `Approval(approved, rejected, ...)` fordert beim Betreten eine Genehmigung an:

- **Genehmigende**: `Role(...)` (die Mitglieder zum Zeitpunkt des Starts) `User(...)` und `UsersFrom(context => ...)`, das die Genehmigenden beim Start aus der Entität ermittelt (etwa die Führungskraft der antragstellenden Person oder ersatzweise eine Rolle über `context.UsersInRoleAsync`). Standardmäßig reicht eine Entscheidung; `All()` wartet auf alle. Eine Ablehnung entscheidet immer. `NotByRequester()` hält die Person, die den Übergang ausgelöst hat, aus dem Kreis heraus (Vier-Augen-Prinzip), auch wenn bei der Eskalation die Eskalationsrolle hinzukommt. Eine Rolle, die ein Workflow nennt, behält ihren Namen: Umbenennen und Löschen werden abgelehnt ([Rollen umbenennen](../security/permissions.md#rollen-umbenennen-und-ihre-benutzer-verschieben)).
- **Frist**: `DueIn(...)` mit `RemindAfter(...)` (eine Erinnerung an alle, die noch nicht entschieden haben) und `EscalateTo(role)`: Bei Fristablauf kommen die Mitglieder dieser Rolle dazu, und eine Person davon entscheidet allein. `OnTimeout(state)` lässt die Genehmigung stattdessen verfallen und schaltet den Workflow weiter.
- **Aus den Einstellungen oder der Entität**: `Options(context => ...)` wählt Frist, Erinnerung und Vier-Augen-Prinzip pro Entität, wenn die Genehmigung startet (und das Vier-Augen-Prinzip noch einmal bei Fristablauf), etwa aus den Einstellungen der App für die Gruppe der Entität; ein Wert, den es offen lässt (null), fällt auf `DueIn`, `RemindAfter` und `NotByRequester` zurück. `EscalateToUsersFrom(context => ...)` findet die Benutzer, die bei Fristablauf dazukommen (eine Bereitschaftsliste aus den Einstellungen), zusammen mit `EscalateTo`:

    ```csharp
    booking.State("Awaiting approval").Approval("Approved", "Rejected", approval => approval
        .UsersFrom(context => policies.ApproversAsync(context))
        .Options(async context => await policies.ApprovalOptionsAsync(context))      // new(Deadline: TimeSpan.FromHours(8), FourEyes: true)
        .EscalateToUsersFrom(context => policies.EscalationAsync(context)));
    ```
- Nach der Entscheidung wechselt der Workflow von selbst in den genehmigten oder abgelehnten Zustand. Wer den Zustand über einen Übergang verlässt (z. B. *Withdraw*), bricht die offene Genehmigung ab.
- **Genehmigungsziel aus der Entität**: Der genehmigte (und optional der abgelehnte) Zustand wird bei der Entscheidung gewählt, so deckt ein einziger Einreichen-Übergang eine zweite Stufe für große Beträge ab:

    ```csharp
    e.Transition("Submit", "Draft", "Review");
    e.State("Review").Approval(ctx => ctx.Entity.Amount > 1000 ? "Finance review" : "Approved", "Rejected",
        a => a.Role("Manager").ApprovedTo("Finance review", "Approved"));
    e.State("Finance review").Approval("Approved", "Rejected", a => a.Role("Finance"));
    ```

    `ApprovedTo(...)`/`RejectedTo(...)` zählen jeden Zustand auf, den die Wahl liefern darf; ohne sie startet der Workflow nicht (so kennen Filter, Facetten und der Designer jeden Zustand), und eine Entscheidung, die einen nicht aufgeführten Zustand wählt, schlägt fehl. Der Kontext enthält die Entität, den Kommentar der Entscheidung und wer entschieden hat. Historie, Posteingang, Domain-Events und Elsa-Trigger sehen den gewählten Zustand wie einen festen.

Erinnerungen und Fristen erledigt der wiederkehrende Job `workflow-deadlines` (alle fünf Minuten; `Coworkee:Workflows:DeadlineCron` ändert das). Er läuft über `TenantJobRunner` einmal je aktiver Mandant; ein Fehler in einem Mandanten wird protokolliert, die anderen laufen weiter. Genehmigende bekommen Benachrichtigungen, wenn eine Genehmigung startet, wenn sie überfällig ist und als Erinnerung. Sie haben den Benachrichtigungstyp `workflow` (*Workflow-Nachrichten und Genehmigungen*, Kategorie *Workflows*), den jeder Benutzer in seinen Benachrichtigungseinstellungen festlegt: in der App (Standard), zusätzlich per Mail oder aus. Im Code nennt ihn `WorkflowNotifications.Type`.

## Historie, Audit und Echtzeit

Jeder Übergang, jede Entscheidung, Erinnerung, Eskalation und jeder Verfall ist eine Zeile der Historie mit Benutzer, Zeit und Kommentar. Zustandswechsel und Genehmigungen landen außerdem wie jede andere Änderung im [Audit-Log](auditing.md). Jede Änderung geht über das Echtzeit-Topic `workflow:{entityType}:{entityId}` (`WorkflowTopics.Entity`); die Genehmigungen einer Person erreichen ihr eigenes Topic, der Posteingang zieht also mit.

Der [Export personenbezogener Daten](../security/privacy.md) hat einen Abschnitt `workflows` (Schritte, Entscheidungen und angeforderte Freigaben des Benutzers). Das Löschen des Benutzers behält Historie und Entscheidungen mit dem Platzhalter für gelöschte Benutzer und ohne seine Kommentare; er verlässt offene Freigaben, und eine, die danach auf niemanden mehr wartet, ist sofort überfällig: Der Fristen-Job setzt sie in ihren `OnTimeout`-Zustand oder holt die Rolle aus `EscalateTo` dazu; eine bereits eskalierte wird abgebrochen.

## Erweitern

Handler der Domain-Events `WorkflowTransitioned`, `ApprovalStarted` und `ApprovalDecided` (`IDomainEventHandler<T>`) laufen nach dem Commit über die Outbox, etwa um eine Mail zu schicken, ein anderes System aufzurufen oder einen [Elsa-Workflow](workflows-elsa.md) zu starten. Die Befehle sind gewöhnliche Requests (`RunTransitionCommand`, `DecideApprovalCommand`), also können auch der [KI-Assistent und MCP-Clients](ai.md) sie nutzen, mit den Berechtigungen des Benutzers.

## Im Client

```razor
<CoworkeeWorkflow EntityType="Products" EntityId="product.Id" OnChanged="_ => ReloadAsync()" />
```

`CoworkeeWorkflow` zeigt den Zustand, einen Button für jeden erlaubten Übergang, die offene Genehmigung mit den Genehmigenden und ihren Entscheidungen (*Genehmigen* und *Ablehnen* für die eigene) und die Historie als Zeitleiste; `ShowHistory="false"` lässt die Zeitleiste weg, `CoworkeeWorkflowTimeline` zeigt sie allein. In einer Datentabelle zeigt `CoworkeeWorkflowColumn` den Zustand als Chip und dieselben Aktionen in einem Menü; die Zeilen einer Seite fragen ihre Zustände gemeinsam ab (eine Anfrage pro Entity-Typ):

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <CoworkeeWorkflowColumn T="ProductDto" EntityType="Products" Title="@L["Approval"]" />
    </Columns>
</CoworkeeDataTable>
```

`CoworkeeWorkflowColumn` verhält sich wie eine Eigenschaftsspalte: Ihr Filter listet die Zustände des Workflows mit ihren Anzahlen und dazu *Wartet auf meine Genehmigung*, sie sortiert und gruppiert (die Gruppen kommen aus den geladenen Zuständen). Nach einem Übergang lädt sie die Tabelle neu, damit Filter und Anzahlen folgen (`ReloadOnChange="false"` schaltet das ab). Die Id einer Zeile ist ihre Eigenschaft `Id`; `EntityId="row => row.Key"` nimmt eine andere. `CoworkeeWorkflowActions` bleibt für eine eigene `TemplateColumn`.

### Nach Zustand filtern, sortieren und facettieren

Jede OData-Menge, deren Entity-Typ einen Workflow hat, bekommt zwei virtuelle Eigenschaften. Sie sind keine Spalten der Entität und stehen nie in der Antwort, aber `$filter` und `$orderby` kennen sie und die Datenbank wertet sie aus:

| Eigenschaft | |
|---|---|
| `WorkflowState` | der Zustand; eine Unterabfrage auf `cw.WorkflowItems` (Zeilen ohne Eintrag stehen im Anfangszustand) oder mit `MirrorTo` die gespiegelte Spalte |
| `WorkflowAwaitsMe` | `true`, wenn eine offene Genehmigung auf die Entscheidung des aktuellen Benutzers wartet |

```http
GET /odata/Products?$filter=WorkflowState eq 'In review'&$orderby=WorkflowState,Name
GET /odata/Products?$filter=WorkflowAwaitsMe eq true
```

Die Unterabfrage läuft durch die Abfragefilter des `DbContext` der App, ein Zustand eines anderen Mandanten passt also nie. Mit Facetten trägt die Antwort die Facette `WorkflowState`: jeden Zustand, den der Workflow nennt (Anfangszustand, deklarierte Zustände, Ziele von Übergängen und Genehmigungen), mit seiner Anzahl, danach *Wartet auf meine Genehmigung*. `WithColor` gibt einem Zustand eine CSS-Farbe für Farbfelder:

```csharp
product.State("Approved").WithColor("var(--mud-palette-success)");
```

Beide Eigenschaften brauchen `Workflows.View`; ohne die Berechtigung wird eine Abfrage, die sie nennt, abgelehnt (403), und die Facette fehlt. Ein Entity-Typ mit mehreren Workflows nimmt den, dessen Entity-Typ wie die Menge heißt.

!!! note "Client-Entitäten"
    In den Browser gespiegelte Zeilen (Client-Entitäten) werden lokal abgefragt, und dort gibt es `WorkflowState` nicht. Spiegle für solche Mengen den Zustand in eine String-Eigenschaft (`MirrorTo(o => o.ApprovalState)`), gib ihr mit `[ProvideFacet]` eine Facette und nenne sie in der Spalte: `<CoworkeeWorkflowColumn ... MirrorProperty="ApprovalState" />`. Die Spalte filtert, sortiert und gruppiert dann auf dieser Eigenschaft, im Browser wie auf dem Server. Ein gespiegelter Workflow hat keine Facette `WorkflowState` (die Facette der Eigenschaft ersetzt sie); `$filter=WorkflowState ...` funktioniert weiter und liest die gespiegelte Spalte.

Ein Übergang mit Pflichtkommentar und jede Ablehnung fragen in einem kleinen Dialog danach. Die Seite **Genehmigungen** (`/workflows/approvals`) listet alles, was auf die Entscheidung des Benutzers wartet, älteste zuerst, mit Frist; sie erscheint in der Navigation für Benutzer mit `Workflows.View`. Namen von Zuständen und Übergängen laufen durch den Localizer, nimm sie also in die Texte der App auf.

## Berechtigungen

| Berechtigung | |
|---|---|
| `Workflows.View` | Zustände, Historien und den eigenen Genehmigungs-Posteingang sehen; Genehmigungen entscheiden, bei denen man genehmigt |
| `Workflows.Transition` | überhaupt Übergänge ausführen; jeder Übergang kann mehr verlangen |

Darüber hinaus gibt es den Workflow einer Zeile nur für Benutzer, die die Zeile so sehen, wie ihr [OData-Set](../web/odata.md) sie zeigt: Berechtigung des Sets, Mandant, Soft Delete und jeder Zeilenfilter `IODataEntityFilter<T>`. Alle anderen bekommen 404 auf Zustand, Historie, Kommentare, Übergänge und das Echtzeit-Topic, als gäbe es die Zeile nicht. Eine Ausnahme: Wer bei der offenen Genehmigung der Zeile genehmigt, sieht deren Zustand und Historie und entscheidet, auch ohne die Zeile in ihrer Liste zu sehen, denn man muss sehen, worüber man entscheidet; Übergänge sind darüber nicht möglich, und mit der Entscheidung endet die Ausnahme. Der Genehmigungs-Posteingang zeigt immer die eigenen offenen Genehmigungen.

## Grenzen

| | |
|---|---|
| Namen | Entitätstyp, Zustand und Übergang 100 Zeichen |
| Kommentar | 2.000 Zeichen, bei Übergängen und Entscheidungen |
| Zustände in einer Anfrage | 200 Ids |

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/workflows/{entityType}/{entityId}` | Zustand, die erlaubten Übergänge, die offene Genehmigung und die Historie |
| `POST /api/v1/workflows/{entityType}/states` | Zustände von bis zu 200 Zeilen `{ "ids": [...] }` in einer Anfrage, ohne Historie; Zeilen, die der Benutzer nicht sehen darf, fehlen |
| `POST /api/v1/workflows/{entityType}/{entityId}/{transition}` | Übergang ausführen mit `{ "comment" }` |
| `GET /api/v1/workflows/approvals` | die offenen Genehmigungen, die auf den Benutzer warten |
| `POST /api/v1/workflows/approvals/{id}` | entscheiden mit `{ "approve": true, "comment" }` |

## In einer neuen App

`coworkee new MyApp --workflows` (oder die Karte *Workflows and approvals* im Studio) fügt das Modul hinzu. Mit den Beispielen bekommen Produkte den Workflow von oben in kurz: Produktmanager reichen ein, ein Administrator genehmigt innerhalb von drei Tagen, und die Produkttabelle hat eine Spalte *Freigabe*, nach der du filtern, sortieren und gruppieren kannst.

Auch eine [App-Spezifikation](../getting-started/cli.md#workflows) deklariert Workflows: `workflow` an einer Entity lässt die CLI die Deklaration schreiben, sie registrieren und die Statusspalte in die Liste setzen, für eine neue App (`coworkee new --spec`) und für eine bestehende (`coworkee add --spec`, `coworkee entity add`). Coworkee Studio bearbeitet sie auf der Seite *Entities*, und jede [Startvorlage](../getting-started/gallery.md) bringt ihre Abläufe so mit.
