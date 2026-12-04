namespace Coworkee.Contracts.Alerts;

public static class AlertPermissions
{
    public const string GroupName = "Alerts";

    /// <summary>See the rules, the open alerts and their history (rows the reader may read), and acknowledge alerts.</summary>
    public const string View = "Alerts.View";

    /// <summary>Add, change and delete alert rules; implies <see cref="View"/>.</summary>
    public const string Manage = "Alerts.Manage";
}
