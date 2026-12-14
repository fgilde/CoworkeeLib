using Coworkee.Client.Blazor.Components.Users;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Identity;
using MudBlazor.Extensions.Components;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>The user form of the user page: account, contact and status in two columns.</summary>
public static class UserFormMeta
{
#pragma warning disable BL0005 // MudEx configures the rendered editors and grid items through these instances
    /// <param name="fields">The user fields: renamed built-ins keep their labels, the app's fields follow the status.</param>
    public static void Apply(ObjectEditMeta<UserForm> meta, CoworkeeLocalizer l, bool readOnly, IReadOnlyList<UserFieldDefinition>? fields = null)
    {
        meta.WrapEachInMudItem(i =>
        {
            i.xs = 12;
            i.md = 6;
        });
        string account = l["Account"], contact = l["Contact"], status = l["Status"];
        meta.Property(f => f.UserName).WithLabel(l["User name"]).WithGroup(account).WithAdditionalAttribute("MaxLength", 256);
        fields ??= [];
        const UserFieldEditor admin = UserFieldEditor.Admin;
        UserFieldMeta.BuiltIn(meta, f => f.FirstName, BuiltInUserFields.FirstName, l["First name"], fields, l, admin).WithGroup(account).WithAdditionalAttribute("MaxLength", 100);
        UserFieldMeta.BuiltIn(meta, f => f.LastName, BuiltInUserFields.LastName, l["Last name"], fields, l, admin).WithGroup(account).WithAdditionalAttribute("MaxLength", 100);
        var language = meta.Property(f => f.Language).WithLabel(l["Language"]).WithGroup(account);
        language.RenderWith<MudExSelect<string>, string?>(s => s.Value, s =>
        {
            s.ItemCollection = [string.Empty, .. l.Languages.Select(c => c.Culture)];
            s.ToStringFunc = culture => string.IsNullOrEmpty(culture) ? l["Tenant default"] : l.Languages.FirstOrDefault(c => c.Culture == culture)?.Name ?? culture!;
        });
        language.WrapInMudItem(i =>
        {
            i.xs = 12;
            i.md = 6;
        });
        UserFieldMeta.BuiltIn(meta, f => f.PhoneNumber, BuiltInUserFields.PhoneNumber, l["Phone"], fields, l, admin).WithGroup(contact).WithAdditionalAttribute("MaxLength", 50);
        UserFieldMeta.BuiltIn(meta, f => f.Street, BuiltInUserFields.Street, l["Street"], fields, l, admin).WithGroup(contact).WithAdditionalAttribute("MaxLength", 200);
        UserFieldMeta.BuiltIn(meta, f => f.ZipCode, BuiltInUserFields.ZipCode, l["Zip code"], fields, l, admin).WithGroup(contact).WithAdditionalAttribute("MaxLength", 20);
        UserFieldMeta.BuiltIn(meta, f => f.City, BuiltInUserFields.City, l["City"], fields, l, admin).WithGroup(contact).WithAdditionalAttribute("MaxLength", 100);
        UserFieldMeta.BuiltIn(meta, f => f.Country, BuiltInUserFields.Country, l["Country"], fields, l, admin).WithGroup(contact).WithAdditionalAttribute("MaxLength", 100);
        meta.Property(f => f.IsActive).WithLabel(l["Active"]).WithGroup(status);
        meta.Property(f => f.EmailConfirmed).WithLabel(l["Email confirmed"]).WithGroup(status);
        meta.Property(f => f.MustChangePassword).WithLabel(l["Change password at next sign-in"]).WithGroup(status);
        UserFieldMeta.Properties(meta, f => f.Properties, fields, l, admin, readOnly);
        foreach (var property in readOnly ? meta.AllProperties : [])
        {
            property.AsReadOnlyIf<UserForm>(_ => true);
        }
    }
#pragma warning restore BL0005
}
