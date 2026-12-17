using Coworkee.Contracts.Identity;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>Name, icon and explanation of each <see cref="UserFieldType"/> on the user fields page and in its dialog.</summary>
public static class UserFieldTypes
{
    public static IReadOnlyList<UserFieldType> All { get; } = Enum.GetValues<UserFieldType>();

    public static string Name(UserFieldType type) => type switch
    {
        UserFieldType.Text => "Text",
        UserFieldType.MultilineText => "Multiline text",
        UserFieldType.Number => "Number",
        UserFieldType.Date => "Date",
        UserFieldType.Boolean => "Yes or no",
        UserFieldType.Choice => "Choice",
        UserFieldType.Country => "Country",
        UserFieldType.Phone => "Phone",
        UserFieldType.Email => "Email",
        UserFieldType.Url => "Web address",
        _ => "Consent checkbox",
    };

    public static string Hint(UserFieldType type) => type switch
    {
        UserFieldType.Text => "One line, e.g. a company name.",
        UserFieldType.MultilineText => "Several lines, e.g. a note.",
        UserFieldType.Number => "A number with an optional range.",
        UserFieldType.Date => "A day without a time.",
        UserFieldType.Boolean => "A switch, e.g. for a newsletter.",
        UserFieldType.Choice => "One of the values you offer.",
        UserFieldType.Country => "A country from a searchable list.",
        UserFieldType.Phone => "A phone number.",
        UserFieldType.Email => "A further email address.",
        UserFieldType.Url => "An http or https address.",
        _ => "A text users accept, e.g. the terms; stored with date and version.",
    };

    public static string Icon(UserFieldType type) => type switch
    {
        UserFieldType.Text => Icons.Material.Outlined.ShortText,
        UserFieldType.MultilineText => Icons.Material.Outlined.Notes,
        UserFieldType.Number => Icons.Material.Outlined.Pin,
        UserFieldType.Date => Icons.Material.Outlined.Event,
        UserFieldType.Boolean => Icons.Material.Outlined.ToggleOn,
        UserFieldType.Choice => Icons.Material.Outlined.List,
        UserFieldType.Country => Icons.Material.Outlined.Public,
        UserFieldType.Phone => Icons.Material.Outlined.Phone,
        UserFieldType.Email => Icons.Material.Outlined.AlternateEmail,
        UserFieldType.Url => Icons.Material.Outlined.Link,
        _ => Icons.Material.Outlined.Gavel,
    };
}
