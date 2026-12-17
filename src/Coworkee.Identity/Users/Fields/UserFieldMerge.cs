using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;

namespace Coworkee.Identity.Users.Fields;

/// <summary>Built-in fields, the code's and the rows of <c>cw.UserFields</c> in one set.</summary>
public static class UserFieldMerge
{
    /// <summary>What an admin may change of a built-in or code field (property names of <see cref="UserFieldDefinition"/>).</summary>
    public static readonly IReadOnlyList<string> Overridable =
    [
        nameof(UserFieldDefinition.Label), nameof(UserFieldDefinition.Description), nameof(UserFieldDefinition.Order), nameof(UserFieldDefinition.Required),
        nameof(UserFieldDefinition.Registration), nameof(UserFieldDefinition.Step), nameof(UserFieldDefinition.Profile), nameof(UserFieldDefinition.AdminColumn),
        nameof(UserFieldDefinition.Claim), nameof(UserFieldDefinition.AskExistingUsers),
    ];

    /// <summary>
    /// The built-ins (address fields after <paramref name="registration"/>'s RequireAddress) with the code's changes, then the code's fields, each with the
    /// changed values of its row; then the fields of the admin page. A row of no field that is not one of the admin page is ignored.
    /// </summary>
    public static UserFieldSet Merge(UserFieldOptions code, IReadOnlyList<UserField> rows, RegistrationOptions registration)
    {
        var byKey = rows.GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var entries = new List<UserFieldEntry>();
        foreach (var builtIn in BuiltInUserFields.Defaults(registration.RequireAddress))
        {
            var field = code.BuiltIns.TryGetValue(builtIn.Key, out var change) ? change(builtIn) : builtIn;
            entries.Add(Apply(field with { Key = builtIn.Key, Source = UserFieldSource.BuiltIn }, byKey.GetValueOrDefault(builtIn.Key)));
        }

        foreach (var field in code.Fields)
        {
            entries.Add(Apply(field with { Source = UserFieldSource.Code }, byKey.GetValueOrDefault(field.Key)));
        }

        var taken = entries.Select(e => e.Field.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        entries.AddRange(rows.Where(r => r.Source == UserFieldSource.Ui && taken.Add(r.Key)).Select(r => new UserFieldEntry(FromRow(r).Normalized(), null, [], r.ArchivedAt is not null)));
        return new UserFieldSet(entries);
    }

    private static UserFieldEntry Apply(UserFieldDefinition field, UserField? row)
    {
        var normalized = field.Normalized();
        if (row is null || row.Source == UserFieldSource.Ui)
        {
            return new(normalized, normalized, [], false);
        }

        var changed = field with
        {
            Label = row.Label ?? field.Label,
            Description = row.Description ?? field.Description,
            Order = row.Order ?? field.Order,
            Required = row.Required ?? field.Required,
            Registration = row.Registration ?? field.Registration,
            Step = row.Step ?? field.Step,
            Profile = row.Profile ?? field.Profile,
            AdminColumn = row.AdminColumn ?? field.AdminColumn,
            Claim = row.Claim is null ? field.Claim : row.Claim.Length == 0 ? null : row.Claim,
            AskExistingUsers = row.AskExistingUsers ?? field.AskExistingUsers,
        };
        object?[] values = [row.Label, row.Description, row.Order, row.Required, row.Registration, row.Step, row.Profile, row.AdminColumn, row.Claim, row.AskExistingUsers];
        return new(changed.Normalized(), normalized, [.. Overridable.Where((_, i) => values[i] is not null)], false);
    }

    private static UserFieldDefinition FromRow(UserField row) => new(row.Key, row.Label ?? row.Key, row.Type ?? UserFieldType.Text)
    {
        Description = row.Description,
        Order = row.Order ?? 0,
        Required = row.Required ?? false,
        MaxLength = row.MaxLength,
        Min = row.Min,
        Max = row.Max,
        Choices = row.Choices ?? [],
        Registration = row.Registration ?? UserFieldRegistration.Hidden,
        Step = row.Step ?? UserFieldStep.Profile,
        Profile = row.Profile ?? UserFieldProfile.Editable,
        AdminColumn = row.AdminColumn ?? false,
        Claim = string.IsNullOrEmpty(row.Claim) ? null : row.Claim,
        Link = row.Link,
        Version = row.Version ?? 1,
        AskExistingUsers = row.AskExistingUsers ?? true,
        Source = UserFieldSource.Ui,
    };
}
