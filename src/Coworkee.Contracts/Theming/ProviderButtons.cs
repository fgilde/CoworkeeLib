namespace Coworkee.Contracts.Theming;

/// <summary>What a sign-in provider button shows.</summary>
public enum ProviderButtons
{
    IconAndText,
    IconOnly,
    Text,
}

/// <summary>How a sign-in provider button is colored.</summary>
public enum ProviderButtonColors
{
    /// <summary>The theme's neutral button.</summary>
    Neutral,

    /// <summary>The provider's brand color.</summary>
    Brand,
}
