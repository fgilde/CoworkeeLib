using System.Security.Cryptography;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Tests;

public sealed class EntityPropertyTests
{
    private const string Orders = "module add Orders --property Number:string:required:20 --property Total:decimal";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static Dictionary<string, string> Hashes(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(root, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));

    internal static string Read(TempFolder app, string path) => File.ReadAllText(Path.Combine(app.Path, path)).ReplaceLineEndings("\n");

    internal static async Task<EditPlan> AddAsync(Solution solution, string module, string entity, string spec, bool write = true, params string[] enums)
    {
        var plan = await PropertyEdits.AddAsync(solution, ExistingEntity.Read(solution, module, entity), FeatureOptions.Property(spec), [.. enums.Select(FeatureOptions.EnumSpec)], Ct);
        if (write)
        {
            await plan.WriteAsync(Ct);
        }

        return plan;
    }

    // what the property verbs write is what module add writes for the same properties: compared file by file with an app generated in one go
    internal static async Task ShouldMatchAFreshModuleAsync(TempFolder app, string module, string entity, string[] lines, bool usings = true)
    {
        using var fresh = GenerationTests.MinimalApp();
        foreach (var line in lines)
        {
            await ExistingEntityTests.WithModuleAsync(fresh, line);
        }

        var files = ExistingEntity.Read(Solution.Find(fresh.Path), module, entity).Files;
        var compared = files.All.Append(files.ModuleClass).Where(p => File.Exists(Path.Combine(fresh.Path, p))).ToList();
        compared.Count.ShouldBeGreaterThan(14);
        foreach (var path in compared)
        {
            Code(app, path, usings).ShouldBe(Code(fresh, path, usings), path);
        }

        files.All.Where(p => !File.Exists(Path.Combine(fresh.Path, p))).ShouldAllBe(p => !File.Exists(Path.Combine(app.Path, p)));
    }

    // change and remove leave usings alone: hand-written code of the file may still need them
    private static string Code(TempFolder app, string path, bool usings) =>
        usings ? Read(app, path) : string.Join('\n', Read(app, path).Split('\n').Where(l => !l.StartsWith("using ", StringComparison.Ordinal)));

