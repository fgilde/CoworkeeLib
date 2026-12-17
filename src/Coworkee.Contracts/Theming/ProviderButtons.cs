using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Theming;

/// <summary>What a sign-in provider button shows.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProviderButtons>))]
public enum ProviderButtons
{
    IconAndText,
    IconOnly,
    Text,
}

/// <summary>How a sign-in provider button is colored.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProviderButtonColors>))]
public enum ProviderButtonColors
{
    /// <summary>The theme's neutral button.</summary>
    Neutral,

    /// <summary>The provider's brand color.</summary>
    Brand,
}
