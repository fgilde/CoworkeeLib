using Coworkee.Client.Blazor.Localization;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>Periods and ages as the alert pages write them: whole days, else hours, else minutes.</summary>
internal static class AlertTexts
{
    public static string Period(CoworkeeLocalizer l, TimeSpan? period) => period switch
    {
        null or { Ticks: 0 } => l["{0} min", 0],
        // one day reads as 24 h: "{0} days" has no singular
        { TotalDays: >= 2 } p when p.TotalDays % 1 == 0 => l["{0} days", (int)p.TotalDays],
        { TotalHours: >= 1 } p when p.TotalHours % 1 == 0 => l["{0} h", (int)p.TotalHours],
        var p => l["{0} min", (int)Math.Round(p.Value.TotalMinutes)],
    };

    public static string Ago(CoworkeeLocalizer l, TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => l["Just now"],
        { TotalHours: < 1 } => l["{0} ago", l["{0} min", (int)age.TotalMinutes]],
        { TotalDays: < 2 } => l["{0} ago", l["{0} h", (int)age.TotalHours]],
        _ => l["{0} ago", l["{0} days", (int)age.TotalDays]],
    };
}
