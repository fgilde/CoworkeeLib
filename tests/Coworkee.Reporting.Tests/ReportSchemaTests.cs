using Coworkee.OData;
using Coworkee.Reporting.Querying;
using Coworkee.Reporting.Sources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace Coworkee.Reporting.Tests;

/// <summary>The schema between a change of the sets and the model that follows it, and a set named like a source of the app.</summary>
public sealed class ReportSchemaTests
{
    [Fact]
    public void A_source_read_before_the_new_model_is_published_is_built_again_with_it()
    {
        var registry = new ODataEntityRegistry();
        registry.AddOrReplace(new ODataEntityRegistration(typeof(Voucher), "Vouchers", null, []));
        var model = Model<Voucher>();
        var schema = new ReportSchema(registry, () => model, []);
        schema.Find("Vouchers")!.Fields.Select(f => f.Path).ShouldBe(["Id", "Code", "Amount"], ignoreOrder: true);

        // the registry has the new type, the model is still the one before: a publish adopts the sets first
        registry.AddOrReplace(new ODataEntityRegistration(typeof(NotedVoucher), "Vouchers", null, []));
        schema.Find("Vouchers")!.Fields.ShouldBeEmpty();

        model = Model<NotedVoucher>();
        schema.Find("Vouchers")!.Fields.Select(f => f.Path).ShouldBe(["Id", "Code", "Amount", "Note"], ignoreOrder: true);
    }

    [Fact]
    public void A_set_published_under_the_name_of_an_own_source_does_not_take_its_place()
    {
        var registry = new ODataEntityRegistry();
        var own = new ReportSourceRegistration<Tally>("Tallies", "Tallies", null, (_, _) => Task.FromResult<IEnumerable<Tally>>([]));
        var model = Model<Voucher>();
        var schema = new ReportSchema(registry, () => model, [own]);
        schema.Find("Tallies")!.RowType.ShouldBe(typeof(Tally));

        registry.AddOrReplace(new ODataEntityRegistration(typeof(Voucher), "tallies", null, []));

        schema.Find("Tallies")!.RowType.ShouldBe(typeof(Tally));
        schema.Find("tallies")!.Computed.ShouldBe(own);
        schema.All.Where(s => string.Equals(s.EntitySet, "Tallies", StringComparison.OrdinalIgnoreCase)).ShouldHaveSingleItem().RowType.ShouldBe(typeof(Tally));
    }

    [Fact]
    public void The_name_of_an_own_source_is_known_as_taken()
    {
        var services = new ServiceCollection()
            .AddReportSource<Tally>("Tallies", "Tallies", null, _ => [])
            .BuildServiceProvider();

        services.IsReportSource("tallies").ShouldBeTrue();
        services.IsReportSource("Vouchers").ShouldBeFalse();
    }

    private static IEdmModel Model<T>()
        where T : class
    {
        var builder = new ODataConventionModelBuilder();
        var type = builder.AddEntityType(typeof(T));
        type.HasKey(typeof(T).GetProperty("Id")!);
        builder.AddEntitySet("Vouchers", type);
        return builder.GetEdmModel();
    }
}

/// <summary>A row of an own source of the app.</summary>
public sealed class Tally
{
    public int Count { get; set; }
}
