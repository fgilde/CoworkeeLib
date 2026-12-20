namespace Coworkee.Contracts.DynamicEntities;

/// <summary>The CLR type and the column length a property type has, the same on the server (record type, table) and in the client (row type).</summary>
public static class DynamicClrTypes
{
    /// <summary>The length of every text column: what SQL Server can index (900 bytes). A longer text is a <see cref="DynamicPropertyType.LongText"/>.</summary>
    public const int TextLength = 450;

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
        DynamicPropertyType.Text or DynamicPropertyType.LongText or DynamicPropertyType.Choice or DynamicPropertyType.Email or DynamicPropertyType.Url or DynamicPropertyType.Phone
            or DynamicPropertyType.TimeSeries => typeof(string),
        DynamicPropertyType.Number or DynamicPropertyType.Money => typeof(decimal?),
        DynamicPropertyType.Integer => typeof(long?),
        DynamicPropertyType.Date => typeof(DateOnly?),
        DynamicPropertyType.DateTime => typeof(DateTimeOffset?),
        DynamicPropertyType.Boolean => typeof(bool?),
        DynamicPropertyType.Reference or DynamicPropertyType.ValueList => typeof(Guid?),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The type has no member."),
    };

    /// <summary>
    /// The length of the column of a type, always the same: a property's <c>MaxLength</c> only limits its values (per version) and is never above it.
    /// Null for a long text and everything that is no text.
    /// </summary>
    public static int? Length(DynamicPropertyType type) => type switch
    {
        DynamicPropertyType.Text => TextLength,
        DynamicPropertyType.Email => EmailLength,
        DynamicPropertyType.Url => UrlLength,
        DynamicPropertyType.Phone => PhoneLength,
        DynamicPropertyType.Choice => ChoiceLength,
        _ => null,
    };

    /// <summary>
    /// Whether a property of the type can be unique or indexed: one column of the table, of a size every database indexes. Not a long text, not a
    /// URL (2000 characters), not a time series, not money (two columns), not files; "belongs to" has the index of <c>OwnerId</c> already.
    /// </summary>
    public static bool CanIndex(DynamicPropertyType type, bool belongsTo = false) =>
        DynamicNames.Columns("X", type, belongsTo).Count == 1 && type is not (DynamicPropertyType.LongText or DynamicPropertyType.TimeSeries) && Length(type) is null or <= TextLength;
}
