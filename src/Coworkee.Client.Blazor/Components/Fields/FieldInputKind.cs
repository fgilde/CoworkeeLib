namespace Coworkee.Client.Blazor.Components.Fields;

/// <summary>What a <see cref="FieldInput"/> asks for, and so the type of its value.</summary>
public enum FieldInputKind
{
    Text,
    MultilineText,
    Number,
    Integer,
    Date,
    DateTime,
    Boolean,
    Choice,
    Email,
    Url,
    Phone,
}
