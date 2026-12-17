using System.Runtime.CompilerServices;
using Coworkee.Contracts.Theming;

namespace Coworkee.Theming.Tests;

/// <summary>
/// The Keycloak theme's styles and script of three designs as they were before the sign-in blocks (Pins/keycloak-*): a design that sets none of the
/// blocks writes the same files. COWORKEE_WRITE_PINS=1 writes missing pins (only on a tree without the change).
/// </summary>
public sealed class KeycloakThemePinTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("keycloak-pins-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    public static TheoryData<string> Designs => ["default", "split", "glass"];

    [Theory]
    [MemberData(nameof(Designs))]
    public void A_design_without_new_blocks_writes_the_files_of_before(string name)
    {
        var design = name switch
        {
            "split" => new SignInDesign
            {
                Layout = SignInLayouts.Split, MediaUrl = "https://app.example/sea.jpg", MediaSide = SignInMediaSide.Left,
                PageFill = new SignInFill { Gradient = new SignInGradient { Stops = [new() { Color = "#000000", Position = 0 }, new() { Color = "primary", Position = 100 }] } },
                PanelFill = new SignInFill { Color = "rgb(10, 20, 30)" },
            },
            "glass" => new SignInDesign { Layout = SignInLayouts.Card, Surface = SignInSurface.Glass, Animation = SignInAnimation.Aurora, BackgroundUrl = "https://app.example/sky.jpg" },
            _ => new SignInDesign(),
        };
        KeycloakLoginTheme.Write(_root, "coworkee-pin", new KeycloakLoginThemeContent("Pin <App>", KeycloakLoginTheme.DefaultLight, KeycloakLoginTheme.DefaultDark)
        {
            LogoUrl = "https://app.example/logo.svg", Design = design,
        });

        var login = Path.Combine(_root, "coworkee-pin", "login", "resources");
        ShouldMatch(File.ReadAllText(Path.Combine(login, "css", "coworkee.css")), $"keycloak-{name}.css");
        ShouldMatch(File.ReadAllText(Path.Combine(login, "js", "coworkee.js")), $"keycloak-{name}.js");
    }

    private static void ShouldMatch(string actual, string name, [CallerFilePath] string source = "")
    {
        var file = Path.Combine(Path.GetDirectoryName(source)!, "Pins", name);
        actual = actual.ReplaceLineEndings("\n");
        // never on CI: a pin written there would pin whatever the change writes
        if (!File.Exists(file) && Environment.GetEnvironmentVariable("COWORKEE_WRITE_PINS") == "1" && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")))
        {
            File.WriteAllText(file, actual);
            return;
        }

        File.Exists(file).ShouldBeTrue($"the pin {name} is missing; write it on a tree without the change with COWORKEE_WRITE_PINS=1 (not on CI)");
        actual.ShouldBe(File.ReadAllText(file).ReplaceLineEndings("\n"), $"the file differs from the pin {name}");
    }
}
