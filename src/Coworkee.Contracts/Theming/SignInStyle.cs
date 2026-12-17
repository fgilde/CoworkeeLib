using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Theming;

/// <summary>The form's surface in the card and spotlight layouts.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInSurface>))]
public enum SignInSurface
{
    Solid,

    /// <summary>Frosted glass over the page background.</summary>
    Glass,
}

/// <summary>Motion behind the form.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInAnimation>))]
public enum SignInAnimation
{
    None,

    /// <summary>Blurred fields of the page fill's colors (else the theme's) that drift slowly; still with reduced motion.</summary>
    Aurora,
}

/// <summary>Size of the logo in the minimal layout.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInLogoSize>))]
public enum SignInLogoSize
{
    Small,
    Medium,
    Large,
}

[JsonConverter(typeof(JsonStringEnumConverter<SignInGradientKind>))]
public enum SignInGradientKind
{
    Linear,
    Radial,
    Conic,
}

/// <summary>Where the labels of the account pages' fields sit.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInFieldStyle>))]
public enum SignInFieldStyle
{
    /// <summary>The label above the field (the look before this option).</summary>
    Stacked,

    /// <summary>The label small inside the top of the field.</summary>
    Floating,

    /// <summary>The label in a column left of the field, filled fields without border; one column on small screens.</summary>
    Inline,
}

/// <summary>Corners of cards, fields and buttons on the account pages.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInCorners>))]
public enum SignInCorners
{
    /// <summary>The theme's radius (the look before this option).</summary>
    Round,

    /// <summary>4 pixels.</summary>
    Soft,

    /// <summary>No rounding.</summary>
    Square,
}

/// <summary>Where the logo of the account pages sits.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInLogoPlacement>))]
public enum SignInLogoPlacement
{
    /// <summary>Above the form (the look before this option).</summary>
    Card,

    /// <summary>Top left of the page, outside the form.</summary>
    PageTopLeft,
}

/// <summary>How the account pages offer a choice of language.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInLanguageSwitch>))]
public enum SignInLanguageSwitch
{
    /// <summary>No choice (the look before this option).</summary>
    Hidden,

    /// <summary>A globe that opens the list of languages.</summary>
    Globe,

    /// <summary>The languages as a row of links.</summary>
    List,
}

/// <summary>Where the sign-in provider buttons sit on the sign-in page.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SignInProviderPlacement>))]
public enum SignInProviderPlacement
{
    /// <summary>Above the password form (the look before this option).</summary>
    Above,

    /// <summary>Below the password form, after "Or sign in with".</summary>
    Below,
}
