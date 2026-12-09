namespace Coworkee.Contracts.Widgets;

/// <summary>Whether pages of a site may sign in to the widgets (the login page asks before it signs in), and the app's name to tell the user.</summary>
public sealed record WidgetOriginCheckDto(bool Allowed, string AppName);
