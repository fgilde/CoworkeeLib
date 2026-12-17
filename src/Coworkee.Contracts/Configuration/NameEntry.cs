namespace Coworkee.Contracts.Configuration;

/// <summary>How registration asks for the name; written by name in the app configuration.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<NameEntry>))]
public enum NameEntry
{
    /// <summary>A field for the first and one for the last name (the default).</summary>
    Separate,

    /// <summary>One "Full name" field, split at its first blank into first and last name.</summary>
    Single,
}
