using System.Text.RegularExpressions;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

/// <summary>
/// The demo schemas of the dynamicEntities option (with samples) must not take a name of the app's own entities: the library refuses a schema whose
/// key or entity set repeats a compiled entity's ("The name 'Customer' is taken already."), so the seed of an app with a Customer failed.
/// </summary>
public sealed partial class DemoSchemaNameTests
{
    private static string Template(params string[] path) =>
        File.ReadAllText(Path.Combine([Dotnet.RepositoryRoot(), "templates", "Coworkee.Templates", "content", "CoworkeeApp", .. path]));

    [Fact]
    public void The_demo_schemas_take_no_name_an_entity_of_a_starter_spec_has()
    {
        var demo = Template("src", "MyApp.Infrastructure", "DemoSchemas.cs");
        var names = Declared().Matches(demo).Select(m => m.Groups["name"].Value).ToList();
        names.ShouldBe(["DemoCustomer", "DemoCustomers", "DemoMove", "DemoMoves"]);

        var taken = SpecGallery.All.SelectMany(e => SpecGallery.Read(e.Id).Modules).SelectMany(m => m.Entities)
            .SelectMany(e => new[] { e.Name, e.PluralName }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        taken.ShouldContain("Customer");
        names.Where(taken.Contains).ShouldBeEmpty();
    }

    [Fact]
    public void Seed_records_permissions_and_tests_of_the_template_use_the_demo_names()
    {
        Template("src", "MyApp.Migrations", "DemoRecords.cs").ShouldContain("Set(\"DemoCustomers\")");
        Template("src", "MyApp.Migrations", "DemoRecords.cs").ShouldContain("Set(\"DemoMoves\")");
        Template("src", "MyApp.Migrations", "DemoSeed.cs").ShouldContain("DynamicEntitiesPermissions.View(\"DemoCustomer\")");
        Template("tests", "MyApp.Api.Tests", "DemoSchemaTests.cs").ShouldNotContain("\"/odata/Moves");
    }

    [GeneratedRegex("""\.(?:Schema|EntitySet)\("(?<name>[^"]+)"\)?""")]
    private static partial Regex Declared();
}
