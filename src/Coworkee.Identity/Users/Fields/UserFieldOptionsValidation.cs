using Coworkee.Contracts.Identity;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Users.Fields;

/// <summary>Stops the start when a field of the code cannot work, naming its key.</summary>
internal sealed class UserFieldOptionsValidation : IValidateOptions<UserFieldOptions>
{
    public ValidateOptionsResult Validate(string? name, UserFieldOptions options)
    {
        var failures = new List<string>();
        var seen = new HashSet<string>(BuiltInUserFields.Keys, StringComparer.OrdinalIgnoreCase);
        var claims = new Dictionary<string, string>(StringComparer.Ordinal);
        void Claim(UserFieldDefinition field)
        {
            if (!string.IsNullOrEmpty(field.Claim) && !claims.TryAdd(field.Claim, field.Key))
            {
                failures.Add($"User fields '{claims[field.Claim]}' and '{field.Key}' share the claim '{field.Claim}'; a claim belongs to one field.");
            }
        }

        foreach (var field in options.Fields)
        {
            if (!UserFieldRules.IsValidKey(field.Key))
            {
                failures.Add($"User field key '{field.Key}' is camelCase: a lower-case letter, then 1 to 49 letters or digits.");
            }
            else if (!seen.Add(field.Key))
            {
                failures.Add($"User field '{field.Key}' is declared twice; built-in fields are changed with BuiltIn(\"{field.Key}\").");
            }
            else if (UserFieldKeys.Reserved.Contains(field.Key))
            {
                failures.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, UserFieldKeys.ReservedMessage, field.Key));
            }

            Check(field, failures);
            Claim(field);
        }

        foreach (var (key, change) in options.BuiltIns)
        {
            if (BuiltInUserFields.Defaults(requireAddress: false).FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is not { } builtIn)
            {
                failures.Add($"BuiltIn(\"{key}\") names no built-in user field; these are {string.Join(", ", BuiltInUserFields.Keys)}.");
                continue;
            }

            var changed = change(builtIn) with { Key = builtIn.Key };
            Check(changed, failures);
            Claim(changed);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Check(UserFieldDefinition field, List<string> failures)
    {
        if (!string.IsNullOrEmpty(field.Claim) && !UserFieldRules.IsValidClaim(field.Claim))
        {
            failures.Add($"User field '{field.Key}' has the claim '{field.Claim}': use 2 to 50 lower-case letters, digits and underscores, not a claim the tokens have already.");
        }

        if (field.Min > field.Max)
        {
            failures.Add($"User field '{field.Key}' has a minimum above its maximum.");
        }

        if (field.Type == UserFieldType.Consent && field.Version < 1)
        {
            failures.Add($"Consent '{field.Key}' needs a version of 1 or more.");
        }

        if (field.Type == UserFieldType.Choice && field.Choices.Count == 0)
        {
            failures.Add($"Choice field '{field.Key}' needs choices.");
        }
    }
}
