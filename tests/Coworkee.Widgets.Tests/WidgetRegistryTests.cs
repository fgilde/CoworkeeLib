using System.Text.Json;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetRegistryTests
{
    [Fact]
    public void Defaults_and_anonymous()
    {
        var registry = new WidgetRegistry()
            .Add<EmitWidget>("cw-emit")
            .Add<PortWidget>("cw-port", o => o.Anonymous(submitRequires: WidgetAuth.Login).Title("Port").Group("Tracking").Description("Ports"));

        registry.All[0].Auth.ShouldBe(WidgetAuth.ApiKey | WidgetAuth.Login);
        registry.All[0].SubmitRequires.ShouldBe(WidgetAuth.None);
        registry.All[1].Auth.ShouldBe(WidgetAuth.Anonymous | WidgetAuth.ApiKey | WidgetAuth.Login);
        registry.All[1].SubmitRequires.ShouldBe(WidgetAuth.Login);
        registry.All[1].ShouldBe(registry.All[1] with { Tag = "cw-port", Component = typeof(PortWidget), Title = "Port", Group = "Tracking", Description = "Ports" });
        Should.Throw<InvalidOperationException>(() => registry.Add<ListWidget>("cw-emit"));
        Should.Throw<ArgumentException>(() => registry.Add<ListWidget>("list"));
    }

    [Fact]
    public void Library_events_stay_serializable_with_an_app_resolver()
    {
        var registry = new WidgetRegistry().UseJson(AppJson.Default);

        JsonSerializer.Serialize(new PortSelected("DEHAM"), registry.JsonOptions).ShouldBe("""{"code":"DEHAM"}""");
        JsonSerializer.Serialize(new WidgetConfig("https://api.example/", null, "de", "dark"), registry.JsonOptions)
            .ShouldBe("""{"apiBase":"https://api.example/","key":null,"culture":"de","theme":"dark","bff":false}""");
        JsonSerializer.Serialize(new Library.RowSelected("Products", "7", JsonSerializer.SerializeToElement(new { Id = 7 })), registry.JsonOptions)
            .ShouldBe("""{"set":"Products","id":"7","row":{"Id":7}}""");
        JsonSerializer.Serialize(new Library.SignedIn("Ann"), registry.JsonOptions).ShouldBe("""{"name":"Ann"}""");
        Should.Throw<NotSupportedException>(() => JsonSerializer.Serialize(new WidgetConfig("x", null, "de", "dark"),
            new JsonSerializerOptions { TypeInfoResolver = AppJson.Default }));
    }
}
