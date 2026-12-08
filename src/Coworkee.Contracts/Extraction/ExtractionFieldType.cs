namespace Coworkee.Contracts.Extraction;

public enum ExtractionFieldType
{
    Text,
    Number,
    Money,
    Date,
    DateTime,
    Boolean,
    Enum,

    /// <summary>A list of entries (line items) with the fields of <see cref="ExtractionField.Fields"/>.</summary>
    Items,
}
