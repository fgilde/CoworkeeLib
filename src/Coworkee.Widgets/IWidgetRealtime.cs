namespace Coworkee.Widgets;

/// <summary>
/// Realtime for signed-in widgets, through the app's own hub: <see cref="LoaderWidgetRealtime"/> on foreign pages, the app's connection inside the
/// app. Widgets use <see cref="CoworkeeWidget"/>'s <c>SubscribeAsync</c> instead of polling.
/// </summary>
public interface IWidgetRealtime
{
    /// <summary>
    /// Calls <paramref name="changed"/> for every message on <paramref name="topic"/> (e.g. <c>RealtimeTopics.Type("Order")</c>). Null without a
    /// sign-in (a key or an anonymous visitor gets no realtime) or when the hub cannot be reached; dispose the result to stop (twice is harmless).
    /// </summary>
    Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed);
}
