namespace Coworkee.Client.Blazor;

/// <summary>
/// Times come from the server in UTC; a grid column formats the value as it is, so it shows them in the browser's time zone through
/// <c>Property="j => j.CreatedAt.Local()"</c>.
/// </summary>
public static class LocalTimes
{
    public static DateTimeOffset Local(this DateTimeOffset value) => value.ToLocalTime();

    public static DateTimeOffset? Local(this DateTimeOffset? value) => value?.ToLocalTime();
}
