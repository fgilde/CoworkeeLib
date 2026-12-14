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

    /// <summary>The full name of <see cref="Contracts.Configuration.NameEntry.Single"/>; split into first and last name when taken.</summary>
    public string? FullName { get; set; }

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
            if (field.Key == BuiltInUserFields.FirstName && fields.NameEntry == Contracts.Configuration.NameEntry.Single)
            {
                FullName = Clean(posted.FullName);
                (FirstName, LastName) = SplitName(FullName);
                continue;
            }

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

    /// <summary>The full name as entered, else first and last name joined (a provider's names).</summary>
    public string? Name() => FullName ?? Clean(string.Join(' ', new[] { FirstName, LastName }.Where(n => n is not null)));

    /// <summary>First and last name of a full name, split at its first blank: "Ada" is a first name, "Ada  van Dyk" Ada and van Dyk.</summary>
    public static (string? First, string? Last) SplitName(string? fullName)
    {
        var name = Clean(fullName);
        if (name is null)
        {
            return (null, null);
        }

        var parts = name.Split((char[]?)null, 2);
        return (parts[0], parts.Length > 1 ? Clean(parts[1]) : null);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
