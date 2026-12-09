using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using Coworkee.Application.Localization;
using Coworkee.Contracts.Data;
using Coworkee.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Transfer;

/// <summary>
/// Values as people read them in documents and in PDF, Word and HTML exports, in the reader's language: numbers without trailing zeros (money with two
/// places), times in UTC with the label "UTC" (the library knows no time zone of a user or tenant), Yes and No, enum members by their label. Texts go
/// through <paramref name="translate"/> (the app's texts). CSV, Excel and JSON exports keep the values as they are.
/// </summary>
public static class ReadableValues
{
    /// <param name="money">Two decimal places at least, for amounts.</param>
    public static string? Text(object? value, CultureInfo culture, Func<string, string>? translate = null, bool money = false)
    {
        translate ??= text => text;
        return value switch
        {
            null => null,
            string text => text,
            bool flag => translate(flag ? "Yes" : "No"),
            DateTimeOffset date => Utc(date.UtcDateTime, culture),
            DateTime { Kind: DateTimeKind.Utc } date => Utc(date, culture),
            DateTime { Kind: DateTimeKind.Local } date => Utc(date.ToUniversalTime(), culture),
            // a time without a zone is shown as it is stored
            DateTime date => date.ToString("g", culture),
            DateOnly date => date.ToString("d", culture),
            TimeOnly time => time.ToString("t", culture),
            decimal number => Number(number, money, culture),
            double or float when Convert.ToDouble(value, CultureInfo.InvariantCulture) is var number && double.IsFinite(number)
                                 && Math.Abs(number) < 7.9e27 => Number((decimal)number, money, culture),
            Enum member => translate(EnumLabels.Of(member)),
            IFormattable formattable => formattable.ToString(null, culture),
            _ => value.ToString(),
        };
    }

    /// <summary>The field's name for people: its [Display], [DisplayName] or [Description], else its name in words ("HouseBill": House bill; "BrandId": Brand).</summary>
    public static string Label(PropertyInfo property, Type entityType) => Import.ImportField.LabelOf(property, entityType);

    /// <summary>Whether the property holds amounts: [DataType(DataType.Currency)] or a column of scale 2 (what <c>money</c> fields of the CLI map to).</summary>
    public static bool IsMoney(IServiceProvider services, Type entityType, PropertyInfo property)
    {
        if ((Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) != typeof(decimal))
        {
            return false;
        }

        if (property.GetCustomAttribute<DataTypeAttribute>()?.DataType == DataType.Currency)
        {
            return true;
        }

        try
        {
            return services.DbContextFor(entityType).Model.FindEntityType(entityType)?.FindProperty(property.Name)?.GetScale() == 2;
        }
        catch (InvalidOperationException)
        {
            // not mapped by any DbContext
            return false;
        }
    }

    /// <summary>Translates English texts into the request's language with the app's texts; the English text without a translation.</summary>
    public static Func<string, string> Translator(IServiceProvider services)
    {
        var translators = services.GetServices<ITextTranslator>().ToList();
        var culture = CultureInfo.CurrentUICulture;
        return text => translators.Translate(text, culture);
    }

    // ponytail: a time of exactly midnight UTC is taken as a date without time (ETD, ETA, birthdays stored as DateTimeOffset); a real event at 00:00:00 UTC
    // loses its time, a [DataType(DataType.Date)] per field would be exact
    private static string Utc(DateTime date, CultureInfo culture) =>
        date.TimeOfDay == TimeSpan.Zero ? date.ToString("d", culture) : date.ToString("g", culture) + " UTC";

    /// <summary>
    /// The culture of texts for people: the language chosen in the app (Accept-Language, <see cref="CultureInfo.CurrentUICulture"/>). The request culture
    /// stays English for the API's parsing, documents and exports read like the app.
    /// </summary>
    public static CultureInfo Culture => CultureInfo.CurrentUICulture;

    // 89.9000 (a column of scale 4) reads 89.9, 1234.5 reads 1,234.5; money keeps two places
    private static string Number(decimal value, bool money, CultureInfo culture) =>
        value.ToString("N" + Math.Max(money ? 2 : 0, (value / 1.0000000000000000000000000000m).Scale), culture);
}
