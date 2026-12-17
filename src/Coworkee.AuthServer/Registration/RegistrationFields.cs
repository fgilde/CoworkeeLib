using System.Globalization;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Users.Fields;

namespace Coworkee.AuthServer.Registration;

/// <summary>
/// The user fields the registration asks for and on which step: built-ins map to the input's columns, app fields to <see cref="RegistrationInput.Properties"/>.
/// The account step exists only for the own registration; an external sign-up asks its fields on the profile step. With <see cref="NameEntry.Single"/>
/// one "Full name" field takes the place of the first name (key <c>firstName</c>) and the last name is not asked on its own.
/// </summary>
public sealed record RegistrationFields(IReadOnlyList<UserFieldDefinition> Fields, NameEntry NameEntry)
{
    /// <summary>The fields the registration asks for, in their order.</summary>
    public IReadOnlyList<UserFieldDefinition> Asked { get; } = [.. Ask(Fields, NameEntry)];

    public static async Task<RegistrationFields> LoadAsync(UserFieldCatalog catalog, RegistrationOptions options, CancellationToken cancellationToken) =>
        new((await catalog.GetAsync(cancellationToken)).Active, options.NameEntry);

    /// <summary>The asked fields of <paramref name="step"/> in their order.</summary>
    public IReadOnlyList<UserFieldDefinition> On(string step, bool external) =>
    [
        .. Asked.Where(f => step switch
        {
            RegistrationSteps.Account => !external && f.Step == UserFieldStep.Account,
            RegistrationSteps.Profile => f.Step == UserFieldStep.Profile || external,
            _ => false,
        }),
    ];

    public bool HasProfileStep(bool external) => On(RegistrationSteps.Profile, external).Count > 0;

    /// <summary>The values of the asked fields: built-ins as strings, app fields typed from the form's text (a text that does not fit stays text for the rules).</summary>
    public JsonObject Values(RegistrationInput input) => Values(input, Asked);

    /// <summary>The values of <paramref name="fields"/> only.</summary>
    public JsonObject Values(RegistrationInput input, IEnumerable<UserFieldDefinition> fields)
    {
        var values = new JsonObject();
        foreach (var field in fields)
        {
            values[field.Key] = BuiltInUserFields.IsBuiltIn(field.Key)
                ? (NameEntry == NameEntry.Single && field.Key == BuiltInUserFields.FirstName ? input.Name() : BuiltIn(input, field.Key)) is { } text ? JsonValue.Create(text) : null
                : FromText(field, input.Properties.GetValueOrDefault(field.Key));
        }

        return values;
    }

    /// <summary>The problems of the asked fields of <paramref name="step"/>, each text once (the address parts share theirs).</summary>
    public IReadOnlyList<UserFieldProblem> Check(RegistrationInput input, string step, bool external)
    {
        var fields = On(step, external);
        return
        [
            .. UserFieldRules.Check(fields, Values(input, fields), [], UserFieldEditor.Registration)
                .DistinctBy(p => string.Format(CultureInfo.InvariantCulture, p.Message, [.. p.Arguments])),
        ];
    }

    /// <summary>The required fields <paramref name="input"/> does not fill, of every step; an external sign-up completes them first.</summary>
    public IReadOnlyList<UserFieldDefinition> RequiredMissing(RegistrationInput input) =>
    [
        .. Asked.Where(f => f.Registration == UserFieldRegistration.Required
            && UserFieldRules.Check([f], Values(input, [f]), [], UserFieldEditor.Registration).Count > 0),
    ];

    private static IEnumerable<UserFieldDefinition> Ask(IReadOnlyList<UserFieldDefinition> fields, NameEntry entry)
    {
        var last = fields.FirstOrDefault(f => f.Key == BuiltInUserFields.LastName);
        foreach (var field in fields)
        {
            var asked = entry == NameEntry.Single && field.Key == BuiltInUserFields.FirstName
                ? field with
                {
                    // the name is split at its first blank, each part fits its column
                    Label = "Full name", RequiredMessage = "Enter your name.", MaxLength = 100,
                    Registration = (UserFieldRegistration)Math.Max((int)field.Registration, (int)(last?.Registration ?? UserFieldRegistration.Hidden)),
                }
                : field;
            if (asked.Registration != UserFieldRegistration.Hidden && !(entry == NameEntry.Single && field.Key == BuiltInUserFields.LastName))
            {
                yield return asked;
            }
        }
    }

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
