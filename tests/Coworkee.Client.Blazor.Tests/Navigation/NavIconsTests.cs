using System.Reflection;
using Coworkee.Client.Blazor.Navigation;
using MudBlazor;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NavIconsTests
{
    private const string Fallback = "fallback";

    public static TheoryData<string> Malicious =>
    [
        """<path d="M0 0h24v24H0z" onclick="alert(1)"/>""",
        """<path d="M0 0" onload = "alert(1)"/>""",
        """<script>alert(1)</script>""",
        """<image href="https://evil.test/x.png"/>""",
        """<use xlink:href="#x"/>""",
        """<use href="#x"/>""",
        """<foreignObject><div>x</div></foreignObject>""",
        """<a href="javascript:alert(1)"><path d="M0 0"/></a>""",
        """<path d="M0 0" style="background:url(javascript:alert(1))"/>""",
        """<path d="javascript:alert(1)"/>""",
        """<g><path d="M0 0"/></g><img src=x onerror=alert(1)>""",
        """<path d="M0 0"/>text outside""",
        """<svg onload="alert(1)"><path d="M0 0"/></svg>""",
        """<animate attributeName="href" to="javascript:alert(1)"/>""",
        """<path d="M0 0"/><""",
    ];

    [Theory]
    [MemberData(nameof(Malicious))]
    public void Markup_that_is_not_a_plain_shape_falls_back(string icon) => NavIcons.Safe(icon, Fallback).ShouldBe(Fallback);

    [Fact]
    public void Empty_falls_back_and_a_font_icon_name_stays()
    {
        NavIcons.Safe(null, Fallback).ShouldBe(Fallback);
        NavIcons.Safe(" ", Fallback).ShouldBe(Fallback);
        NavIcons.Safe("fas fa-home", Fallback).ShouldBe("fas fa-home");
    }

    [Theory]
    [InlineData("HelpOutline")]
    [InlineData("helpoutline")]
    [InlineData("Outlined.HelpOutline")]
    [InlineData("Icons.Material.Outlined.HelpOutline")]
    [InlineData("@MudBlazor.Icons.Material.Outlined.HelpOutline")]
    public void A_material_icon_name_draws_its_svg(string name) => NavIcons.Safe(name, Fallback).ShouldBe(Icons.Material.Outlined.HelpOutline);

    [Fact]
    public void Other_styles_resolve_and_a_word_that_names_no_icon_falls_back_instead_of_drawing_nothing()
    {
        NavIcons.Safe("Filled.Help", Fallback).ShouldBe(Icons.Material.Filled.Help);
        NavIcons.Safe("Material.TwoTone.Home", Fallback).ShouldBe(Icons.Material.TwoTone.Home);
        // as a CSS class a bare word drew a blank square
        NavIcons.Safe("HelpOutlined", Fallback).ShouldBe(Fallback);
        NavIcons.Safe("Brands.Help", Fallback).ShouldBe(Fallback);
        NavIcons.Safe("bi bi-house", Fallback).ShouldBe("bi bi-house");
        NavIcons.Safe("material-symbols-outlined", Fallback).ShouldBe("material-symbols-outlined");
    }

    [Fact]
    public void MudBlazor_icons_pass_unchanged_but_the_three_with_a_style_a_use_or_broken_markup()
    {
        NavIcons.Safe(Icons.Material.Outlined.Link, Fallback).ShouldBe(Icons.Material.Outlined.Link);

        var icons = IconsOf(typeof(Icons)).ToList();

        icons.Count.ShouldBeGreaterThan(1000);
        icons.Where(i => NavIcons.Safe(i.Value, Fallback) != i.Value).Select(i => i.Name).ShouldBe(
        [
            "MudBlazor.Icons+Custom+Uncategorized.ChessBishop", // a stray ">" after the path
            "MudBlazor.Icons+Material+Filled.ScreenSearchDesktop", // style="fill:none"
            "MudBlazor.Icons+Material+TwoTone.MedicationLiquid", // defs, use and xlink:href
        ], ignoreOrder: true);
    }

    private static IEnumerable<(string Name, string Value)> IconsOf(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(string)).Select(f => ($"{type.FullName}.{f.Name}", (string)f.GetValue(null)!))
            .Concat(type.GetNestedTypes().SelectMany(IconsOf));
}
