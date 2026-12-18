namespace Coworkee.Contracts.DynamicEntities;

/// <summary>The CLR type and the column length a property type has, the same on the server (record type, table) and in the client (row type).</summary>
public static class DynamicClrTypes
{
    /// <summary>The length of a text column whose property names none.</summary>
    public const int TextLength = 200;

    /// <summary>The longest a text property may be; longer texts are <see cref="DynamicPropertyType.LongText"/>.</summary>
    public const int TextMaxLength = 4000;

    public const int EmailLength = 320;

    public const int UrlLength = 2000;

    public const int PhoneLength = 50;

    public const int ChoiceLength = 100;

    /// <summary>The second column of money: the ISO code of the currency.</summary>
    public const int CurrencyLength = 3;

    /// <summary>Number and the amount of money.</summary>
    public const int Precision = 28;

    /// <inheritdoc cref="Precision"/>
    public const int Scale = 8;

    /// <summary>The type of a property's value. Money: the amount (its currency is a <see cref="string"/>); a reference: its key.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Files: they have no member.</exception>
    public static Type Of(DynamicPropertyType type) => type switch
    {
        DynamicPropertyType.Text or DynamicPropertyType.LongText or DynamicPropertyType.Choice or DynamicPropertyType.Email or DynamicPropertyType.Url or DynamicPropertyType.Phone => typeof(string),
        DynamicPropertyType.Number or DynamicPropertyType.Money => typeof(decimal?),
        DynamicPropertyType.Integer => typeof(long?),
        DynamicPropertyType.Date => typeof(DateOnly?),
        DynamicPropertyType.DateTime => typeof(DateTimeOffset?),
        DynamicPropertyType.Boolean => typeof(bool?),
        DynamicPropertyType.Reference or DynamicPropertyType.ValueList => typeof(Guid?),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The type has no member."),
    };

    /// <summary>
    /// The length of the column: a text's <paramref name="maxLength"/> (<see cref="TextLength"/> without one, <see cref="TextMaxLength"/> at most), a
    /// fixed one for email, URL, phone and choice (a <c>MaxLength</c> there only limits the value), null for a long text and everything that is no text.
    /// </summary>
    public static int? Length(DynamicPropertyType type, int? maxLength = null) => type switch
    {
        DynamicPropertyType.Text => Math.Clamp(maxLength ?? TextLength, 1, TextMaxLength),
        DynamicPropertyType.Email => EmailLength,
        DynamicPropertyType.Url => UrlLength,
        DynamicPropertyType.Phone => PhoneLength,
        DynamicPropertyType.Choice => ChoiceLength,
        _ => null,
    };
}
