namespace Coworkee.VisualStudio.Core.Tests;

public sealed class ContextTargetTests
{
    private const string Root = "C:\\apps\\Shop";

    [Theory]
    [InlineData("src/Shop.Sales/Domain/Order.cs", "Sales")]
    [InlineData("src/Shop.Contracts/Sales/OrderDto.cs", "Sales")]
    [InlineData("src/Shop.Web.Client/Program.cs", null)]
    [InlineData("README.md", null)]
    [InlineData("src/Shop.Sales", "Sales")]
    [InlineData("src/Shop.Sales/Shop.Sales.csproj", "Sales")]
    [InlineData("src/Shop.Contracts/Crm", "Crm")]
    [InlineData("src/Shop.Contracts/Localization/de.json", null)]
    [InlineData("src/Shop.Contracts/IdsRequest.cs", null)]
    [InlineData("src/Shop.Contracts", null)]
    [InlineData("src/Shop.Infrastructure/Persistence/ShopDbContext.cs", null)]
    [InlineData("src/Shop.ServiceDefaults/Extensions.cs", null)]
    [InlineData("src/Shop.Widgets.Components/Tracking.razor", null)]
    [InlineData("src/Other.Sales/Domain/Order.cs", null)]
    [InlineData("tests/Shop.Api.Tests/OrdersTests.cs", null)]
    public void The_module_comes_from_the_selected_path(string relative, string? module) =>
        ContextTarget.ModuleOf(relative, Root, "Shop").ShouldBe(module);

    [Fact]
    public void Absolute_paths_inside_and_outside_the_solution()
    {
        ContextTarget.ModuleOf("C:\\apps\\shop\\src\\Shop.Sales\\Domain\\Order.cs", Root, "Shop").ShouldBe("Sales");
        ContextTarget.ModuleOf("C:\\elsewhere\\src\\Shop.Sales\\Order.cs", Root, "Shop").ShouldBeNull();
        ContextTarget.ModuleOf("bad|path", Root, "Shop").ShouldBeNull();
    }
}
