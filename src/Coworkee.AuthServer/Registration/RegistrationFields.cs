using System.Text.Json.Nodes;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Users.Fields;

namespace Coworkee.AuthServer.Registration;

/// <summary>
/// The user fields the registration asks for and on which step: built-ins map to the input's columns, app fields to <see cref="RegistrationInput.Properties"/>.
/// The account step exists only for the own registration; an external sign-up asks its fields on the profile step.
/// </summary>
public sealed record RegistrationFields(IReadOnlyList<UserFieldDefinition> Fields, NameEntry NameEntry)
{
    public static async Task<RegistrationFields> LoadAsync(UserFieldCatalog catalog, RegistrationOptions options, CancellationToken cancellationToken) =>
        new((await catalog.GetAsync(cancellationToken)).Active, options.NameEntry);

    /// <summary>The asked fields of <paramref name="step"/> in their order.</summary>
    public IReadOnlyList<UserFieldDefinition> On(string step, bool external) =>
    [
        .. Fields.Where(f => f.Registration != UserFieldRegistration.Hidden && step switch
        {
            RegistrationSteps.Account => !external && f.Step == UserFieldStep.Account,
            RegistrationSteps.Profile => f.Step == UserFieldStep.Profile || external,
            _ => false,
        }),
    ];

    public bool HasProfileStep(bool external) => On(RegistrationSteps.Profile, external).Count > 0;

    /// <summary>The values of the asked fields: built-ins as strings, app fields typed from the form's text (a text that does not fit stays text for the rules).</summary>
    public JsonObject Values(RegistrationInput input) => Values(input, Fields.Where(f => f.Registration != UserFieldRegistration.Hidden));

    /// <summary>The values of <paramref name="fields"/> only.</summary>
    public JsonObject Values(RegistrationInput input, IEnumerable<UserFieldDefinition> fields)
    {
        var values = new JsonObject();
        foreach (var field in fields)
        {
            values[field.Key] = BuiltInUserFields.IsBuiltIn(field.Key)
                ? BuiltIn(input, field.Key) is { } text ? JsonValue.Create(text) : null
                : FromText(field, input.Properties.GetValueOrDefault(field.Key));
        }

        return values;
    }

    /// <summary>The problems of the asked fields of <paramref name="step"/>.</summary>
    public IReadOnlyList<UserFieldProblem> Check(RegistrationInput input, string step, bool external)
    {
        var fields = On(step, external);
        return UserFieldRules.Check(fields, Values(input, fields), [], UserFieldEditor.Registration);
    }

    /// <summary>The required fields <paramref name="input"/> does not fill, of every step; an external sign-up completes them first.</summary>
    public IReadOnlyList<UserFieldDefinition> RequiredMissing(RegistrationInput input) =>
    [
        .. Fields.Where(f => f.Registration == UserFieldRegistration.Required
            && UserFieldRules.Check([f], Values(input, [f]), [], UserFieldEditor.Registration).Count > 0),
    ];

    private static JsonNode? FromText(UserFieldDefinition field, string? text)
    {
        UserFieldValues.TryFromText(field, text, out var value);
        return value;
    }

    private static string? BuiltIn(RegistrationInput input, string key) => key switch
    {
        BuiltInUserFields.FirstName => input.FirstName,
        BuiltInUserFields.LastName => input.LastName,
        BuiltInUserFields.PhoneNumber => input.PhoneNumber,
        BuiltInUserFields.Street => input.Street,
        BuiltInUserFields.ZipCode => input.ZipCode,
        BuiltInUserFields.City => input.City,
        _ => input.Country,
    };
}
