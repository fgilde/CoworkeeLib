namespace Coworkee.Client.Blazor.Pages.Admin.SignInDesignSections;

/// <summary>The keys of a radio group (WAI-ARIA): arrows move to the next or previous choice and wrap, Home and End to the first and last.</summary>
internal static class RadioGroupKeys
{
    /// <summary>The choice <paramref name="key"/> moves to from <paramref name="index"/>; null for any other key.</summary>
    public static int? Target(string key, int index, int count) => count == 0 ? null : key switch
    {
        "ArrowRight" or "ArrowDown" => (index + 1) % count,
        "ArrowLeft" or "ArrowUp" => (index - 1 + count) % count,
        "Home" => 0,
        "End" => count - 1,
        _ => null,
    };
}
