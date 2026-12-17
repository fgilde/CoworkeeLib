namespace Coworkee.Contracts.Identity;

/// <summary>The user properties of the library as field definitions: they map to the user's columns, not to <c>Properties</c>.</summary>
public static class BuiltInUserFields
{
    public const string FirstName = "firstName";
    public const string LastName = "lastName";
    public const string PhoneNumber = "phoneNumber";
    public const string Street = "street";
    public const string ZipCode = "zipCode";
    public const string City = "city";
    public const string Country = "country";

    private const string AddressMessage = "Enter your complete address.";

    public static IReadOnlyList<string> Keys { get; } = [FirstName, LastName, PhoneNumber, Street, ZipCode, City, Country];

    public static bool IsBuiltIn(string key) => Keys.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The definitions with today's registration: first and last name required, the phone optional, the address required with
    /// <c>RegistrationOptions.RequireAddress</c> and not asked without it.
    /// </summary>
    public static IReadOnlyList<UserFieldDefinition> Defaults(bool requireAddress)
    {
        var address = requireAddress ? UserFieldRegistration.Required : UserFieldRegistration.Hidden;
        return
        [
            Field(FirstName, "First name", -20, 100, UserFieldRegistration.Required, "Enter your first name."),
            Field(LastName, "Last name", -10, 100, UserFieldRegistration.Required, "Enter your last name."),
            // Text, not Phone: the phone takes what it took before
            Field(PhoneNumber, "Phone", 10, 50, UserFieldRegistration.Optional, null),
            Field(Street, "Street", 20, 200, address, AddressMessage),
            Field(ZipCode, "Zip code", 30, 20, address, AddressMessage),
            Field(City, "City", 40, 100, address, AddressMessage),
            Field(Country, "Country", 50, 100, address, AddressMessage),
        ];
    }

    private static UserFieldDefinition Field(string key, string label, int order, int maxLength, UserFieldRegistration registration, string? requiredMessage) =>
        new(key, label, UserFieldType.Text)
        {
            Order = order, MaxLength = maxLength, Registration = registration, RequiredMessage = requiredMessage, Source = UserFieldSource.BuiltIn,
            Profile = UserFieldProfile.Editable,
        };
}
