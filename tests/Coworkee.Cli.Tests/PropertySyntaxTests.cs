using System.Text.Json;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class PropertySyntaxTests
{
    public static TheoryData<string> Specs =>
    [
        "Number:string:required:50:unique",
        "Total:money",
        "Status:enum=OrderStatus:default=Open:facet",
        "Customer:ref=Crm.Customer:onDelete=cascade:required",
        "Note:text",
        "Site:url",
        "Price:decimal:precision=12:scale=3",
        "Name:string:display:searchable",
        "Owner:ref=Customer:referenceDisplay=Code:inverse=Orders:onDelete=setNull:label=Owner name",
        "Hidden:string:searchable=false",
    ];

    [Theory]
    [MemberData(nameof(Specs))]
    public void Formatted_properties_parse_back_to_the_same_spec(string text)
    {
        var spec = FeatureOptions.Property(text);

        var again = FeatureOptions.Property(PropertySyntax.Format(spec));

        JsonSerializer.Serialize(again).ShouldBe(JsonSerializer.Serialize(spec));
    }

    [Fact]
    public void A_colon_in_a_label_or_default_survives_the_round_trip()
    {
        var spec = new PropertySpec { Name = "Start", Label = "Start: time", Default = "08:00" };

        var text = PropertySyntax.Format(spec);
        var again = FeatureOptions.Property(text);

        text.ShouldBe(@"Start:string:default=08\:00:label=Start\: time");
        (again.Label, again.Default).ShouldBe(("Start: time", "08:00"));
    }

    [Fact]
    public void Formatting_writes_the_type_in_lower_camel_case_after_the_name()
    {
        PropertySyntax.Format(FeatureOptions.Property("At:DATETIME:required")).ShouldBe("At:dateTime:required");
        PropertySyntax.Format(FeatureOptions.Property("Number:required:50:unique")).ShouldBe("Number:string:required:50:unique");
    }

    [Fact]
    public void Entity_paths_match_the_generated_files()
    {
        var order = new EntitySpec
        {
            Name = "Order",
            Properties = [new PropertySpec { Name = "Number", Required = true, MaxLength = 50 }, new PropertySpec { Name = "Site", Type = PropertyType.Url }],
            Workflow = new WorkflowSpec { Initial = "Open", Transitions = [new WorkflowTransitionSpec { Name = "Close", From = ["Open"], To = "Closed" }] },
        };
        var files = new EntityFiles("Shop", "Sales", "Order", "Orders");

        FeatureWriter.Files(new EntityModel("Shop", "Sales", order, MappingStrategy.Manual)).Select(f => f.Path).ShouldBeSubsetOf(files.All);
        files.FeaturesFolder.ShouldBe("src/Shop.Sales/Features/Orders");
        files.ModuleClass.ShouldBe("src/Shop.Sales/ShopSalesModule.cs");
        files.Permissions.ShouldBe("src/Shop.Contracts/Sales/SalesPermissions.Orders.cs");
        files.All.ShouldNotContain(files.FeaturesFolder);
        files.All.ShouldNotContain(files.ModuleClass);
    }
}
