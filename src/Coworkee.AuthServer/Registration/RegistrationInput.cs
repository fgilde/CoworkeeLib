using Coworkee.Contracts.Identity;

namespace Coworkee.AuthServer.Registration;

/// <summary>What the wizard collects; between the steps it travels encrypted in a hidden field.</summary>
public sealed class RegistrationInput
{
    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string ConfirmPassword { get; set; } = string.Empty;

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public string? PhoneNumber { get; set; }

    public string? Street { get; set; }

    public string? ZipCode { get; set; }

    public string? City { get; set; }

    public string? Country { get; set; }

    /// <summary>The form text of the app's user fields by key (<see cref="RegistrationFields"/> types them).</summary>
    public Dictionary<string, string?> Properties { get; set; } = [];

    public List<Guid> RoleIds { get; set; } = [];

    /// <summary>The provider login of an external sign-up being completed; never bound from the form, only restored from the state.</summary>
    public ExternalAccount? External { get; set; }

    public string? ReturnUrl { get; set; }

    /// <summary>Takes the fields <paramref name="fields"/> asks on <paramref name="step"/> from what was posted.</summary>
    public void Apply(string step, RegistrationInput posted, RegistrationFields fields)
    {
        switch (step)
        {
            case RegistrationSteps.Account:
                (Email, Password, ConfirmPassword) = (posted.Email.Trim(), posted.Password, posted.ConfirmPassword);
                break;
            case RegistrationSteps.Roles:
                RoleIds = [.. posted.RoleIds.Distinct()];
                return;
        }

        foreach (var field in fields.On(step, External is not null))
        {
            _ = field.Key switch
            {
                BuiltInUserFields.FirstName => FirstName = Clean(posted.FirstName),
                BuiltInUserFields.LastName => LastName = Clean(posted.LastName),
                BuiltInUserFields.PhoneNumber => PhoneNumber = Clean(posted.PhoneNumber),
                BuiltInUserFields.Street => Street = Clean(posted.Street),
                BuiltInUserFields.ZipCode => ZipCode = Clean(posted.ZipCode),
                BuiltInUserFields.City => City = Clean(posted.City),
                BuiltInUserFields.Country => Country = Clean(posted.Country),
                _ => Properties[field.Key] = Clean(posted.Properties.GetValueOrDefault(field.Key)),
            };
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
