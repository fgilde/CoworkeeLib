namespace Coworkee.Widgets;

/// <summary>Who may use a widget: anonymous visitors, pages with an API key, signed-in users.</summary>
[Flags]
public enum WidgetAuth
{
    None = 0,
    Anonymous = 1,
    ApiKey = 2,
    Login = 4,
}
