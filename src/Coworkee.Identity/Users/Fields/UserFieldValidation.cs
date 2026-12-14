using System.Globalization;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using FluentValidation;
using FluentValidation.Results;

namespace Coworkee.Identity.Users.Fields;

/// <summary>Checks and stores the user field values of a request with the fields in force; the server's run of <see cref="UserFieldRules"/> decides.</summary>
public sealed class UserFieldValidation(UserFieldCatalog catalog, TimeProvider clock)
{
    private const string ReportedKey = "Coworkee.UserFields.Reported";

    /// <summary>The problems of <paramref name="incoming"/> (built-ins as strings) against <paramref name="stored"/> for <paramref name="editor"/>.</summary>
    public async Task<IReadOnlyList<UserFieldProblem>> CheckAsync(JsonObject incoming, JsonObject stored, UserFieldEditor editor, CancellationToken cancellationToken) =>
        UserFieldRules.Check((await catalog.GetAsync(cancellationToken)).Active, incoming, stored, editor);

    /// <summary>
    /// The stored JSON with <paramref name="incoming"/> merged in (built-in keys skipped, they have columns of their own; so are keys that are no
    /// field's exact key, which the check refuses unless they repeat the stored value: what is stored under them stays). The user's own consents are
    /// stamped by the server; an import keeps the recorded ones. Null when nothing is left.
    /// </summary>
    public async Task<string?> ApplyAsync(string? stored, JsonObject? incoming, UserFieldEditor editor, CancellationToken cancellationToken)
    {
        if (incoming is null)
        {
            return stored;
        }

        var fields = await catalog.GetAsync(cancellationToken);
        var current = UserFieldValues.Parse(stored);
        var changes = new JsonObject();
        foreach (var (key, value) in incoming)
        {
            if (BuiltInUserFields.IsBuiltIn(key) || fields.Find(key) is not { } field)
            {
                continue;
            }

            var name = field.Key;
            if (field is { Type: UserFieldType.Consent } && editor is UserFieldEditor.Self or UserFieldEditor.Registration
                && value is JsonValue flag && flag.TryGetValue<bool>(out var accepted))
            {
                // a stamp only when the answer or the version changes: saving the profile again keeps the date of the consent
                if (UserFieldValues.Consent(current[name]) is not { } given || given.Accepted != accepted || given.Version != field.Version)
                {
                    changes[name] = UserFieldValues.Stamp(accepted, field.Version, clock.GetUtcNow());
                }

                continue;
            }

            changes[name] = value?.DeepClone();
        }

        return UserFieldValues.Serialize(UserFieldValues.Merge(current, changes));
    }

    /// <summary>The built-in values of a request as strings (blank as null), so the rules check them with the other fields.</summary>
    public static JsonObject BuiltIns(string? firstName, string? lastName, string? phoneNumber, PostalAddress? address) => new()
    {
        [BuiltInUserFields.FirstName] = Text(firstName),
        [BuiltInUserFields.LastName] = Text(lastName),
        [BuiltInUserFields.PhoneNumber] = Text(phoneNumber),
        [BuiltInUserFields.Street] = Text(address?.Street),
        [BuiltInUserFields.ZipCode] = Text(address?.ZipCode),
        [BuiltInUserFields.City] = Text(address?.City),
        [BuiltInUserFields.Country] = Text(address?.Country),
    };

    /// <summary>The built-in values of a stored user.</summary>
    public static JsonObject BuiltIns(Domain.User user) =>
        BuiltIns(user.FirstName, user.LastName, user.PhoneNumber, new PostalAddress(user.Street, user.ZipCode, user.City, user.Country));

    /// <summary><paramref name="builtIns"/> with the other values of <paramref name="properties"/>; unlike a merge, null built-ins stay as keys.</summary>
    public static JsonObject WithBuiltIns(JsonObject builtIns, JsonObject? properties)
    {
        foreach (var (key, value) in WithoutBuiltIns(properties).ToList())
        {
            builtIns[key] = value?.DeepClone();
        }

        return builtIns;
    }

    /// <summary>The values of <paramref name="incoming"/> without the built-in keys.</summary>
    public static JsonObject WithoutBuiltIns(JsonObject? incoming)
    {
        var values = new JsonObject();
        foreach (var (key, value) in incoming ?? [])
        {
            if (!BuiltInUserFields.IsBuiltIn(key))
            {
                values[key] = value?.DeepClone();
            }
        }

        return values;
    }

    /// <summary>
    /// Adds the problems to a validator's context, named <c>Properties.{key}</c>; with <paramref name="request"/> the built-ins are named after their request
    /// property, as the length rules name them: <c>Profile.FirstName</c>, <c>Profile.Address.City</c> (<c>Row.City</c> with <paramref name="flatAddress"/>).
    /// </summary>
    public static void Report<T>(ValidationContext<T> context, IReadOnlyList<UserFieldProblem> problems, string? request = null, bool flatAddress = false)
    {
        foreach (var problem in problems)
        {
            var name = problem.Key.Length == 0 ? "Properties"
                : request is not null && BuiltInUserFields.IsBuiltIn(problem.Key) ? RequestName(request, problem.Key, flatAddress)
                : $"Properties.{problem.Key}";
            context.AddFailure(new ValidationFailure(name, string.Format(CultureInfo.InvariantCulture, problem.Message, [.. problem.Arguments])));
            Reported(context).Add(name);
        }
    }

    /// <summary>
    /// For <c>.Configure(UserFieldValidation.UnlessReported)</c>: the rule runs only for a property <see cref="Report{T}"/> named no problem of. A built-in's
    /// column length rule, declared after the rules' check, then adds nothing to a value the rules already refused, so the field gets one message.
    /// </summary>
    public static void UnlessReported<T, TProperty>(IValidationRule<T, TProperty> rule) =>
        rule.ApplyCondition(context => !Reported(context).Contains(rule.PropertyName));

    private static HashSet<string> Reported<T>(ValidationContext<T> context) =>
        context.RootContextData.TryGetValue(ReportedKey, out var names) ? (HashSet<string>)names
            : (HashSet<string>)(context.RootContextData[ReportedKey] = new HashSet<string>(StringComparer.Ordinal));

    private static string RequestName(string request, string key, bool flatAddress)
    {
        var property = char.ToUpperInvariant(key[0]) + key[1..];
        var address = !flatAddress && key is BuiltInUserFields.Street or BuiltInUserFields.ZipCode or BuiltInUserFields.City or BuiltInUserFields.Country;
        return address ? $"{request}.Address.{property}" : $"{request}.{property}";
    }

    private static JsonValue? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : JsonValue.Create(value.Trim());
}
