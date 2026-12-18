using System.Net.Http.Json;
using Coworkee.Contracts.Reporting;
using Coworkee.Domain;
using Coworkee.OData;

namespace Coworkee.Reporting.Tests;

/// <summary>Sets added and replaced while the app runs (<see cref="ODataRuntime.ApplyAsync"/>) are report sources with the fields they have now.</summary>
public sealed class RuntimeSetTests(ReportingApp app) : ReportingTestBase(app)
{
    [Fact]
    public async Task A_set_added_at_runtime_has_its_fields()
    {
        (await SourcesAsync()).ShouldNotContain(s => s.EntitySet == "Vouchers");

        await ODataRuntime.ApplyAsync(App.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Voucher), "Vouchers", ReportingApp.ViewSales, [])));
        try
        {
            var source = (await SourcesAsync()).Single(s => s.EntitySet == "Vouchers");
            source.Computed.ShouldBeFalse();
            source.Fields.Select(f => f.Path).ShouldBe(["Id", "Code", "Amount"], ignoreOrder: true);
        }
        finally
        {
            await ODataRuntime.ApplyAsync(App.App.Services, sets => sets.Remove("Vouchers"));
        }

        (await SourcesAsync()).ShouldNotContain(s => s.EntitySet == "Vouchers");
    }

    [Fact]
    public async Task A_replaced_set_shows_its_new_field()
    {
        await ODataRuntime.ApplyAsync(App.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Voucher), "Vouchers", ReportingApp.ViewSales, [])));
        try
        {
            // read once: the source of the set is built
            (await SourcesAsync()).Single(s => s.EntitySet == "Vouchers").Fields.ShouldNotContain(f => f.Path == "Note");

            // the set gets another type, as a schema does with a new property
            await ODataRuntime.ApplyAsync(App.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(NotedVoucher), "Vouchers", ReportingApp.ViewSales, [])));

            (await SourcesAsync()).Single(s => s.EntitySet == "Vouchers").Fields.Select(f => f.Path).ShouldBe(["Id", "Code", "Amount", "Note"], ignoreOrder: true);
        }
        finally
        {
            await ODataRuntime.ApplyAsync(App.App.Services, sets => sets.Remove("Vouchers"));
        }
    }

    private async Task<List<ReportSourceDto>> SourcesAsync() => (await Admin.GetFromJsonAsync<List<ReportSourceDto>>("/api/v1/reports/sources", Ct))!;
}

/// <summary>No set of the app's code: the tests add the set <c>Vouchers</c> while the app runs. Only its fields are read, it has no table.</summary>
public sealed class Voucher : Entity
{
    public required string Code { get; set; }

    public decimal Amount { get; set; }
}

/// <summary>The type the set <c>Vouchers</c> is replaced with: one field more.</summary>
public sealed class NotedVoucher : Entity
{
    public required string Code { get; set; }

    public decimal Amount { get; set; }

    public string? Note { get; set; }
}