    [Fact]
    public async Task Property_add_changes_every_generated_file_of_the_entity()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);

        var plan = await AddAsync(solution, "Orders", "Order", "Note:string:100");

        var note = FeatureOptions.Property("Note:string:100");
        Read(app, "src/Shop.Orders/Domain/Order.cs").ShouldContain(EntityModel.Settable(note));
        Read(app, "src/Shop.Contracts/Orders/OrderDto.cs").ShouldContain(", string? Note)");
        Read(app, "src/Shop.Orders/Persistence/OrderModelContributor.cs").ShouldContain("entity.Property(e => e.Note).HasMaxLength(100);");
        Read(app, "src/Shop.Orders/Features/Orders/AddEditOrder.cs").ShouldContain(CommandFiles.Assignment(note).ReplaceLineEndings("\n"));
        Read(app, "src/Shop.Orders/Features/Orders/OrderMapping.cs").ShouldContain("entity.Total, entity.Note)");
        Read(app, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor.cs").ShouldContain("nameof(OrderDto.Note)");
        Read(app, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor.cs").ShouldContain("Note = item.Note");
        Read(app, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor.cs").ShouldContain(".WithOrder(2)");
        Read(app, "src/Shop.Orders/ShopOrdersModule.cs").ShouldContain("s.Fields(e => e.Number, e => e.Note)");
        plan.Lines(false).ShouldContain("changed src/Shop.Orders/Domain/Order.cs: property");
        plan.Lines(false).ShouldNotContain(l => l.StartsWith("not changed", StringComparison.Ordinal));
        await ShouldMatchAFreshModuleAsync(app, "Orders", "Order", [Orders + " --property Note:string:100"]);
    }

    [Fact]
    public async Task Every_kind_of_property_added_one_by_one_matches_a_fresh_module()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, "module add Crm --entity Customer --property Name:string:required:100");
        await ExistingEntityTests.WithModuleAsync(app, Orders);
        string[] specs =
        [
            "Code:string:required:10:unique", "Customer:ref=Crm.Customer:required:facet:onDelete=cascade", "Status:enum=OrderStatus:required:default=Paid:facet", "Price:money:required",
            "Weight:decimal:precision=12:scale=3", "Due:dateOnly:label=Due date", "ShippedAt:dateTime", "Contact:email", "Site:url", "Note:text", "Gift:bool:required", "Express:bool",
        ];

        foreach (var spec in specs)
        {
            var plan = await AddAsync(solution, "Orders", "Order", spec, true, "OrderStatus=Open,Paid");
            plan.Lines(false).ShouldNotContain(l => l.StartsWith("not changed", StringComparison.Ordinal), spec);
        }

        File.ReadAllText(Path.Combine(app.Path, "src/Shop.Orders/Shop.Orders.csproj")).ShouldContain("..\\Shop.Crm\\Shop.Crm.csproj");
        File.Exists(Path.Combine(app.Path, "src/Shop.Contracts/Enums/OrderStatus.cs")).ShouldBeTrue();
        await ShouldMatchAFreshModuleAsync(app, "Orders", "Order", ["module add Crm --entity Customer --property Name:string:required:100", $"{Orders} --enum OrderStatus=Open,Paid " + string.Join(' ', specs.Select(s => $"--property \"{s}\""))]);
    }

    [Theory]
    [InlineData("entity property add Orders Order Note:string:100 --dry-run", true)]
    [InlineData("entity property add Orders Order Status:enum=OrderStatus --enum OrderStatus=Open,Paid", true)]
    [InlineData("entity property add Order-s Order Note", false)]
    [InlineData("entity property add Orders Order", false)]
    public void The_property_verbs_parse_their_arguments(string line, bool valid) =>
        CliApp.Build().Parse(line).Errors.Count.ShouldBe(valid ? 0 : 1);

    [Fact]
    public async Task Property_add_dry_run_changes_nothing_and_lists_the_files()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var before = Hashes(app.Path);

        var plan = await AddAsync(solution, "Orders", "Order", "Note:string:100", write: false);

        Hashes(app.Path).ShouldBe(before);
        plan.Lines(true).ShouldContain("would change src/Shop.Orders/Domain/Order.cs: property");
        plan.Lines(true).ShouldNotContain(l => l.StartsWith("changed ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_hand_edited_page_is_reported_and_left_alone()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var page = Path.Combine(app.Path, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor");
        File.WriteAllText(page, "@page \"/orders/orders\"\n<p>Orders</p>\n");

        var plan = await AddAsync(solution, "Orders", "Order", "Note:string:100");

        plan.Lines(false).ShouldContain("not changed src/Shop.Web.Client/Pages/Orders/OrdersPage.razor: page column: not found");
        File.ReadAllText(page).ShouldBe("@page \"/orders/orders\"\n<p>Orders</p>\n");
        Read(app, "src/Shop.Orders/Domain/Order.cs").ShouldContain("public string? Note { get; set; }");
    }

    [Fact]
    public async Task An_ambiguous_match_changes_nothing_at_that_place()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var code = Path.Combine(app.Path, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor.cs");
        const string Number = "        meta.Property(p => p.Number).WithLabel(L[\"Number\"]).WithOrder(0);\n";
        File.WriteAllText(code, File.ReadAllText(code).ReplaceLineEndings("\n").Replace(Number, Number + Number, StringComparison.Ordinal));

        var plan = await AddAsync(solution, "Orders", "Order", "Note:string:100");

        plan.Lines(false).ShouldContain("not changed src/Shop.Web.Client/Pages/Orders/OrdersPage.razor.cs: edit form field: found 2 times");
        var changed = Read(app, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor.cs");
        changed.ShouldContain(Number + Number);
        changed.ShouldNotContain("meta.Property(p => p.Note)");
        changed.ShouldContain("nameof(OrderDto.Note)", customMessage: "the other places of the file are changed");
        Read(app, "src/Shop.Orders/Domain/Order.cs").ShouldContain("public string? Note { get; set; }");
    }

    [Fact]
    public async Task Adding_an_existing_property_fails_without_changes()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var before = Hashes(app.Path);

        await Should.ThrowAsync<CliException>(() => AddAsync(solution, "Orders", "Order", "Total:money"));
        await Should.ThrowAsync<CliException>(() => AddAsync(solution, "Orders", "Order", "Status:enum=Missing"));

        Hashes(app.Path).ShouldBe(before);
    }

    [Fact]
    public async Task A_reference_property_adds_navigation_lookup_and_project_reference()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, "module add Crm --entity Customer");
        await ExistingEntityTests.WithModuleAsync(app, Orders);

        await AddAsync(solution, "Orders", "Order", "Customer:ref=Crm.Customer");

        Read(app, "src/Shop.Orders/Domain/Order.cs").ShouldContain("public Customer? Customer { get; set; }");
        Read(app, "src/Shop.Orders/Domain/Order.cs").ShouldContain("using Shop.Crm.Domain;");
        Read(app, "src/Shop.Orders/Shop.Orders.csproj").ShouldContain("..\\Shop.Crm\\Shop.Crm.csproj");
        Read(app, "src/Shop.Orders/Persistence/OrderModelContributor.cs").ShouldContain("entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Restrict);");
        Read(app, "src/Shop.Orders/Features/Orders/AddEditOrder.cs").ShouldContain("var referencedCustomer = command.Request.CustomerId is { } customerId");
        Read(app, "src/Shop.Contracts/Orders/OrderDto.cs").ShouldContain("Guid? CustomerId, OrderDto.CustomerReference? Customer)\n{\n    public sealed record CustomerReference(Guid Id, string? Name);\n}");
        Read(app, "src/Shop.Web.Client/Pages/Orders/OrdersPage.razor").ShouldContain("EntitySet=\"Orders\" Expand=\"Customer\"");
        await Should.ThrowAsync<CliException>(() => AddAsync(solution, "Crm", "Customer", "Order:ref=Orders.Order"));
    }

    [Fact]
    public async Task A_hand_written_domain_class_fails_without_changes()
    {
        using var app = GenerationTests.MinimalApp();
        var solution = await ExistingEntityTests.WithModuleAsync(app, Orders);
        var domain = Path.Combine(app.Path, "src/Shop.Orders/Domain/Order.cs");
        File.WriteAllText(domain, File.ReadAllText(domain).Replace("    public Guid TenantId { get; set; }", "    public Guid TenantId { get; set; }\n\n    public Guid TenantId { get; set; }", StringComparison.Ordinal));
        var before = Hashes(app.Path);

        (await Should.ThrowAsync<CliException>(() => AddAsync(solution, "Orders", "Order", "Note:string"))).Message.ShouldContain("found 2 times");

        Hashes(app.Path).ShouldBe(before);
        File.WriteAllText(domain, "namespace Shop.Orders.Domain;\n\npublic class Order\n{\n}\n");
        before = Hashes(app.Path);
        await Should.ThrowAsync<CliException>(() => AddAsync(solution, "Orders", "Order", "Note:string"));
        Hashes(app.Path).ShouldBe(before);
    }
}
