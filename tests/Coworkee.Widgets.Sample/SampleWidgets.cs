using System.Text.Json.Serialization;
using Coworkee.Widgets.Library;

namespace Coworkee.Widgets.Sample;

/// <summary>The widgets of the sample app: the library's and a picker that drives a list in its group. Both work anonymously, on static data.</summary>
public static class SampleWidgets
{
    public static void Register(WidgetRegistry w) => w
        .AddLibraryWidgets()
        .UseJson(SampleJson.Default)
        .Add<SamplePicker>("cw-sample-picker", o => o.Anonymous().Title("Sample picker").Group("Sample")
            .Description("Picks a category; the lists of its group show it.").Emits<CategorySelected>())
        .Add<SampleList>("cw-sample-list", o => o.Anonymous().Title("Sample list").Group("Sample")
            .Description("Items of the category picked in its group, with a menu."));

    /// <summary>The items of the sample list.</summary>
    internal static readonly SampleItem[] Items =
    [
        new("Apple", "Fruit", 1.2m), new("Banana", "Fruit", 0.5m), new("Cherry", "Fruit", 4m),
        new("Milk", "Dairy", 1m), new("Cheese", "Dairy", 3.5m), new("Butter", "Dairy", 2.2m),
        new("Carrot", "Vegetables", 0.8m), new("Leek", "Vegetables", 1.5m), new("Pea", "Vegetables", 0.3m),
    ];
}

internal sealed record SampleItem(string Name, string Category, decimal Price);

/// <summary>The picker chose <paramref name="Category"/> (DOM event <c>category-selected</c>); <c>All</c> is every category.</summary>
public sealed record CategorySelected(string Category);

public enum SampleSort { Name, Price }

[JsonSerializable(typeof(CategorySelected))]
public sealed partial class SampleJson : JsonSerializerContext;
