using System.Linq.Expressions;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Identity;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.Components.Users;

/// <summary>The user fields in the object edit forms of the profile, the user page and the new-user dialog.</summary>
public static class UserFieldMeta
{
#pragma warning disable BL0005 // MudEx configures the rendered editors through these instances
    /// <summary>
    /// A built-in under its (possibly renamed) label; on the own profile (<see cref="UserFieldEditor.Self"/>) hidden or read only as its definition says.
    /// Without a definition (an older server) the property keeps its <paramref name="label"/>. A built-in typed as <see cref="UserFieldType.Country"/> gets the
    /// same <see cref="CountryField"/> as the app's country fields.
    /// </summary>
    public static ObjectEditPropertyMeta BuiltIn<T>(ObjectEditMeta<T> meta, Expression<Func<T, object?>> property, string key, string label,
        IReadOnlyList<UserFieldDefinition> fields, CoworkeeLocalizer l, UserFieldEditor editor)
    {
        var field = fields.FirstOrDefault(f => f.Key == key);
        var edit = meta.Property(property).WithLabel(field is null ? label : l[field.Label]);
        if (field?.Type == UserFieldType.Country)
        {
            edit.RenderWith<CountryField, string?>(c => c.Value);
        }

        if (editor == UserFieldEditor.Self && field?.Profile == UserFieldProfile.Hidden)
        {
            edit.Ignore();
        }
        else if (editor == UserFieldEditor.Self && field?.Profile == UserFieldProfile.ReadOnly)
        {
            edit.AsReadOnlyIf<T>(_ => true);
        }

        return edit;
    }

    /// <summary>
    /// The app's fields (no built-ins) in one full-width <see cref="UserFieldInputs"/> for <paramref name="editor"/>; hidden fields only for administrators.
    /// Without any the property is left out.
    /// </summary>
    public static void Properties<T>(ObjectEditMeta<T> meta, Expression<Func<T, object?>> property, IReadOnlyList<UserFieldDefinition> fields, CoworkeeLocalizer l,
        UserFieldEditor editor, bool readOnly, string? group = null)
    {
        IReadOnlyList<UserFieldDefinition> shown =
        [
            .. fields.Where(f => f.Source != UserFieldSource.BuiltIn && (editor != UserFieldEditor.Self || f.Profile != UserFieldProfile.Hidden)),
        ];
        var edit = meta.Property(property);
        if (shown.Count == 0)
        {
            edit.Ignore();
            return;
        }

        edit.WithGroup(group ?? l["More details"]).RenderWith<UserFieldInputs, string?>(i => i.Value, i =>
        {
            i.Fields = shown;
            i.Editor = editor;
            i.ReadOnly = readOnly;
        });
        edit.WrapInMudItem(i =>
        {
            i.xs = 12;
            i.sm = 12;
            i.md = 12;
        });
    }
#pragma warning restore BL0005
}
