using System.Globalization;
using System.Net.Mail;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Coworkee.Contracts.Identity;

/// <summary>A value that breaks a rule. <paramref name="Message"/> is the English text key, <c>Arguments[0]</c> the plain label.</summary>
public sealed record UserFieldProblem(string Key, string Message, IReadOnlyList<object> Arguments);

/// <summary>
/// The one rule set of the user fields: the auth server, the API and the client run it; the server's run decides.
/// Only values that differ from the stored ones are checked, so values that no longer fit never block a save.
/// </summary>
public static partial class UserFieldRules
{
    /// <summary>The longest the stored values may be, as JSON text.</summary>
    public const int MaxJsonLength = 16384;

    public const string ConsentImportMessage = "An import only restores a consent as the export writes it: accepted or not, date and version.";

    /// <summary>Claims of the tokens a field may not take.</summary>
    public static IReadOnlySet<string> ReservedClaims { get; } = new HashSet<string>(
    [
        "sub", "email", "email_verified", "name", "role", "tenant", "sid", "scope", "aud", "iss", "exp", "iat", "nbf", "azp", "amr", "auth_time", "nonce",
        "at_hash", "c_hash", "jti", "system_tenant", "stamp", ImpersonationClaims.Impersonator, ImpersonationClaims.ImpersonatorName,
        ImpersonationClaims.ImpersonatorStamp, ImpersonationClaims.Started,
    ], StringComparer.Ordinal);

    /// <summary>camelCase: a lower-case letter, then 1 to 49 letters or digits.</summary>
    public static bool IsValidKey(string? key) => key is not null && KeyRule().IsMatch(key);

    /// <summary>Lower case, digits and underscores, 2 to 50 characters, not one of the <see cref="ReservedClaims"/> and not starting with "oi_".</summary>
    public static bool IsValidClaim(string? claim) =>
        claim is not null && ClaimRule().IsMatch(claim) && !ReservedClaims.Contains(claim) && !claim.StartsWith("oi_", StringComparison.Ordinal);

    /// <summary>
    /// The problems of <paramref name="incoming"/> (the keys being set; built-ins as strings) against <paramref name="stored"/> for <paramref name="editor"/>.
    /// Registration checks only the fields of <paramref name="step"/> and reads a missing key as empty.
    /// </summary>
    public static IReadOnlyList<UserFieldProblem> Check(
        IReadOnlyList<UserFieldDefinition> fields, JsonObject incoming, JsonObject stored, UserFieldEditor editor, UserFieldStep? step = null)
    {
        var problems = new List<UserFieldProblem>();
        var byKey = fields.ToDictionary(f => f.Key, StringComparer.Ordinal);
        foreach (var (key, value) in incoming)
        {
            if (!byKey.ContainsKey(key) && !JsonNode.DeepEquals(value, stored[key]))
            {
                problems.Add(new(key, "There is no user field {0}.", [key]));
            }
        }

        var checkedFields = editor == UserFieldEditor.Registration
            ? fields.Where(f => f.Registration != UserFieldRegistration.Hidden && (step is null || f.Step == step))
            : fields.Where(f => incoming.ContainsKey(f.Key));
        foreach (var field in checkedFields)
        {
            if (CheckField(field, incoming[field.Key], stored[field.Key], editor) is { } problem)
            {
                problems.Add(problem);
            }
        }

        var size = UserFieldValues.Merge(stored, incoming);
        foreach (var key in BuiltInUserFields.Keys)
        {
            size.Remove(key);
        }

        if (size.ToJsonString().Length > MaxJsonLength)
        {
            problems.Add(new(string.Empty, "The user fields hold too much data.", []));
        }

        // once per field: two fields with the same label and message each keep theirs; a list of texts (the registration) drops repeats itself
        return [.. problems.DistinctBy(p => (p.Key, string.Format(CultureInfo.InvariantCulture, p.Message, [.. p.Arguments])))];
    }

    /// <summary>The required consents the user has not accepted in their current version; those asked only on the registration are left out.</summary>
    public static IReadOnlyList<UserFieldDefinition> PendingConsents(IReadOnlyList<UserFieldDefinition> fields, JsonObject stored) =>
    [
        .. fields.Where(f => f is { Type: UserFieldType.Consent, Required: true, AskExistingUsers: true }
            && !(UserFieldValues.Consent(stored[f.Key]) is { Accepted: true } consent && consent.Version >= f.Version)),
    ];

