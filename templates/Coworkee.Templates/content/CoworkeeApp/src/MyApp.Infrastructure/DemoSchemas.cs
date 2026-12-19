using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities;
using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Infrastructure;

/// <summary>
/// Two demo schemas declared in code: customers, and moves that belong to a customer. The seed of the migrations publishes them (administrators
/// add properties under Administration > System > Schemas); DemoRecords of the migrations fills them in a new development database.
/// </summary>
public static class DemoSchemas
{
    public static IServiceCollection AddDemoSchemas(this IServiceCollection services) => services.AddDynamicEntities(o => o
        .Schema("Customer", s =>
        {
            s.EntitySet("Customers").Title("en", "Customer").Title("de", "Kunde").DisplayTemplate("{{Name}}").GroupingStyle(DynamicGroupingStyle.Tabs);
            s.Group("Contact", ("en", "Contact"), ("de", "Kontakt")).Group("Contract", ("en", "Contract"), ("de", "Vertrag"));
            s.Text("Name").Required().Unique().MaxLength(100).Searchable().InGroup("Contact");
            s.Email("Email").InGroup("Contact").Title("de", "E-Mail");
            s.Phone("Phone").InGroup("Contact").Title("de", "Telefon");
            s.Date("Since").InGroup("Contract").Title("en", "Customer since").Title("de", "Kunde seit");
            s.Choice("Status", "Active", "Paused").Choice("Active", "de", "Aktiv").Choice("Paused", "de", "Pausiert").Default("Active").Facet(FacetMode.Values)
                .InGroup("Contract");
        })
        .Schema("Move", s =>
        {
            // the moves follow the permissions of their customer: whoever may see a customer sees its moves
            s.EntitySet("Moves").Title("en", "Move").Title("de", "Umzug").DisplayTemplate("{{Number}} - {{Customer.Name}}").PermissionMode(DynamicPermissionMode.Owner);
            s.Text("Number").Required().Unique().MaxLength(20).Searchable().Title("de", "Nummer");
            s.Reference("Customer", "Customer").BelongsTo().Required().Title("de", "Kunde");
            s.Date("Date").Title("de", "Datum");
            s.Number("Volume").Min(0).Facet(FacetMode.Range).Title("en", "Volume (m³)").Title("de", "Volumen (m³)");
            s.Money("Price").Title("de", "Preis");
            s.Choice("Status", "Open", "Planned", "Done").Choice("Open", "de", "Offen").Choice("Planned", "de", "Geplant").Choice("Done", "de", "Erledigt")
                .Default("Open").Facet(FacetMode.Values);
            s.LongText("Notes").HideInList().Title("de", "Notizen");
            s.Files("Papers").Title("de", "Unterlagen");
        }));
}
