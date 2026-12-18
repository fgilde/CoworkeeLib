using Coworkee.OData;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Alerts.Tests;

/// <summary>Sets added while the app runs (<see cref="ODataRuntime.ApplyAsync"/>) are offered for rules like the sets of the app's code.</summary>
public sealed class RuntimeSetTests(AlertsApp app)
{
    [Fact]
    public async Task A_set_added_at_runtime_is_offered_for_rules()
    {
        var entities = app.App.Services.GetRequiredService<AlertEntities>();
        // asked before the set exists: the list is built
        var compiled = entities.Sets.Select(s => s.EntitySet).ToList();
        compiled.ShouldBe(["Crates", "Pallets", "Parcels"]);

        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Drum), "Drums", ParcelPermissions.View, [])));
        try
        {
            entities.Sets.Select(s => s.EntitySet).ShouldBe(["Crates", "Drums", "Pallets", "Parcels"]);
            entities.Find("drums")!.EntityType.ShouldBe(typeof(Drum));
            entities.Find("Drum")!.EntitySet.ShouldBe("Drums");
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Drums"));
        }

        // gone with its set: no rule may watch a set the app no longer has
        entities.Sets.Select(s => s.EntitySet).ShouldBe(compiled);
        entities.Find("Drums").ShouldBeNull();
    }
}
