namespace Coworkee.Contracts.Identity;

/// <summary>What a user field holds; the stored JSON value follows it (<see cref="UserFieldValues"/>).</summary>
public enum UserFieldType
{
    Text,
    MultilineText,
    Number,
    Date,
    Boolean,
    Choice,
    Country,
    Phone,
    Email,
    Url,
    Consent,
}

/// <summary>Whether registration and the completion of an external sign-up ask for a field.</summary>
public enum UserFieldRegistration
{
    Hidden,
    Optional,
    Required,
}

/// <summary>The registration step a field shows on.</summary>
public enum UserFieldStep
{
    Profile,
    Account,
}

/// <summary>What users do with a field on their own profile.</summary>
public enum UserFieldProfile
{
    Editable,
    ReadOnly,
    Hidden,
}

/// <summary>Where a field is defined: the library's built-in user properties, the app's code (AddUserFields) or the admin page.</summary>
public enum UserFieldSource
{
    BuiltIn,
    Code,
    Ui,
}

/// <summary>Who sets values, which decides the rules (<see cref="UserFieldRules.Check"/>).</summary>
public enum UserFieldEditor
{
    /// <summary>The registration and the completion of an external sign-up: the step's fields, required ones must be filled.</summary>
    Registration,

    /// <summary>The user on his own profile: read-only fields stay, required ones cannot be cleared, consents are his to give.</summary>
    Self,

    /// <summary>An administrator: no required fields, no consents.</summary>
    Admin,

    /// <summary>An import: like <see cref="Admin"/>, but restores consents recorded in the export's form.</summary>
    Import,
}

public sealed record UserFieldChoice(string Value, string Label);

/// <summary>A stored consent: whether the user accepted, when and which version of the text.</summary>
public sealed record ConsentValue(bool Accepted, DateTimeOffset At, int Version);

/// <summary>A field of the user profile: built-in (first name, address, ...), from the app's code or added on the admin page.</summary>
/// <param name="Key">camelCase name of the value in <c>Properties</c> (or of the built-in column).</param>
/// <param name="Label">Text key of the label; a consent marks its link text in square brackets.</param>
public sealed record UserFieldDefinition(string Key, string Label, UserFieldType Type)
{
    public string? Description { get; init; }

    public int Order { get; init; }

    /// <summary>The user may not leave it empty himself: the own profile cannot clear it, a required consent gates the sign-in.</summary>
    public bool Required { get; init; }

    public int? MaxLength { get; init; }

    public decimal? Min { get; init; }

    public decimal? Max { get; init; }

    public IReadOnlyList<UserFieldChoice> Choices { get; init; } = [];

    public UserFieldRegistration Registration { get; init; }

    public UserFieldStep Step { get; init; }

    public UserFieldProfile Profile { get; init; }

    /// <summary>A column in the user table of the admin.</summary>
    public bool AdminColumn { get; init; }

    /// <summary>Name of the claim in the tokens; null adds none.</summary>
    public string? Claim { get; init; }

    /// <summary>The document a consent refers to: a relative or https address.</summary>
    public string? Link { get; init; }

    /// <summary>Version of a consent's text: raising it asks every user to accept again.</summary>
    public int Version { get; init; } = 1;

    /// <summary>
    /// Whether a required consent also asks the users who are already signed up, at their next sign-in and after each raised version. False asks it
    /// only on the registration, so users imported or signed up before are not stopped.
    /// </summary>
    public bool AskExistingUsers { get; init; } = true;

    public UserFieldSource Source { get; init; }

    /// <summary>Text key shown when a required value is missing; null shows "Fill in {0}.".</summary>
    public string? RequiredMessage { get; init; }

    /// <summary>
    /// The definition with its invariants: a required field is asked as required where registration asks it, consents have no length, range or choices,
    /// text types without a maximum length get their default.
    /// </summary>
    public UserFieldDefinition Normalized() => this with
    {
        Registration = Required && Registration == UserFieldRegistration.Optional ? UserFieldRegistration.Required : Registration,
        MaxLength = Type == UserFieldType.Consent ? null : MaxLength ?? DefaultMaxLength(Type),
        Min = Type == UserFieldType.Consent ? null : Min,
        Max = Type == UserFieldType.Consent ? null : Max,
        Choices = Type == UserFieldType.Consent ? [] : Choices,
    };

    /// <summary>The maximum length of the text types without one of their own; null for the other types.</summary>
    public static int? DefaultMaxLength(UserFieldType type) => type switch
    {
        UserFieldType.Text => 200,
        UserFieldType.MultilineText => 2000,
        UserFieldType.Phone => 50,
        UserFieldType.Email => 256,
        UserFieldType.Url => 500,
        _ => null,
    };

    /// <summary>Whether the value is a string the length and the text rules apply to.</summary>
    public bool IsText => Type is UserFieldType.Text or UserFieldType.MultilineText or UserFieldType.Phone or UserFieldType.Email or UserFieldType.Url;
}

/// <summary>A field on the admin page.</summary>
/// <param name="Default">The built-in or code definition before the admin's changes; null for fields added on the admin page.</param>
/// <param name="Overridden">The property names the admin changed.</param>
public sealed record UserFieldAdminDto(UserFieldDefinition Field, UserFieldDefinition? Default, IReadOnlyList<string> Overridden, bool Archived);

/// <summary>The keys of the user fields in their new order.</summary>
public sealed record UserFieldOrderRequest(IReadOnlyList<string> Keys);

/// <summary>A field as the admin page sends it.</summary>
public sealed record UserFieldRequest(
    string Key,
    string Label,
    UserFieldType Type,
    string? Description,
    int? Order,
    bool Required,
    int? MaxLength,
    decimal? Min,
    decimal? Max,
    IReadOnlyList<UserFieldChoice>? Choices,
    UserFieldRegistration Registration,
    UserFieldStep Step,
    UserFieldProfile Profile,
    bool AdminColumn,
    string? Claim,
    string? Link,
    int Version = 1,
    bool AskExistingUsers = true);
