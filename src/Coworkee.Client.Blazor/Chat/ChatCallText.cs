using System.Globalization;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Chat;

namespace Coworkee.Client.Blazor.Chat;

/// <summary>A call message in the reader's language: <i>Missed call</i>, or <i>Call ended (3:12)</i>.</summary>
public static class ChatCallText
{
    public static string Of(ChatCallMessageDto call, CoworkeeLocalizer l) => call.Missed ? l["Missed call"] : l["Call ended ({0})", Duration(call.Duration)];

    public static string Duration(TimeSpan duration) =>
        duration.TotalHours >= 1 ? duration.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : duration.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
