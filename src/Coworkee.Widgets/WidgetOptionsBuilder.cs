using System.Diagnostics.CodeAnalysis;

namespace Coworkee.Widgets;

/// <summary>Options of one widget; without <see cref="Anonymous"/> it needs an API key or a sign-in.</summary>
public sealed class WidgetOptionsBuilder
{
    private readonly List<Type> _events = [];
    private WidgetAuth _auth = WidgetAuth.ApiKey | WidgetAuth.Login;
    private WidgetAuth _submitRequires = WidgetAuth.None;
    private string? _title;
    private string? _group;
    private string? _description;

    /// <summary>Anonymous visitors may use the widget too; <paramref name="submitRequires"/>: what sending its form needs, e.g. a sign-in.</summary>
    public WidgetOptionsBuilder Anonymous(WidgetAuth submitRequires = WidgetAuth.None)
    {
        _auth = WidgetAuth.Anonymous | WidgetAuth.ApiKey | WidgetAuth.Login;
        _submitRequires = submitRequires;
        return this;
    }

    public WidgetOptionsBuilder Title(string title)
    {
        _title = title;
        return this;
    }

    /// <summary>The group the developer portal lists the widget under.</summary>
    public WidgetOptionsBuilder Group(string group)
    {
        _group = group;
        return this;
    }

    public WidgetOptionsBuilder Description(string text)
    {
        _description = text;
        return this;
    }

    /// <summary>The widget emits <typeparamref name="TEvent"/>; the manifest lists its fields.</summary>
    public WidgetOptionsBuilder Emits<TEvent>()
    {
        _events.Add(typeof(TEvent));
        return this;
    }

    internal WidgetRegistration Build(string tag, [DynamicallyAccessedMembers(WidgetRegistration.ComponentMembers)] Type component) =>
        new(tag, component, _auth, _submitRequires, _title ?? component.Name, _group, _description, _events.ToList());
}
