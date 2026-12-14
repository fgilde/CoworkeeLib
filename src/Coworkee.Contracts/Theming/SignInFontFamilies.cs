namespace Coworkee.Contracts.Theming;

/// <summary>The font families bundled with the account pages (<see cref="SignInLook.Font"/>).</summary>
public static class SignInFontFamilies
{
    public static IReadOnlyList<string> All { get; } = ["Inter", "Montserrat", "Roboto", "Open Sans", "Lato", "Poppins", "Source Sans 3", "Nunito"];

    public static bool IsKnown(string? name) => Canonical(name) is not null;

    /// <summary>The bundled family named <paramref name="name"/> (case ignored) as written in <see cref="All"/>, null when none is.</summary>
    public static string? Canonical(string? name) => All.FirstOrDefault(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
}
