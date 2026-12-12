using System.Text.Json;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class ExistingEntityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static async Task<Solution> WithModuleAsync(TempFolder app, string line)
    {
        var solution = Solution.Find(app.Path);
        var result = CliApp.Build().Parse(line);
        (await ModuleCommand.AddAsync(solution, ModuleCommand.Read(result), Ct, FeatureOptions.EnumSpecs(result))).ShouldBe(0);
        return solution;
    }

    private static void ShouldReadBack(IReadOnlyList<PropertySpec> read, params string[] specs) =>
        read.Select(p => JsonSerializer.Serialize(p)).ShouldBe(specs.Select(s => JsonSerializer.Serialize(FeatureOptions.Property(s))));

    [Fact]
    public async Task A_generated_entity_reads_back_with_its_properties()
    {
        using var app = GenerationTests.MinimalApp();
        string[] specs = ["Number:string:required:20:unique", "Total:money", "Note:text", "Mail:email"];
        var solution = await WithModuleAsync(app, "module add Orders " + string.Join(' ', specs.Select(s => "--property " + s)));

        var entity = ExistingEntity.Read(solution, "Orders", "Order");

        ShouldReadBack(entity.Properties, specs);
        entity.Files.Plural.ShouldBe("Orders");
        entity.CodeGen.ShouldBeFalse();
        entity.Mapping.ShouldBe(MappingStrategy.Manual);
    }

    [Fact]
    public async Task Every_kind_of_property_reads_back_the_same()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithModuleAsync(app, "module add Crm --entity Customer --property Name:string:required:100");
        string[] specs =
        [
            "Number:string:required:50:unique", "Customer:ref=Crm.Customer:required:facet:onDelete=cascade", "Status:enum=OrderStatus:required:default=Paid:facet",
            "Total:money:required:default=9.5", "Price:money:precision=10:scale=4", "Weight:decimal:precision=12:scale=3", "Count:int", "Big:long", "Rate:double:default=1.5",
            "Due:dateOnly:label=Due date", "Pickup:timeOnly", "ShippedAt:dateTime", "Key:guid", "Contact:email:required", "Mail:email:100", "Site:url", "Note:text",
            "Gift:bool:required", "Express:bool", "Hidden:string:searchable=false", "Code:string:10:unique",
        ];
        await WithModuleAsync(app, "module add Sales --entity Order --mapping Mapperly --enum OrderStatus=Open,Paid " + string.Join(' ', specs.Select(s => $"--property \"{s}\"")));

        var entity = ExistingEntity.Read(solution, "Sales", "Order");

        ShouldReadBack(entity.Properties, specs);
        entity.Mapping.ShouldBe(MappingStrategy.Mapperly);
    }

    [Fact]
    public async Task An_unknown_entity_or_a_hand_written_class_fails()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithModuleAsync(app, "module add Orders");

        Should.Throw<CliException>(() => ExistingEntity.Read(solution, "Orders", "Coupon")).Message.ShouldContain("src/Shop.Orders/Domain/Coupon.cs");
        var domain = Path.Combine(app.Path, "src/Shop.Orders/Domain/Order.cs");
        File.WriteAllText(domain, File.ReadAllText(domain).Replace("public sealed class Order : AuditedEntity, IMultiTenant", "public class Order : AuditedEntity"));
        Should.Throw<CliException>(() => ExistingEntity.Read(solution, "Orders", "Order")).Message.ShouldContain("src/Shop.Orders/Domain/Order.cs: the class Order is not in the generated shape");
    }

    [Fact]
    public async Task A_property_of_a_type_the_generator_does_not_write_is_refused_but_removing_reads_it()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await WithModuleAsync(app, "module add Orders --property Number:string:required:20");
        var domain = Path.Combine(app.Path, "src/Shop.Orders/Domain/Order.cs");
        var text = File.ReadAllText(domain);
        var at = text.IndexOf("    public string Number", StringComparison.Ordinal);
        File.WriteAllText(domain, text.Insert(at, "    public float Ratio { get; set; }\n\n"));

        Should.Throw<CliException>(() => ExistingEntity.Read(solution, "Orders", "Order")).Message.ShouldContain("Ratio has the type float");
        ExistingEntity.Read(solution, "Orders", "Order", strict: false).Name.ShouldBe("Order");
    }
}
