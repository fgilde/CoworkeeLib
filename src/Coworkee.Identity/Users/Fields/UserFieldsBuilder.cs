using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text;
using Coworkee.Contracts.Identity;

namespace Coworkee.Identity.Users.Fields;

/// <summary>
/// Declares the user fields of the app (<c>services.AddUserFields(fields => fields.Text("company", "Company").Required().OnRegistration())</c>).
/// Each modifier changes the field added or selected (<see cref="BuiltIn"/>) last. Fields without an order follow each other from 100 in steps of 10.
/// </summary>
public sealed class UserFieldsBuilder(UserFieldOptions options)
{
    private int? _field;
    private string? _builtIn;

    public UserFieldsBuilder Text(string key, string? label = null) => Add(key, label, UserFieldType.Text);

    public UserFieldsBuilder MultilineText(string key, string? label = null) => Add(key, label, UserFieldType.MultilineText);

    public UserFieldsBuilder Number(string key, string? label = null) => Add(key, label, UserFieldType.Number);

    public UserFieldsBuilder Date(string key, string? label = null) => Add(key, label, UserFieldType.Date);

    public UserFieldsBuilder Boolean(string key, string? label = null) => Add(key, label, UserFieldType.Boolean);

    /// <summary>A choice of <paramref name="values"/>, each its own label.</summary>
    public UserFieldsBuilder Choice(string key, string? label, params string[] values) =>
        Add(key, label, UserFieldType.Choice, f => f with { Choices = [.. values.Select(v => new UserFieldChoice(v, v))] });

    /// <summary>A choice of the names of <typeparamref name="TEnum"/>, labelled by their <see cref="DisplayAttribute"/> or name.</summary>
    public UserFieldsBuilder Choice<TEnum>(string key, string? label = null) where TEnum : struct, Enum =>
        Add(key, label, UserFieldType.Choice, f => f with
        {
            Choices = [.. Enum.GetNames<TEnum>().Select(name => new UserFieldChoice(name, typeof(TEnum).GetField(name)!.GetCustomAttribute<DisplayAttribute>()?.Name ?? name))],
        });

    public UserFieldsBuilder Country(string key, string? label = null) => Add(key, label, UserFieldType.Country);

    public UserFieldsBuilder Phone(string key, string? label = null) => Add(key, label, UserFieldType.Phone);

    public UserFieldsBuilder Email(string key, string? label = null) => Add(key, label, UserFieldType.Email);

    public UserFieldsBuilder Url(string key, string? label = null) => Add(key, label, UserFieldType.Url);

    /// <summary>A consent; <paramref name="label"/> marks its link text in square brackets. Raise <paramref name="version"/> when the text changes.</summary>
    public UserFieldsBuilder Consent(string key, string label, string? link = null, int version = 1) =>
        Add(key, label, UserFieldType.Consent, f => f with { Link = link, Version = version });

    /// <summary>Selects a built-in field (<see cref="BuiltInUserFields"/>) for the modifiers that follow.</summary>
    public UserFieldsBuilder BuiltIn(string key)
    {
        options.BuiltIns.TryAdd(key, f => f);
        (_field, _builtIn) = (null, key);
        return this;
    }

    public UserFieldsBuilder Label(string label) => Change(f => f with { Label = label });

    public UserFieldsBuilder Description(string description) => Change(f => f with { Description = description });

    public UserFieldsBuilder Order(int order) => Change(f => f with { Order = order });

    /// <summary>The user may not leave it empty himself; registration asks it as required.</summary>
    public UserFieldsBuilder Required() => Change(f => f with { Required = true });

    public UserFieldsBuilder MaxLength(int maxLength) => Change(f => f with { MaxLength = maxLength });

    public UserFieldsBuilder Range(decimal? min, decimal? max) => Change(f => f with { Min = min, Max = max });

    /// <summary>Registration asks for the field on <paramref name="step"/>: as required when the field is required, else optional; a field asked already keeps that.</summary>
    public UserFieldsBuilder OnRegistration(UserFieldStep step = UserFieldStep.Profile) => Change(f => f with
    {
        Step = step,
        Registration = f.Registration != UserFieldRegistration.Hidden ? f.Registration : f.Required ? UserFieldRegistration.Required : UserFieldRegistration.Optional,
    });

    public UserFieldsBuilder Profile(UserFieldProfile access) => Change(f => f with { Profile = access });

    public UserFieldsBuilder AdminColumn() => Change(f => f with { AdminColumn = true });

    public UserFieldsBuilder Claim(string name) => Change(f => f with { Claim = name });

    /// <summary>False: a required consent is asked only on the registration, not of users signed up before (also not after a raised version).</summary>
    public UserFieldsBuilder AskExistingUsers(bool ask = true) => Change(f => f with { AskExistingUsers = ask });

    /// <summary>Only the built-in country changes its type, between <see cref="UserFieldType.Text"/> and <see cref="UserFieldType.Country"/> (same column).</summary>
    public UserFieldsBuilder Type(UserFieldType type)
    {
        if (!string.Equals(_builtIn, BuiltInUserFields.Country, StringComparison.OrdinalIgnoreCase) || type is not (UserFieldType.Text or UserFieldType.Country))
        {
            throw new InvalidOperationException("Only the built-in field country can change its type, between Text and Country.");
        }

        return Change(f => f with { Type = type });
    }

    private UserFieldsBuilder Add(string key, string? label, UserFieldType type, Func<UserFieldDefinition, UserFieldDefinition>? set = null)
    {
        var field = new UserFieldDefinition(key, label ?? Humanize(key), type) { Order = 100 + (10 * options.Fields.Count), Source = UserFieldSource.Code };
        options.Fields.Add(set?.Invoke(field) ?? field);
        (_field, _builtIn) = (options.Fields.Count - 1, null);
        return this;
    }

    private UserFieldsBuilder Change(Func<UserFieldDefinition, UserFieldDefinition> change)
    {
        if (_field is { } index)
        {
            options.Fields[index] = change(options.Fields[index]);
        }
        else if (_builtIn is { } key)
        {
            var before = options.BuiltIns[key];
            options.BuiltIns[key] = f => change(before(f));
        }
        else
        {
            throw new InvalidOperationException("Add or select a user field before changing it.");
        }

        return this;
    }

    // jobTitle -> Job title
    private static string Humanize(string key)
    {
        var text = new StringBuilder(key.Length + 4);
        foreach (var c in key)
        {
            if (text.Length == 0)
            {
                text.Append(char.ToUpperInvariant(c));
            }
            else if (char.IsUpper(c))
            {
                text.Append(' ').Append(char.ToLowerInvariant(c));
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }
}