    /// <summary>
    /// The problems of the consent gate: each of the <paramref name="pending"/> consents must be among the <paramref name="accepted"/> keys. The profile
    /// setting does not apply there, a consent the profile does not offer is accepted on the gate all the same.
    /// </summary>
    public static IReadOnlyList<UserFieldProblem> CheckGate(IReadOnlyList<UserFieldDefinition> pending, IReadOnlyCollection<string> accepted) =>
    [
        .. pending.Where(f => !accepted.Contains(f.Key)).Select(f => new UserFieldProblem(f.Key, "Accept \"{0}\" to continue.", [UserFieldValues.PlainLabel(f.Label)])),
    ];

    private static UserFieldProblem? CheckField(UserFieldDefinition field, JsonNode? value, JsonNode? stored, UserFieldEditor editor)
    {
        var label = UserFieldValues.PlainLabel(field.Label);
        UserFieldProblem Problem(string message, params object[] arguments) => new(field.Key, message, [label, .. arguments]);

        var changed = !JsonNode.DeepEquals(value, stored);
        if (field.Type == UserFieldType.Consent)
        {
            if (editor == UserFieldEditor.Admin && changed)
            {
                return Problem("Only the user gives or withdraws a consent.");
            }

            if (editor == UserFieldEditor.Import)
            {
                return changed && !(UserFieldValues.Consent(value) is { } restored && restored.At <= DateTimeOffset.UtcNow && restored.Version >= 1 && restored.Version <= field.Version)
                    ? Problem(ConsentImportMessage)
                    : null;
            }
        }

        if (editor == UserFieldEditor.Self && field.Profile != UserFieldProfile.Editable && changed)
        {
            return Problem("{0} cannot be changed here.");
        }

        var required = editor switch
        {
            UserFieldEditor.Registration => field.Registration == UserFieldRegistration.Required,
            UserFieldEditor.Self => field.Required && changed,
            _ => false,
        };
        if (IsEmpty(value) || (field.Type == UserFieldType.Consent && value is JsonValue v && v.TryGetValue<bool>(out var accepted) && !accepted))
        {
            return !required ? null
                : field.Type == UserFieldType.Consent ? Problem("Accept \"{0}\" to continue.")
                : field.RequiredMessage is { } message ? new(field.Key, message, [label])
                : Problem("Fill in {0}.");
        }

        return changed ? Format(field, value!, Problem) : null;
    }

    private static UserFieldProblem? Format(UserFieldDefinition field, JsonNode value, Func<string, object[], UserFieldProblem> problem)
    {
        var text = value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        switch (field.Type)
        {
            case UserFieldType.Number:
                if (value is not JsonValue number || !number.TryGetValue<decimal>(out var amount))
                {
                    return problem("{0} is a number.", []);
                }

                return amount < field.Min ? problem("{0} is at least {1}.", [field.Min.Value.ToString(CultureInfo.InvariantCulture)])
                    : amount > field.Max ? problem("{0} is at most {1}.", [field.Max.Value.ToString(CultureInfo.InvariantCulture)])
                    : null;
            case UserFieldType.Date:
                return text is not null && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : problem("{0} is a date.", []);
            case UserFieldType.Boolean or UserFieldType.Consent:
                return value is JsonValue flag && flag.TryGetValue<bool>(out _) ? null : problem("{0} is yes or no.", []);
            case UserFieldType.Choice:
                return text is not null && field.Choices.Any(c => c.Value == text) ? null : problem("Choose one of the offered values for {0}.", []);
            case UserFieldType.Country:
                return CountryList.Contains(text) ? null : problem("Choose a country for {0}.", []);
        }

        if (text is null)
        {
            return problem("{0} is text.", []);
        }

        if (text.Length > field.MaxLength)
        {
            return problem("{0} has at most {1} characters.", [field.MaxLength.Value]);
        }

        return field.Type switch
        {
            UserFieldType.Phone when !PhoneRule().IsMatch(text) => problem("{0} is a phone number: digits, spaces and + ( ) - / . only.", []),
            UserFieldType.Email when !(MailAddress.TryCreate(text, out var address) && address.Address == text) => problem("{0} is an email address.", []),
            UserFieldType.Url when !(Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) =>
                problem("{0} is a web address starting with http:// or https://.", []),
            _ => null,
        };
    }

    private static bool IsEmpty(JsonNode? value) => value is null || (value is JsonValue v && v.TryGetValue<string>(out var text) && string.IsNullOrWhiteSpace(text));

    [GeneratedRegex(@"^[a-z][A-Za-z0-9]{1,49}\z")]
    private static partial Regex KeyRule();

    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,49}\z")]
    private static partial Regex ClaimRule();

    [GeneratedRegex(@"^\+?[0-9 ()./-]{3,50}\z")]
    private static partial Regex PhoneRule();
}
